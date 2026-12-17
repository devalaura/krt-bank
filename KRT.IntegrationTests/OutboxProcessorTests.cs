using System.Collections.Concurrent;
using KRT.Application.Abstractions;
using KRT.Application.Accounts;
using KRT.Domain.Accounts;
using KRT.Domain.Events;
using KRT.Infrastructure.Caching;
using KRT.Infrastructure.Messaging;
using KRT.Infrastructure.Outbox;
using KRT.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using StackExchange.Redis;

namespace KRT.IntegrationTests;

public sealed class OutboxProcessorTests(PostgresFixture postgres, RedisFixture redis, RabbitMqFixture rabbit)
    : IClassFixture<PostgresFixture>, IClassFixture<RedisFixture>, IClassFixture<RabbitMqFixture>, IAsyncLifetime
{
    private static readonly OutboxOptions Options = new();

    private RedisCacheService Cache => new(redis.Connection, TimeProvider.System);

    // Each test starts with an empty outbox.
    public async Task InitializeAsync()
    {
        await using var context = postgres.CreateContext();
        await context.OutboxMessages.ExecuteDeleteAsync();
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task ProcessBatchAsync_PublishesMarksAndRemovesCache()
    {
        var message = (await AddMessagesAsync(1)).Single();
        var key = AccountCacheKey.For(message.AccountId);
        await redis.Connection.GetDatabase().StringSetAsync(key, "cached");
        await using var queue = await rabbit.BindQueueAsync();
        await using var publisher = new RabbitMqEventPublisher(new Uri(rabbit.ConnectionString));

        var published = await ProcessAsync(publisher, Cache);

        Assert.Equal(1, published);
        Assert.Equal(message.Id.ToString(), (await queue.NextAsync())!.BasicProperties.MessageId);
        Assert.NotNull((await StoredAsync()).Single().ProcessedAt);
        Assert.False(await redis.Connection.GetDatabase().KeyExistsAsync(key));
    }

    [Fact]
    public async Task ProcessBatchAsync_BrokerDown_MarksNothingAndUsesNoAttempt()
    {
        var first = (await AddMessagesAsync(3)).First();
        var key = AccountCacheKey.For(first.AccountId);
        await redis.Connection.GetDatabase().StringSetAsync(key, "cached");
        await using var publisher = new RabbitMqEventPublisher(new Uri("amqp://krt@localhost:1"));

        var published = await ProcessAsync(publisher, Cache);

        Assert.Equal(0, published);
        // Nothing was published, so the cache is left alone.
        Assert.True(await redis.Connection.GetDatabase().KeyExistsAsync(key));
        Assert.All(await StoredAsync(), m =>
        {
            Assert.Null(m.ProcessedAt);
            Assert.Null(m.FailedAt);
            Assert.Equal(0, m.AttemptCount);
        });
    }

    [Fact]
    public async Task ProcessBatchAsync_EventAlwaysRefused_WaitsLongerEachTimeAndFailsAtTheThirdAttempt()
    {
        await AddMessagesAsync(1);
        var publisher = new FakePublisher(_ => throw new InvalidOperationException("refused"));
        var time = new ManualTime();

        for (var attempt = 1; attempt <= 3; attempt++)
        {
            Assert.Equal(0, await ProcessAsync(publisher, Cache, time));
            var stored = (await StoredAsync()).Single();
            Assert.Equal(attempt, stored.AttemptCount);
            Assert.Equal(attempt == 3, stored.FailedAt is not null);
            Assert.Equal("InvalidOperationException: refused", stored.LastError);

            if (attempt < 3)
            {
                // Not read again before its next attempt: 30 s, then 2 min.
                var wait = stored.NextAttemptAt!.Value - time.Now;
                Assert.Equal(Options.RetryDelay * Math.Pow(4, attempt - 1), wait);
                time.Now += wait - TimeSpan.FromSeconds(1);
                await ProcessAsync(publisher, Cache, time);
                Assert.Equal(attempt, publisher.Calls.Count);
                time.Now += TimeSpan.FromSeconds(1);
            }
        }

        time.Now += TimeSpan.FromDays(1);
        await ProcessAsync(publisher, Cache, time);

        Assert.Equal(3, publisher.Calls.Count);
    }

    [Fact]
    public async Task ProcessBatchAsync_RefusedEvent_HoldsBackLaterEventsOfItsAccountOnly()
    {
        var now = DateTimeOffset.UtcNow;
        var x = Guid.NewGuid();
        var created = new AccountCreated(x, AccountStatus.Active, now);
        var updated = new AccountUpdated(x, AccountStatus.Inactive, now.AddMilliseconds(1));
        var other = new AccountCreated(Guid.NewGuid(), AccountStatus.Active, now.AddMilliseconds(2));
        await AddAsync(created, updated, other);
        var refuse = true;
        var publisher = new FakePublisher(m =>
            refuse && m.EventId == created.EventId ? throw new InvalidOperationException("refused") : Task.CompletedTask);
        var time = new ManualTime();

        Assert.Equal(1, await ProcessAsync(publisher, Cache, time));
        Assert.DoesNotContain(publisher.Calls, m => m.EventId == updated.EventId);

        refuse = false;
        time.Now += TimeSpan.FromMinutes(1);
        while (await ProcessAsync(publisher, Cache, time) > 0)
        {
        }

        var ofX = publisher.Calls.Where(m => m.EventId != other.EventId).Select(m => m.EventId).ToList();
        Assert.Equal([created.EventId, created.EventId, updated.EventId], ofX);
        Assert.All(await StoredAsync(), m => Assert.NotNull(m.ProcessedAt));
    }

    [Fact]
    public async Task ProcessBatchAsync_TwoWorkers_PublishEachEventOnce()
    {
        var messages = await AddMessagesAsync(100);
        var publisher = new FakePublisher(_ => Task.Delay(5));

        async Task DrainAsync()
        {
            while (await ProcessAsync(publisher, Cache) > 0)
            {
            }
        }

        await Task.WhenAll(DrainAsync(), DrainAsync());

        Assert.Equal(100, publisher.Calls.Count);
        Assert.Equal(messages.Select(m => m.Id).Order(), publisher.Calls.Select(m => m.EventId).Order());
    }

    [Fact]
    public async Task ProcessBatchAsync_RedisDown_StillPublishes()
    {
        await AddMessagesAsync(1);
        var options = ConfigurationOptions.Parse("localhost:1,abortConnect=false,connectTimeout=500");
        options.BacklogPolicy = BacklogPolicy.FailFast;
        await using var unreachable = await ConnectionMultiplexer.ConnectAsync(options);
        var publisher = new FakePublisher(_ => Task.CompletedTask);

        var published = await ProcessAsync(publisher, new RedisCacheService(unreachable, TimeProvider.System));

        Assert.Equal(1, published);
        Assert.NotNull((await StoredAsync()).Single().ProcessedAt);
    }

    [Fact]
    public async Task OutboxRetriesMigration_FillsAccountIdOfExistingRows()
    {
        var connectionString = new NpgsqlConnectionStringBuilder(postgres.ConnectionString) { Database = "upgrade" };
        await using var context = new KrtDbContext(
            new DbContextOptionsBuilder<KrtDbContext>().UseNpgsql(connectionString.ConnectionString).Options);
        await context.GetService<IMigrator>().MigrateAsync("InitialCreate");
        var accountId = Guid.NewGuid();
        var content = $$"""{"accountId":"{{accountId}}"}""";
        await context.Database.ExecuteSqlAsync(
            $"""INSERT INTO "OutboxMessages" ("Id", "Type", "Content", "CreatedAt") VALUES ({Guid.NewGuid()}, 'AccountCreated', {content}::jsonb, now())""");

        await context.Database.MigrateAsync();

        Assert.Equal(accountId, (await context.OutboxMessages.SingleAsync()).AccountId);
    }

    private async Task<List<OutboxMessage>> AddMessagesAsync(int count)
    {
        var messages = Enumerable.Range(0, count)
            .Select(i => OutboxMessageFactory.From(new AccountCreated(
                Guid.NewGuid(), AccountStatus.Active, DateTimeOffset.UtcNow.AddMilliseconds(i))))
            .ToList();
        await using var context = postgres.CreateContext();
        context.OutboxMessages.AddRange(messages);
        await context.SaveChangesAsync();

        return messages;
    }

    private async Task<int> ProcessAsync(IEventPublisher publisher, ICacheService cache, TimeProvider? time = null)
    {
        await using var context = postgres.CreateContext();
        var processor = new OutboxProcessor(
            context, cache, publisher, time ?? TimeProvider.System, Options, NullLogger<OutboxProcessor>.Instance);

        return await processor.ProcessBatchAsync(CancellationToken.None);
    }

    private async Task AddAsync(params IDomainEvent[] events)
    {
        await using var context = postgres.CreateContext();
        context.OutboxMessages.AddRange(events.Select(OutboxMessageFactory.From));
        await context.SaveChangesAsync();
    }

    // A clock the test moves forward, to reach the next attempt without waiting.
    private sealed class ManualTime : TimeProvider
    {
        // Whole seconds: PostgreSQL keeps microseconds, so finer times would not compare equal.
        public DateTimeOffset Now { get; set; } = DateTimeOffset.FromUnixTimeSeconds(
            DateTimeOffset.UtcNow.ToUnixTimeSeconds() + 1);

        public override DateTimeOffset GetUtcNow() => Now;
    }

    private async Task<List<OutboxMessage>> StoredAsync()
    {
        await using var context = postgres.CreateContext();

        return await context.OutboxMessages.ToListAsync();
    }

    private sealed class FakePublisher(Func<EventMessage, Task> publish) : IEventPublisher
    {
        public ConcurrentQueue<EventMessage> Calls { get; } = new();

        public Task PublishAsync(EventMessage message, CancellationToken ct)
        {
            Calls.Enqueue(message);

            return publish(message);
        }
    }
}
