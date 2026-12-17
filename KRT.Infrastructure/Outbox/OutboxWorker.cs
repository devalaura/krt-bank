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

            // A full batch that all went out means there may be more. Anything else waits, so that
            // failing events do not use up their attempts at once.
            if (published < options.BatchSize)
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
