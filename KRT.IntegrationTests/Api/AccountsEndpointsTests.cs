using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;

namespace KRT.IntegrationTests.Api;

// The tests share one database, so each one uses its own CPF.
public sealed class AccountsEndpointsTests(PostgresFixture fixture) : IClassFixture<PostgresFixture>, IDisposable
{
    private readonly KrtApiFactory _factory = new(fixture.ConnectionString);
    private HttpClient? _client;

    private HttpClient Client => _client ??= _factory.CreateClient();

    [Fact]
    public async Task Post_ValidData_Returns201WithLocationAndMaskedCpf()
    {
        var response = await CreateAsync("Maria da Silva", "529.982.247-25");

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var account = await ReadAsync(response);
        var id = account.GetProperty("id").GetGuid();
        Assert.Equal($"/accounts/{id}", response.Headers.Location!.AbsolutePath);
        Assert.Equal("Maria da Silva", account.GetProperty("holderName").GetString());
        Assert.Equal("***.982.247-**", account.GetProperty("cpf").GetString());
        Assert.Equal("Active", account.GetProperty("status").GetString());
        Assert.Equal(JsonValueKind.Null, account.GetProperty("updatedAt").ValueKind);

        var get = await Client.GetAsync($"/accounts/{id}");

        Assert.Equal(HttpStatusCode.OK, get.StatusCode);
        Assert.Equal(id, (await ReadAsync(get)).GetProperty("id").GetGuid());
    }

    [Fact]
    public async Task Patch_NameThenStatus_UpdatesAndSameValuesKeepUpdatedAt()
    {
        var id = await CreateIdAsync("111.444.777-35");

        var renamed = await PatchAsync(id, new { holderName = "Maria Souza" });
        var inactivated = await PatchAsync(id, new { status = "inactive" });
        var before = await ReadAsync(await Client.GetAsync($"/accounts/{id}"));
        var unchanged = await PatchAsync(id, new { holderName = "Maria Souza", status = "Inactive" });

        Assert.Equal(HttpStatusCode.OK, renamed.StatusCode);
        Assert.Equal("Maria Souza", (await ReadAsync(renamed)).GetProperty("holderName").GetString());
        Assert.Equal("Inactive", (await ReadAsync(inactivated)).GetProperty("status").GetString());
        Assert.Equal(HttpStatusCode.OK, unchanged.StatusCode);
        Assert.Equal(
            before.GetProperty("updatedAt").GetDateTimeOffset(),
            (await ReadAsync(unchanged)).GetProperty("updatedAt").GetDateTimeOffset());
    }

    [Fact]
    public async Task Delete_ExistingAccount_Returns204AndThenNotFound()
    {
        var id = await CreateIdAsync("123.456.789-09");

        var delete = await Client.DeleteAsync($"/accounts/{id}");

        Assert.Equal(HttpStatusCode.NoContent, delete.StatusCode);
        await AssertProblemAsync(await Client.GetAsync($"/accounts/{id}"), HttpStatusCode.NotFound);
        await AssertProblemAsync(await Client.DeleteAsync($"/accounts/{id}"), HttpStatusCode.NotFound);
        await AssertProblemAsync(await PatchAsync(id, new { status = "Active" }), HttpStatusCode.NotFound);
    }

    [Theory]
    [InlineData("""{"holderName":"Maria","cpf":"987.654.321-00"}""")]
    [InlineData("""{"holderName":"Maria da Silva","cpf":"987.654.321-99"}""")]
    [InlineData("""{"holderName":"Maria da Silva","cpf":98765432100}""")]
    [InlineData("""{"holderName":"Maria da Silva",""")]
    [InlineData("[]")]
    [InlineData("")]
    public async Task Post_InvalidBody_Returns400(string body)
    {
        var response = await Client.PostAsync(
            "/accounts", new StringContent(body, Encoding.UTF8, "application/json"));

        await AssertProblemAsync(response, HttpStatusCode.BadRequest);
    }

    [Theory]
    [InlineData("""{}""")]
    [InlineData("""{"status":"Blocked"}""")]
    [InlineData("""{"holderName":"Maria"}""")]
    public async Task Patch_InvalidBody_Returns400(string body)
    {
        var response = await Client.PatchAsync(
            $"/accounts/{Guid.NewGuid()}", new StringContent(body, Encoding.UTF8, "application/json"));

        await AssertProblemAsync(response, HttpStatusCode.BadRequest);
    }

    [Theory]
    [InlineData("/accounts/00000000-0000-0000-0000-000000000001")]
    [InlineData("/accounts/not-a-guid")]
    public async Task Get_UnknownId_Returns404(string url)
    {
        await AssertProblemAsync(await Client.GetAsync(url), HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Post_DuplicateCpf_Returns409WithoutLoggingCpfOrErrors()
    {
        await CreateIdAsync("390.533.447-05");

        var response = await CreateAsync("Maria da Silva", "390.533.447-05");

        await AssertProblemAsync(response, HttpStatusCode.Conflict);
        Assert.DoesNotContain(_factory.Logs, log => log.Level >= LogLevel.Error);
        Assert.DoesNotContain(
            _factory.Logs, log => log.Text.Contains("39053344705") || log.Text.Contains("390.533.447-05"));
    }

    public void Dispose()
    {
        _client?.Dispose();
        _factory.Dispose();
    }

    private Task<HttpResponseMessage> CreateAsync(string holderName, string cpf) =>
        Client.PostAsJsonAsync("/accounts", new { holderName, cpf });

    private async Task<Guid> CreateIdAsync(string cpf)
    {
        var response = await CreateAsync("Maria da Silva", cpf);
        response.EnsureSuccessStatusCode();

        return (await ReadAsync(response)).GetProperty("id").GetGuid();
    }

    private Task<HttpResponseMessage> PatchAsync(Guid id, object body) =>
        Client.PatchAsJsonAsync($"/accounts/{id}", body);

    private static Task<JsonElement> ReadAsync(HttpResponseMessage response) =>
        response.Content.ReadFromJsonAsync<JsonElement>();

    private static async Task AssertProblemAsync(HttpResponseMessage response, HttpStatusCode status)
    {
        Assert.Equal(status, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var body = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain("Exception", body);
        Assert.DoesNotContain("KRT.", body);
        Assert.DoesNotContain("System.", body);
    }
}
