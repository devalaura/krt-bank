using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.Logging;

namespace KRT.IntegrationTests.Api;

public class DatabaseUnavailableTests
{
    // Nothing listens on port 1.
    private const string UnreachableDatabase = "Host=localhost;Port=1;Database=krt;Username=krt;Timeout=3";

    [Fact]
    public async Task Get_DatabaseDown_Returns503WithGenericMessage()
    {
        await using var factory = new KrtApiFactory(UnreachableDatabase);

        var response = await factory.CreateClient().GetAsync($"/accounts/{Guid.NewGuid()}");

        await AssertUnavailableAsync(response, factory);
    }

    [Fact]
    public async Task Post_DatabaseDown_Returns503()
    {
        await using var factory = new KrtApiFactory(UnreachableDatabase);

        var response = await factory.CreateClient().PostAsJsonAsync(
            "/accounts", new { holderName = "Maria da Silva", cpf = "529.982.247-25" });

        await AssertUnavailableAsync(response, factory);
    }

    private static async Task AssertUnavailableAsync(HttpResponseMessage response, KrtApiFactory factory)
    {
        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.Contains("The service is temporarily unavailable. Try again later.", body);
        Assert.DoesNotContain("Npgsql", body);
        Assert.DoesNotContain("localhost", body);
        // Logged once, by the exception handler, and not again by EF Core.
        Assert.Single(factory.Logs, log => log.Level >= LogLevel.Error);
    }
}
