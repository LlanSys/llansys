using LlanSys.Web.Application.Features.Retention;

namespace LlanSys.Web.Infrastructure.Features.Retention;

public static class RetentionServiceCollectionExtensions
{
    /// <summary>Daily deletion of data past its retention period (see <see cref="RetentionCleanup"/>).</summary>
    public static IServiceCollection AddRetention(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<RetentionSettings>()
            .Bind(configuration.GetSection(RetentionSettings.SectionName))
            .Validate(s => s.LeadMonths >= 1 && s.TrialDays >= 1, "Retention: LeadMonths and TrialDays must be at least 1.")
            .ValidateOnStart();
        services.AddScoped<RetentionCleanup>();
        if (configuration.GetValue("Retention:WorkerEnabled", true))
        {
            services.AddHostedService<RetentionWorker>();
        }

        return services;
    }
}

public sealed class RetentionWorker(IServiceScopeFactory scopeFactory, ILogger<RetentionWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromHours(24));
        do
        {
            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                var (leads, trials) = await scope.ServiceProvider.GetRequiredService<RetentionCleanup>().RunAsync(stoppingToken);
                if (leads + trials > 0)
                {
                    RetentionLog.Ran(logger, leads, trials);
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                RetentionLog.Failed(logger, ex);
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}

internal static partial class RetentionLog
{
    [LoggerMessage(EventId = 9020, Level = LogLevel.Information, Message = "Retention: deleted {Leads} lead(s) and {Trials} trial request(s) past their retention period")]
    public static partial void Ran(ILogger logger, int leads, int trials);

    [LoggerMessage(EventId = 9021, Level = LogLevel.Error, Message = "Retention cleanup failed")]
    public static partial void Failed(ILogger logger, Exception exception);
}
