using System.Text.Json;
using KRT.Api.ErrorHandling;
using KRT.Application.Exceptions;
using KRT.Domain.Exceptions;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace KRT.Tests.Api;

public class ApiExceptionHandlerTests
{
    private const string Secret = "secret internal detail";

    public static TheoryData<Exception, int, string, string> Mapped => new()
    {
        { new DomainException("Invalid CPF."), 400, "Invalid request", "Invalid CPF." },
        { new ValidationException("Bad status."), 400, "Invalid request", "Bad status." },
        { new AccountNotFoundException(Guid.NewGuid()), 404, "Account not found", "Account not found." },
        { new DuplicateCpfException(), 409, "Conflict", "An account with this CPF already exists." },
        {
            new ConcurrencyConflictException(), 409, "Conflict",
            "The account was changed by another request. Try again."
        },
        {
            new BadHttpRequestException(Secret, StatusCodes.Status413PayloadTooLarge), 413, "Invalid request",
            "The request could not be read."
        },
        {
            new BadHttpRequestException(Secret), 400, "Invalid request", "The request could not be read."
        },
        {
            new DatabaseUnavailableException(new TimeoutException(Secret)), 503, "Service unavailable",
            "The service is temporarily unavailable. Try again later."
        },
        {
            new InvalidOperationException(Secret), 500, "Internal server error", "An unexpected error occurred."
        }
    };

    [Theory]
    [MemberData(nameof(Mapped))]
    public async Task TryHandleAsync_Exception_WritesProblemDetails(
        Exception exception, int status, string title, string detail)
    {
        var (handled, context, body) = await HandleAsync(exception);

        Assert.True(handled);
        Assert.Equal(status, context.Response.StatusCode);
        using var problem = JsonDocument.Parse(body);
        Assert.Equal(status, problem.RootElement.GetProperty("status").GetInt32());
        Assert.Equal(title, problem.RootElement.GetProperty("title").GetString());
        Assert.Equal(detail, problem.RootElement.GetProperty("detail").GetString());
        Assert.True(problem.RootElement.TryGetProperty("traceId", out _));
        Assert.DoesNotContain(Secret, body);
        Assert.DoesNotContain("Exception", body);
    }

    [Fact]
    public async Task TryHandleAsync_AcceptWithoutJson_StillWritesProblemDetails()
    {
        var (handled, context, body) = await HandleAsync(
            new AccountNotFoundException(Guid.NewGuid()), "text/html");

        Assert.True(handled);
        Assert.Equal(404, context.Response.StatusCode);
        Assert.Contains("Account not found.", body);
        Assert.Contains("traceId", body);
    }

    private static async Task<(bool, HttpContext, string)> HandleAsync(
        Exception exception, string accept = "application/json")
    {
        await using var services = new ServiceCollection().AddLogging().AddProblemDetails().BuildServiceProvider();
        var context = new DefaultHttpContext { RequestServices = services };
        context.Response.Body = new MemoryStream();
        context.Request.Headers.Accept = accept;
        var handler = new ApiExceptionHandler(
            services.GetRequiredService<IProblemDetailsService>(), NullLogger<ApiExceptionHandler>.Instance);

        var handled = await handler.TryHandleAsync(context, exception, CancellationToken.None);

        context.Response.Body.Position = 0;

        return (handled, context, await new StreamReader(context.Response.Body).ReadToEndAsync());
    }
}
