using System.Net;
using System.Threading.Tasks;
using FluentAssertions;
using Xunit;

namespace MiniPainterHub.Server.Tests.Infrastructure;

public class StaticAssetHeadersTests
{
    [Fact]
    public async Task ComponentStylesheet_IsAlwaysRevalidated()
    {
        using var factory = new IntegrationTestApplicationFactory();
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/MiniPainterHub.WebApp.styles.css");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Headers.CacheControl.Should().NotBeNull();
        response.Headers.CacheControl!.NoCache.Should().BeTrue();
    }
}
