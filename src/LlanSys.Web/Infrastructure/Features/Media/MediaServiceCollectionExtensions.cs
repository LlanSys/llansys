using LlanSys.Web.Application.Features.Media.Common;
using LlanSys.Web.Persistence.DataContext;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.Net.Http.Headers;

namespace LlanSys.Web.Infrastructure.Features.Media;

public static class MediaServiceCollectionExtensions
{
    public static IServiceCollection AddMedia(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<MediaSettings>()
            .Bind(configuration.GetSection(MediaSettings.SectionName))
            .Validate(s => s.Provider is "Local" or "S3" or "HetznerObjectStorage" or "AzureBlob", "Media:Provider must be Local, S3, HetznerObjectStorage or AzureBlob.")
            .Validate(
                s => s.Provider != "S3" || (!string.IsNullOrWhiteSpace(s.S3.Bucket)
                    && (s.S3.UsesAmbientCredentials || (!string.IsNullOrWhiteSpace(s.S3.AccessKey) && !string.IsNullOrWhiteSpace(s.S3.SecretKey)))),
                "Media:S3:Bucket is required for the S3 provider, with AccessKey and SecretKey unless it is AWS S3 using an IAM role (no ServiceUrl and no keys).")
            .Validate(
                s => s.Provider != "HetznerObjectStorage" || (s.Hetzner.Location is "fsn1" or "nbg1" or "hel1" && !string.IsNullOrWhiteSpace(s.Hetzner.Bucket) && !string.IsNullOrWhiteSpace(s.Hetzner.AccessKey) && !string.IsNullOrWhiteSpace(s.Hetzner.SecretKey)),
                "Media:Hetzner:Location (fsn1, nbg1 or hel1), Bucket, AccessKey and SecretKey are required for HetznerObjectStorage.")
            .Validate(
                s => s.Provider != "AzureBlob" || !string.IsNullOrWhiteSpace(s.AzureBlob.ConnectionString) || Uri.IsWellFormedUriString(s.AzureBlob.AccountUrl, UriKind.Absolute),
                "Media:AzureBlob:ConnectionString or Media:AzureBlob:AccountUrl is required for AzureBlob.")
            .ValidateOnStart();

        switch (configuration[$"{MediaSettings.SectionName}:Provider"])
        {
            case "S3":
            case "HetznerObjectStorage":
                services.AddSingleton<IMediaStorage, S3MediaStorage>();
                break;
            case "AzureBlob":
                services.AddSingleton<IMediaStorage, AzureBlobMediaStorage>();
                break;
            default:
                services.AddSingleton<IMediaStorage, LocalMediaStorage>();
                break;
        }

        services.AddSingleton<IImageProcessor, SkiaImageProcessor>();
        services.AddScoped<MediaUploads>();
        services.AddScoped<MediaCleanup>();
        if (configuration.GetValue("Media:CleanupEnabled", true))
        {
            services.AddHostedService<MediaCleanupWorker>();
        }

        return services;
    }

    /// <summary>
    /// Serves stored files. Only files attached to a saved owner are public; pending uploads are visible to staff
    /// previewing them in the editor. Keys contain a random id, so a file's URL never changes and can be cached.
    /// </summary>
    public static void MapMediaEndpoint(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet(
            "/media/{**key}",
            async (string key, HttpContext http, IDbContextFactory<ApplicationDBContext> contexts, IMediaStorage storage, CancellationToken cancellationToken) =>
            {
                await using var db = await contexts.CreateDbContextAsync(cancellationToken);
                var file = await db.MediaFiles.AsNoTracking().SingleOrDefaultAsync(m => m.Key == key, cancellationToken);
                var staff = http.User.Identity?.IsAuthenticated == true;
                if (file is null || file.ReleasedAt is not null || (file.OwnerId is null && !staff))
                {
                    return Results.NotFound();
                }

                var stream = await storage.OpenAsync(key, cancellationToken);
                if (stream is null)
                {
                    return Results.NotFound();
                }

                http.Response.Headers.CacheControl = file.OwnerId is null ? "private, no-store" : "public, max-age=31536000, immutable";
                http.Response.Headers[HeaderNames.XContentTypeOptions] = "nosniff";
                return Results.Stream(stream, file.ContentType);
            });
    }
}

/// <summary>Hourly sweep that deletes unused stored files (see <see cref="MediaCleanup"/>).</summary>
public sealed class MediaCleanupWorker(IServiceScopeFactory scopeFactory, ILogger<MediaCleanupWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromHours(1));
        do
        {
            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<MediaCleanup>().RunAsync(stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                MediaWorkerLog.Failed(logger, ex);
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}

internal static partial class MediaWorkerLog
{
    [LoggerMessage(EventId = 8002, Level = LogLevel.Error, Message = "Media cleanup cycle failed")]
    public static partial void Failed(ILogger logger, Exception exception);
}
