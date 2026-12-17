using KRT.Application.Abstractions;
using KRT.Application.Accounts;
using KRT.Infrastructure.Messaging;
using KRT.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace KRT.Infrastructure.Outbox;

public class OutboxProcessor(
    KrtDbContext context,
    ICacheService cache,
    IEventPublisher publisher,
    TimeProvider timeProvider,
    OutboxOptions options,
    ILogger<OutboxProcessor> logger)
{
    // Publishes one batch and returns how many events were published.
    public async Task<int> ProcessBatchAsync(CancellationToken ct)
    {
        // The row locks last until the commit, so other instances skip these messages.
        await using var transaction = await context.Database.BeginTransactionAsync(ct);
        var messages = await context.OutboxMessages
            .FromSql($"""
                SELECT * FROM "OutboxMessages"
                WHERE "ProcessedAt" IS NULL AND "FailedAt" IS NULL
                ORDER BY "CreatedAt"
                LIMIT {options.BatchSize}
                FOR UPDATE SKIP LOCKED
                """)
            .ToListAsync(ct);
        var published = 0;

        // FromSql keeps the ORDER BY of the query above.
        foreach (var message in messages)
        {
            if (ct.IsCancellationRequested)
            {
                break;
            }

            await RemoveFromCacheAsync(message, ct);

            try
            {
                await publisher.PublishAsync(new EventMessage(message.Id, message.Type, message.Content), ct);
                message.ProcessedAt = timeProvider.GetUtcNow();
                published++;
            }
            catch (MessagingUnavailableException exception)
            {
                logger.LogWarning(exception, "RabbitMQ unavailable; events stay pending");
                break;
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                RecordFailure(message, exception);
            }
        }

        // Not canceled on shutdown: what was already published must be marked.
        await context.SaveChangesAsync(CancellationToken.None);
        await transaction.CommitAsync(CancellationToken.None);

        return published;
    }

    private async Task RemoveFromCacheAsync(OutboxMessage message, CancellationToken ct)
    {
        try
        {
            await cache.RemoveAsync(AccountCacheKey.For(message.AccountId), ct);
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Cache unavailable for account {AccountId}", message.AccountId);
        }
    }

    private void RecordFailure(OutboxMessage message, Exception exception)
    {
        message.RecordFailure(exception, timeProvider.GetUtcNow(), options.MaxAttempts);

        if (message.FailedAt is null)
        {
            logger.LogWarning(exception, "Event {EventId} ({Type}) not published", message.Id, message.Type);
        }
        else
        {
            logger.LogError(
                exception, "Event {EventId} ({Type}) gave up after {Attempts} attempts",
                message.Id, message.Type, message.AttemptCount);
        }
    }
}
