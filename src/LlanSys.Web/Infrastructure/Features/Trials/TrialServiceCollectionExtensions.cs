using LlanSys.Web.Application.Features.Trials.Common;
using Microsoft.Extensions.Options;

namespace LlanSys.Web.Infrastructure.Features.Trials;

public static class TrialServiceCollectionExtensions
{
    /// <summary>Trial provisioning (Manual or Api per product) and the hourly reminder / expiry job.</summary>
    public static IServiceCollection AddTrials(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<TrialSettings>()
            .Bind(configuration.GetSection(TrialSettings.SectionName))
            .Validate(Validate, "Trials settings are invalid: each product with Mode=Api needs an https Endpoint and a Secret of at least 32 characters; Mode must be Manual or Api; DefaultDays 1-90.")
            .ValidateOnStart();

        services.AddHttpClient<ITrialProvisioner, ApiTrialProvisioner>();
        services.AddScoped<TrialLifecycle>();
        if (configuration.GetValue("Trials:LifecycleWorkerEnabled", true))
        {
            services.AddHostedService<TrialLifecycleWorker>();
        }

        return services;
    }

    public static bool Validate(TrialSettings settings)
    {
        if (settings.DefaultDays is < 1 or > 90 || settings.ReminderDaysBefore < 0)
        {
            return false;
        }

        foreach (var product in settings.Products.Values)
        {
            if (!product.IsApi && !string.Equals(product.Mode, TrialSettings.Manual, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            if (product.TrialDays is < 1 or > 90)
            {
                return false;
            }

            if (product.IsApi && (!Domain.Features.Trials.TrialRequest.IsSafeUrl(product.Endpoint) || (product.Secret?.Length ?? 0) < 32))
            {
                return false;
            }
        }

        return true;
    }
}

/// <summary>Hourly: trial reminders and expiry (see <see cref="TrialLifecycle"/>).</summary>
public sealed class TrialLifecycleWorker(IServiceScopeFactory scopeFactory, ILogger<TrialLifecycleWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromHours(1));
        do
        {
            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                var (reminded, expired) = await scope.ServiceProvider.GetRequiredService<TrialLifecycle>().RunAsync(stoppingToken);
                if (reminded + expired > 0)
                {
                    TrialWorkerLog.Ran(logger, reminded, expired);
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                TrialWorkerLog.Failed(logger, ex);
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}

internal static partial class TrialWorkerLog
{
    [LoggerMessage(EventId = 9010, Level = LogLevel.Information, Message = "Trials: {Reminded} reminder(s) sent, {Expired} trial(s) expired")]
    public static partial void Ran(ILogger logger, int reminded, int expired);

    [LoggerMessage(EventId = 9011, Level = LogLevel.Error, Message = "Trial lifecycle cycle failed")]
    public static partial void Failed(ILogger logger, Exception exception);
}
