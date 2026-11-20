using LlanSys.Web.Application.Features.Notifications.Common;
using Microsoft.Extensions.Options;

namespace LlanSys.Web.Infrastructure.Features.Email;

/// <summary>Background loop that sends due outbox emails every <see cref="EmailSettings.PollSeconds"/>.</summary>
public sealed class EmailOutboxWorker(
    IServiceScopeFactory scopeFactory,
    IOptions<EmailSettings> options,
    ILogger<EmailOutboxWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(Math.Max(1, options.Value.PollSeconds)));

        do
        {
            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                var processor = scope.ServiceProvider.GetRequiredService<EmailOutboxProcessor>();

                // Keep going while full batches come back, so a backlog drains quickly.
                while (await processor.ProcessDueAsync(stoppingToken) == EmailOutboxProcessor.BatchSize)
                {
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // E.g. the database is briefly unavailable; the next tick tries again.
                WorkerLog.CycleFailed(logger, ex);
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}

internal static partial class WorkerLog
{
    [LoggerMessage(EventId = 6002, Level = LogLevel.Error, Message = "Email outbox cycle failed")]
    public static partial void CycleFailed(ILogger logger, Exception exception);
}
