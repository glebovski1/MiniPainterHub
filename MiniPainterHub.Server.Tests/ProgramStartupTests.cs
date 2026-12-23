using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Text.Json;
using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using MiniPainterHub.Server.Data;
using MiniPainterHub.Server.Identity;
using MiniPainterHub.Server.Tests.Infrastructure;
using Xunit;

namespace MiniPainterHub.Server.Tests;

public class ProgramStartupTests
{
    private const string ResetToken = "integration-reset-token";

    [Fact]
    public async Task Host_BootsInDevelopment_WithIsolatedInMemoryDatabase()
    {
        using var factory = new IntegrationTestApplicationFactory();
        await factory.ResetDatabaseAsync();

        var environment = factory.Services.GetRequiredService<IHostEnvironment>();
        environment.EnvironmentName.Should().Be(Environments.Development);

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.Database.ProviderName.Should().Contain("InMemory");
        }

        await factory.ExecuteDbContextAsync(async db =>
        {
            await db.Users.AddAsync(new ApplicationUser
            {
                Id = "seed-user",
                UserName = "seed-user",
                Email = "seed-user@example.test"
            });
            await db.Posts.AddAsync(new MiniPainterHub.Server.Entities.Post
            {
                Id = 99,
                Title = "Seeded",
                Content = "Seeded",
                CreatedById = "seed-user",
                CreatedUtc = System.DateTime.UtcNow,
                UpdatedUtc = System.DateTime.UtcNow,
                IsDeleted = false
            });
            await db.SaveChangesAsync();
        });

