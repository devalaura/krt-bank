using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using StackExchange.Redis;

namespace KRT.IntegrationTests.Api;

// The tests share one database, so each one uses its own CPF.
public sealed class AccountsCacheTests(PostgresFixture postgres, RedisFixture redis)
    : IClassFixture<PostgresFixture>, IClassFixture<RedisFixture>
{
    private const string UnreachableCache = "localhost:1";

    private IDatabase Cache => redis.Connection.GetDatabase();

    [Fact]
    public async Task Get_CachesMaskedAccountUntilMidnightInBrasilia()
    {
        await using var factory = new KrtApiFactory(postgres.ConnectionString, redis.ConnectionString);
        var client = factory.CreateClient();
        var id = await CreateAsync(client, "529.982.247-25");

        await client.GetAsync($"/accounts/{id}");

        var value = (string)(await Cache.StringGetAsync($"account:v1:{id}"))!;
        Assert.Contains("***.982.247-**", value);
        Assert.DoesNotContain("52998224725", value);
        Assert.DoesNotContain("529.982.247-25", value);
        var ttl = (await Cache.KeyTimeToLiveAsync($"account:v1:{id}"))!.Value;
        var expiresAt = DateTime.UtcNow + ttl;
        // Midnight in Brasília is 03:00 UTC.
        Assert.InRange(ttl, TimeSpan.Zero, TimeSpan.FromDays(1));
        Assert.InRange(expiresAt.TimeOfDay, new TimeSpan(2, 59, 0), new TimeSpan(3, 1, 0));
    }

    [Fact]
    public async Task Get_SecondTime_AnswersFromCache()
    {
        await using var factory = new KrtApiFactory(postgres.ConnectionString, redis.ConnectionString);
        var client = factory.CreateClient();
        var id = await CreateAsync(client, "111.444.777-35");
        await client.GetAsync($"/accounts/{id}");

        // A change made behind the Api's back is only visible to a database read.
        await using (var context = postgres.CreateContext())
        {
            await context.Database.ExecuteSqlAsync(
                $"""UPDATE "Accounts" SET "HolderName" = 'Changed In Database' WHERE "Id" = {id}""");
        }

        Assert.Equal("Maria da Silva", await HolderNameAsync(client, id));
    }

    [Fact]
    public async Task PatchAndDelete_OverwriteTheCachedEntry()
    {
        await using var factory = new KrtApiFactory(postgres.ConnectionString, redis.ConnectionString);
        var client = factory.CreateClient();
        var id = await CreateAsync(client, "123.456.789-09");
        await client.GetAsync($"/accounts/{id}");

        await client.PatchAsJsonAsync($"/accounts/{id}", new { holderName = "Maria Souza" });

        Assert.Contains("Maria Souza", (string)(await Cache.StringGetAsync($"account:v1:{id}"))!);
        Assert.Equal("Maria Souza", await HolderNameAsync(client, id));

        await client.DeleteAsync($"/accounts/{id}");

        Assert.Equal("{\"account\":null}", await Cache.StringGetAsync($"account:v1:{id}"));
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/accounts/{id}")).StatusCode);
    }

    [Fact]
    public async Task RedisDown_EveryOperationStillWorksAndIsLogged()
    {
        await using var factory = new KrtApiFactory(postgres.ConnectionString, UnreachableCache);
        var client = factory.CreateClient();

        var id = await CreateAsync(client, "987.654.321-00");
        var elapsed = Stopwatch.StartNew();

        Assert.Equal("Maria da Silva", await HolderNameAsync(client, id));
        var patch = await client.PatchAsJsonAsync($"/accounts/{id}", new { holderName = "Maria Souza" });
        Assert.Equal(HttpStatusCode.OK, patch.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync($"/accounts/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/accounts/{id}")).StatusCode);
        Assert.Contains(factory.Logs, log => log.Level == LogLevel.Warning && log.Text.Contains("Cache unavailable"));
        // About 3 s: the 1 s connection attempt plus a 1 s wait before each change retries its write.
        // Queueing each command until its 1 s timeout would take about 9 s.
        Assert.True(elapsed.Elapsed < TimeSpan.FromSeconds(6), $"Took {elapsed.Elapsed}");
    }

    [Fact]
    public async Task NoCacheConnectionString_WarnsOnStartup()
    {
        await using var factory = new KrtApiFactory(postgres.ConnectionString);

        factory.CreateClient();

        Assert.Contains(
            factory.Logs, log => log.Level == LogLevel.Warning && log.Text.Contains("Cache is not configured"));
    }

    private static async Task<Guid> CreateAsync(HttpClient client, string cpf)
    {
        var response = await client.PostAsJsonAsync("/accounts", new { holderName = "Maria da Silva", cpf });
        response.EnsureSuccessStatusCode();

        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
    }

    private static async Task<string?> HolderNameAsync(HttpClient client, Guid id) =>
        (await client.GetFromJsonAsync<JsonElement>($"/accounts/{id}")).GetProperty("holderName").GetString();
}
