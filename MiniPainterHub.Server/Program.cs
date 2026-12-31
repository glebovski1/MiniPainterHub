using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.DependencyInjection;
using MiniPainterHub.Server.Features.Posts;
using System.Threading;
using System;
using System.Threading.Tasks;

namespace MiniPainterHub;

public partial class Program
{
    internal const string LighthouseEnvironmentName = "Lighthouse";
    internal const int SqlServerMaxRetryCount = 6;
    internal static readonly TimeSpan SqlServerMaxRetryDelay = TimeSpan.FromSeconds(10);
    private const int StaticAssetOneYearSeconds = 31_536_000;
    private const int StaticAssetOneWeekSeconds = 604_800;
    private const int StaticAssetOneDaySeconds = 86_400;

    public static async Task Main(string[] args)
    {
        MiniPainterHub.Server.Imaging.RasterImageDecoder.Initialize();
        var builder = WebApplication.CreateBuilder(args);
        var developmentCommand = TryParseDevelopmentCommand(args);
        builder.Configuration
            .AddJsonFile("appsettings.Local.json", optional: true, reloadOnChange: true)
            .AddJsonFile(
                $"appsettings.Local.{builder.Environment.EnvironmentName}.json",
                optional: true,
                reloadOnChange: true);

        var startup = ConfigureMiniPainterHubServices(builder);

        var app = builder.Build();

        if (startup.ConnectionResolution.ResolutionMessage is not null)
        {
            app.Logger.LogWarning("{Message}", startup.ConnectionResolution.ResolutionMessage);
        }

        if (args is ["--backfill-post-images"])
        {
            await using var scope = app.Services.CreateAsyncScope();
            var job = ActivatorUtilities.CreateInstance<PostImageBackfill>(scope.ServiceProvider);
            var count = await job.RunAsync(CancellationToken.None);
            app.Logger.LogInformation("Updated {Count} post images", count);
            return;
        }

        if (developmentCommand is not null)
        {
            await RunDevelopmentCommandAsync(app, developmentCommand);
            return;
        }

        await RunMiniPainterHubStartupAsync(app, startup.HostedStartupConfiguration);
        ConfigureMiniPainterHubPipeline(app);

        app.Run();
    }
}
