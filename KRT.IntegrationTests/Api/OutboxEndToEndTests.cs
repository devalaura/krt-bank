using System.Net;
using System.Net.Http.Json;
using System.Text;
using Microsoft.Extensions.Logging;

namespace KRT.IntegrationTests.Api;

public sealed class OutboxEndToEndTests(PostgresFixture postgres, RabbitMqFixture rabbit)
    : IClassFixture<PostgresFixture>, IClassFixture<RabbitMqFixture>
{
    [Fact]
    public async Task Post_PublishesAccountCreatedWithoutPersonalData()
    {
        await using var queue = await rabbit.BindQueueAsync();
        await using var factory = new KrtApiFactory(
            postgres.ConnectionString, messagingConnection: rabbit.ConnectionString);

        var response = await CreateAsync(factory, "529.982.247-25");

        response.EnsureSuccessStatusCode();
        var message = await queue.NextAsync(TimeSpan.FromSeconds(15));
        Assert.Equal("account.created", message!.RoutingKey);
        var body = Encoding.UTF8.GetString(message.Body.Span);
        Assert.DoesNotContain("Maria", body);
        Assert.DoesNotContain("52998224725", body);
    }

    [Fact]
    public async Task Post_BrokerDown_StillAnswers()
    {
        await using var factory = new KrtApiFactory(
            postgres.ConnectionString, messagingConnection: "amqp://krt@localhost:1");

        var response = await CreateAsync(factory, "111.444.777-35");

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    [Fact]
    public async Task NoMessagingConnectionString_WarnsOnStartup()
    {
        await using var factory = new KrtApiFactory(postgres.ConnectionString);

        factory.CreateClient();

        Assert.Contains(
            factory.Logs, log => log.Level == LogLevel.Warning && log.Text.Contains("Messaging is not configured"));
    }

    private static Task<HttpResponseMessage> CreateAsync(KrtApiFactory factory, string cpf) =>
        factory.CreateClient().PostAsJsonAsync("/accounts", new { holderName = "Maria da Silva", cpf });
}
