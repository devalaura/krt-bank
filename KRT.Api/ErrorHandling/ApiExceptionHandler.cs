using System.Diagnostics;
using KRT.Application.Exceptions;
using KRT.Domain.Exceptions;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace KRT.Api.ErrorHandling;

// The single place where exceptions become HTTP error responses. A request canceled by the
// client never gets here: ExceptionHandlerMiddleware answers 499 before calling the handlers.
public class ApiExceptionHandler(IProblemDetailsService problemDetails, ILogger<ApiExceptionHandler> logger)
    : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken ct)
    {
        var (status, title, detail) = exception switch
        {
            DomainException or ValidationException =>
                (StatusCodes.Status400BadRequest, "Invalid request", exception.Message),
            AccountNotFoundException =>
                (StatusCodes.Status404NotFound, "Account not found", exception.Message),
            DuplicateCpfException or ConcurrencyConflictException =>
                (StatusCodes.Status409Conflict, "Conflict", exception.Message),
            // Raised by Kestrel while reading the body: too large (413), malformed (400) and others.
            BadHttpRequestException badRequest =>
                (badRequest.StatusCode, "Invalid request", "The request could not be read."),
            DatabaseUnavailableException =>
                (StatusCodes.Status503ServiceUnavailable, "Service unavailable",
                    "The service is temporarily unavailable. Try again later."),
            _ => (StatusCodes.Status500InternalServerError, "Internal server error", "An unexpected error occurred.")
        };

        if (status >= StatusCodes.Status500InternalServerError)
        {
            logger.LogError(exception, "Request failed with status {Status}", status);
        }
        else
        {
            logger.LogInformation("Request refused with status {Status}: {Error}", status, exception.GetType().Name);
        }

        try
        {
            await WriteProblemAsync(httpContext, status, title, detail, ct);
        }
        catch (Exception writeException) when (writeException is not OperationCanceledException)
        {
            // The middleware's own log of this failure is turned off in appsettings.
            logger.LogError(writeException, "Could not write the error response");

            throw;
        }

        return true;
    }

    private async Task WriteProblemAsync(
        HttpContext httpContext, int status, string title, string detail, CancellationToken ct)
    {
        httpContext.Response.StatusCode = status;

        var problem = new ProblemDetails { Status = status, Title = title, Detail = detail };
        problem.Extensions["traceId"] = Activity.Current?.Id ?? httpContext.TraceIdentifier;
        var context = new ProblemDetailsContext { HttpContext = httpContext, ProblemDetails = problem };

        // The service declines when the Accept header rules out JSON; the error is still sent.
        if (!await problemDetails.TryWriteAsync(context))
        {
            await httpContext.Response.WriteAsJsonAsync(problem, options: null, "application/problem+json", ct);
        }
    }
}
