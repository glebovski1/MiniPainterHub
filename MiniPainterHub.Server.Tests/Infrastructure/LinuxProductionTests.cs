using System;
using System.IO;
using System.Net;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using Azure;
using Azure.Storage.Blobs;
using FluentAssertions;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.AspNetCore.DataProtection.Repositories;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using MiniPainterHub.Server.Identity;
using Moq;
using Xunit;

namespace MiniPainterHub.Server.Tests.Infrastructure;

public sealed class LinuxProductionTests : IDisposable
{
    private const string Apex = "rollandpaint.com";
    private const string Origin = "rollandpaint-prod-ca.azurewebsites.net";
    private readonly DirectoryInfo _keys = Directory.CreateTempSubdirectory("mph-p1-");

    public void Dispose() => _keys.Delete(recursive: true);

    [Fact]
    public async Task ProductionDefaults_FilterHostsAndKeepOriginReady()
    {
        using var factory = CreateHost();
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        factory.Services.GetRequiredService<IHostEnvironment>().IsProduction().Should().BeTrue();
        var config = factory.Services.GetRequiredService<IConfiguration>();
        config["AllowedHosts"].Should().Be($"{Apex};www.{Apex};{Origin}");
        config["DataProtection:KeysPath"].Should().BeNull();

        using var home = await client.GetAsync($"https://{Apex}/");
        home.StatusCode.Should().Be(HttpStatusCode.OK);
        using var redirect = await client.GetAsync($"https://www.{Apex}/projects?q=red");
        redirect.StatusCode.Should().Be(HttpStatusCode.PermanentRedirect);
        redirect.Headers.Location.Should().Be($"https://{Apex}/projects?q=red");
        using var ready = await client.GetAsync($"https://{Origin}/healthz/ready");
        ready.StatusCode.Should().Be(HttpStatusCode.OK);
        using var invalid = await client.GetAsync("https://unexpected.example/healthz/ready");
        invalid.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Forwarding_AcceptsOnlyApprovedHostsAndOneHop()
    {
        using var factory = CreateHost();
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        client.DefaultRequestHeaders.Add("X-Forwarded-Proto", "https");
        client.DefaultRequestHeaders.Add("X-Forwarded-Host", $"unexpected.example, {Apex}");
        using var forwarded = await client.GetAsync($"http://{Origin}/");
        forwarded.StatusCode.Should().Be(HttpStatusCode.OK);

        client.DefaultRequestHeaders.Remove("X-Forwarded-Host");
        client.DefaultRequestHeaders.Add("X-Forwarded-Host", "unexpected.example");
        using var ignored = await client.GetAsync($"https://{Apex}/");
        ignored.StatusCode.Should().Be(HttpStatusCode.OK);
        var context = await factory.Server.SendAsync(ctx =>
        {
            ctx.Request.Scheme = "https";
            ctx.Request.Host = new HostString(Apex);
            ctx.Request.Path = "/healthz/live";
            ctx.Request.Headers["X-Forwarded-For"] = "192.0.2.1, 192.0.2.2";
        });
        context.Connection.RemoteIpAddress.Should().Be(IPAddress.Parse("192.0.2.2"));
    }

    [Theory]
    [InlineData("AllowedHosts", "*")]
    [InlineData("AllowedHosts", "rollandpaint.com;*.example")]
    [InlineData("DataProtection:BlobUri", "")]
    [InlineData("DataProtection:KeyVaultKeyIdentifier", "")]
    public void InvalidProductionSettings_StopStartup(string key, string value)
    {
        using var factory = CreateHost(key, value);
        Action start = () => { using var client = factory.CreateClient(); };
        start.Should().Throw<InvalidOperationException>().WithMessage($"*{key}*");
    }

    [Fact]
    public async Task GoogleCallback_UsesApprovedHttpsHost()
    {
        using var factory = CreateHost("Authentication:Google:Enabled", "true");
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        client.DefaultRequestHeaders.Add("X-Forwarded-Proto", "https");
        client.DefaultRequestHeaders.Add("X-Forwarded-Host", Apex);
        using var challenge = await client.GetAsync($"http://{Origin}/api/auth/google/start");
        challenge.StatusCode.Should().Be(HttpStatusCode.Redirect);
        Uri.UnescapeDataString(challenge.Headers.Location!.Query)
            .Should().Contain($"redirect_uri=https://{Apex}/signin-google");
    }

    [Fact]
    public void ProductionFilesystemFallback_IsRejectedOnLinuxOnly()
    {
        using var factory = CreateHost(useFilesystem: true);
        Action start = () => { using var client = factory.CreateClient(); };
        if (OperatingSystem.IsLinux())
        {
            start.Should().Throw<InvalidOperationException>().WithMessage("*Linux Production requires*");
        }
        else
        {
            start.Should().NotThrow();
        }
    }

    [Fact]
    public void ExternalCookie_SurvivesHostRestartWithSameKeyRing()
    {
        const string scheme = ExternalAuthenticationSchemes.ExternalCookie;
        static CookieAuthenticationOptions Cookie(WebApplicationFactory<Program> host) =>
            host.Services.GetRequiredService<IOptionsMonitor<CookieAuthenticationOptions>>().Get(scheme);

        string cookie;
        using (var first = CreateHost())
        {
            var identity = new ClaimsIdentity([new Claim(ClaimTypes.Name, "painter")], scheme);
            cookie = Cookie(first).TicketDataFormat.Protect(new AuthenticationTicket(new ClaimsPrincipal(identity), scheme));
        }

        using var restarted = CreateHost();
        Cookie(restarted).TicketDataFormat.Unprotect(cookie)!.Principal.Identity!.Name.Should().Be("painter");
    }

    private WebApplicationFactory<Program> CreateHost(string? key = null, string? value = null, bool useFilesystem = false) =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment(Environments.Production);
            builder.UseStaticWebAssets();
            builder.UseSetting("Authentication:Google:ClientId", "integration-test");
            builder.UseSetting("Authentication:Google:ClientSecret", "integration-test");
            builder.UseSetting("Site:SupportEmail", "support@example.test");
            builder.UseSetting("ConnectionStrings:DefaultConnection", "Server=localhost;Database=Test;");
            builder.UseSetting("Jwt:Key", "01234567890123456789012345678901");
            builder.UseSetting("Jwt:Issuer", "test");
            builder.UseSetting("Jwt:Audience", "test");
            builder.UseSetting("EmailConfirmation:Enabled", "false");
            builder.UseSetting("SeedAdmin:Enabled", "false");
            builder.UseSetting("ImageStorage:AzureConnectionString", "UseDevelopmentStorage=true");
            builder.UseSetting("ImageStorage:AzureContainer", "images");
            if (!useFilesystem)
            {
                builder.UseSetting("DataProtection:Provider", "AzureBlob");
                builder.UseSetting("DataProtection:BlobUri", "https://testkeys.blob.core.windows.net/ring/keys.xml");
                builder.UseSetting("DataProtection:KeyVaultKeyIdentifier", "https://testvault.vault.azure.net/keys/test");
            }
            if (key is not null)
            {
                builder.UseSetting(key, value);
            }

            builder.ConfigureTestServices(services =>
            {
                services.ReplaceAppDbContextWithInMemory(Guid.NewGuid().ToString());
                var images = new Mock<BlobContainerClient>();
                images.Setup(x => x.ExistsAsync(It.IsAny<CancellationToken>()))
                    .ReturnsAsync(Response.FromValue(true, Mock.Of<Response>()));
                services.AddSingleton(images.Object);
                // Exercise the production configuration before substituting isolated test keys.
                services.PostConfigure<KeyManagementOptions>(options =>
                {
                    options.XmlRepository = new FileSystemXmlRepository(_keys, NullLoggerFactory.Instance);
                    options.XmlEncryptor = null;
                });
            });
        });
}
