using KRT.Infrastructure.Messaging;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace KRT.Infrastructure.Outbox;

public class OutboxWorker(
    IServiceScopeFactory scopes,
    TimeProvider timeProvider,
    OutboxOptions options,
    ILogger<OutboxWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.Yield(); // do not delay the Api startup

        while (!stoppingToken.IsCancellationRequested)
        {
            var published = 0;

            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var processor = scope.ServiceProvider.GetRequiredService<OutboxProcessor>();
                published = await processor.ProcessBatchAsync(stoppingToken);
            }
            catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogError(exception, "Outbox processing failed");
            }

            // Something went out: read again at once, since an account's next event is only read
            // after the one before it is published. Nothing went out: wait. A refused event waits
            // for its own NextAttemptAt, so reading again does not use up its attempts.
            if (published == 0)
            {
                try
                {
                    await Task.Delay(options.PollingInterval, timeProvider, stoppingToken);
                }
                catch (OperationCanceledException)
                {
                    return;
                }
            }
        }
    }
}
