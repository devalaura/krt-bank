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
        var now = timeProvider.GetUtcNow();

        // The row locks last until the commit, so other instances skip these messages.
        // Events of one account go out one at a time and in order: any older event of the account
        // that is not published yet (in this batch, waiting for a retry, held by another instance
        // or failed) holds back the newer ones. The Id only breaks ties between equal dates.
        await using var transaction = await context.Database.BeginTransactionAsync(ct);
        var messages = await context.OutboxMessages
            .FromSql($"""
                SELECT m.* FROM "OutboxMessages" AS m
                WHERE m."ProcessedAt" IS NULL AND m."FailedAt" IS NULL
                  AND (m."NextAttemptAt" IS NULL OR m."NextAttemptAt" <= {now})
                  AND NOT EXISTS (
                      SELECT 1 FROM "OutboxMessages" AS older
                      WHERE older."AccountId" = m."AccountId" AND older."ProcessedAt" IS NULL
                        AND (older."CreatedAt", older."Id") < (m."CreatedAt", m."Id"))
                ORDER BY m."CreatedAt", m."Id"
                LIMIT {options.BatchSize}
                FOR UPDATE OF m SKIP LOCKED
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

            try
            {
                await publisher.PublishAsync(
                    new EventMessage(message.Id, message.Type, message.Content, message.CreatedAt), ct);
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

                continue;
            }

            // Only after the publication: with the broker down, the same event would otherwise
            // remove the key again at every poll.
            await RemoveFromCacheAsync(message, ct);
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
        message.RecordFailure(exception, timeProvider.GetUtcNow(), options.MaxAttempts, options.RetryDelay);

        if (message.FailedAt is null)
        {
            logger.LogWarning(
                exception, "Event {EventId} ({Type}) not published; next attempt at {NextAttemptAt}",
                message.Id, message.Type, message.NextAttemptAt);
        }
        else
        {
            logger.LogError(
                exception,
                "Event {EventId} ({Type}) gave up after {Attempts} attempts; later events of account {AccountId} wait until it is replayed",
                message.Id, message.Type, message.AttemptCount, message.AccountId);
        }
    }
}