        using var secondFactory = new IntegrationTestApplicationFactory();
        await secondFactory.ResetDatabaseAsync();
        using var secondScope = secondFactory.Services.CreateScope();
        var secondDb = secondScope.ServiceProvider.GetRequiredService<AppDbContext>();
        (await secondDb.Posts.CountAsync()).Should().Be(0);
    }

    [Fact]
    public async Task Healthz_ReturnsOk()
    {
        using var factory = new IntegrationTestApplicationFactory();
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/healthz");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task HealthzReady_WhenDependenciesAreAvailable_ReturnsOk()
    {
        using var factory = new IntegrationTestApplicationFactory();
        await factory.ResetDatabaseAsync();
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/healthz/ready");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await response.Content.ReadAsStringAsync();
        body.Should().Contain("Healthy");
        body.Should().Contain("sql");
        body.Should().Contain("imageStorage");
    }

    [Fact]
    public void ConfigureRelationalWarnings_LogsPendingModelChangesWarning()
    {
        var optionsBuilder = new DbContextOptionsBuilder<AppDbContext>();

        Program.ConfigureRelationalWarnings(optionsBuilder);

        var coreOptions = optionsBuilder.Options.Extensions
            .OfType<CoreOptionsExtension>()
            .Single();

        coreOptions.WarningsConfiguration.GetBehavior(RelationalEventId.PendingModelChangesWarning)
            .Should()
            .Be(WarningBehavior.Log);
    }

    [Fact]
    public void ConfigureSqlServerOptions_EnablesTransientRetries()
    {
        var optionsBuilder = new DbContextOptionsBuilder<AppDbContext>();

        optionsBuilder.UseSqlServer(
            "Server=(localdb)\\mssqllocaldb;Database=MiniPainterHubRetryProbe;Trusted_Connection=True;",
            Program.ConfigureSqlServerOptions);

        var sqlServerOptions = optionsBuilder.Options.Extensions
            .Single(extension => extension.GetType().Name == "SqlServerOptionsExtension");
        sqlServerOptions.Should().NotBeNull();

        using var db = new AppDbContext(optionsBuilder.Options);
        var executionStrategy = db.Database.CreateExecutionStrategy();

        executionStrategy.Should().BeOfType<SqlServerRetryingExecutionStrategy>();
        executionStrategy.RetriesOnFailure.Should().BeTrue();
    }

    [Fact]
    public void SqlServerModels_RuntimeAndDesignTimeMatchMigrationSnapshot()
    {
        using var factory = new IntegrationTestApplicationFactory();
        using var scope = factory.Services.CreateScope();
        // Use the application's Identity options with SQL Server metadata, without opening a connection.
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .EnableServiceProviderCaching(false) // Keep runtime metadata independent of the factory's model cache.
            .UseApplicationServiceProvider(scope.ServiceProvider)
            .UseSqlServer("Server=(localdb)\\mssqllocaldb;Database=ModelOnly;", Program.ConfigureSqlServerOptions)
            .Options;
        using var runtime = new AppDbContext(options);
        using var design = new DesignTimeAppDbContextFactory().CreateDbContext([]);

        design.Database.HasPendingModelChanges().Should().BeFalse("the design-time model must match the snapshot");
        runtime.Database.HasPendingModelChanges().Should().BeFalse("the application model must match the snapshot");
    }

    [Fact]
    public void DesignTimeFactory_EnablesTransientRetries()
    {
        using var db = new DesignTimeAppDbContextFactory().CreateDbContext([]);

        var executionStrategy = db.Database.CreateExecutionStrategy();

        executionStrategy.Should().BeOfType<SqlServerRetryingExecutionStrategy>();
        executionStrategy.RetriesOnFailure.Should().BeTrue();
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public async Task ResetEndpoint_WhenFlagOrTokenMissing_IsDisabled(bool includeEnabledFlag, bool includeToken)
    {
        var config = new Dictionary<string, string?>();
        if (includeEnabledFlag)
        {
            config["TestSupport:ResetEnabled"] = "true";
        }

        if (includeToken)
        {
            config["TestSupport:ResetToken"] = ResetToken;
        }

        using var factory = new IntegrationTestApplicationFactory(config, IPAddress.Loopback);
        using var client = factory.CreateClient();

        var response = await client.PostAsync("/api/test-support/reset", content: null);

        response.StatusCode.Should().BeOneOf(HttpStatusCode.NotFound, HttpStatusCode.MethodNotAllowed);
    }

    [Fact]
    public async Task ResetEndpoint_WhenTokenHeaderMissing_ReturnsUnauthorized()
    {
        using var factory = CreateResetEnabledFactory(IPAddress.Loopback);
        using var client = factory.CreateClient();

        var response = await client.PostAsync("/api/test-support/reset", content: null);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task ResetEndpoint_WhenTokenHeaderInvalid_ReturnsUnauthorized()
    {
        using var factory = CreateResetEnabledFactory(IPAddress.Loopback);
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Test-Support-Token", "wrong-token");

        var response = await client.PostAsync("/api/test-support/reset", content: null);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task ResetEndpoint_WhenRequestIsNotLoopback_ReturnsForbidden()
    {
        using var factory = CreateResetEnabledFactory(IPAddress.Parse("203.0.113.42"));
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Test-Support-Token", ResetToken);

        var response = await client.PostAsync("/api/test-support/reset", content: null);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task ResetEndpoint_WhenTokenAndLoopbackValid_ReturnsOk()
    {
        using var factory = CreateResetEnabledFactory(IPAddress.Loopback);
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Test-Support-Token", ResetToken);

        var response = await client.PostAsync("/api/test-support/reset", content: null);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        json.RootElement.GetProperty("ok").GetBoolean().Should().BeTrue();

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var seededPosts = await db.Posts
            .Include(post => post.Images)
            .Include(post => post.PostTags)
            .ThenInclude(postTag => postTag.Tag)
            .ToListAsync();

        seededPosts.Should().Contain(post => post.Title == "Seeded: glazing check");
        seededPosts.Should().OnlyContain(post => post.PostTags.Count > 0);
        seededPosts.Where(post => post.Images.Count > 0).Should().HaveCount(2);
        seededPosts.Where(post => post.Images.Count > 0).Should().OnlyContain(post => post.PostTags.Count > 0);
    }

    private static IntegrationTestApplicationFactory CreateResetEnabledFactory(IPAddress remoteIp)
    {
        return new IntegrationTestApplicationFactory(
            new Dictionary<string, string?>
            {
                ["TestSupport:ResetEnabled"] = "true",
                ["TestSupport:ResetToken"] = ResetToken
            },
            remoteIp);
    }
}
