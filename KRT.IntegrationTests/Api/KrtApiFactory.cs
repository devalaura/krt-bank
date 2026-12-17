using System.Collections.Concurrent;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Logging;

namespace KRT.IntegrationTests.Api;

// Runs outside Development, so it does not migrate: the PostgresFixture already did.
public sealed class KrtApiFactory(string connectionString, string cacheConnection = "", string messagingConnection = "")
    : WebApplicationFactory<Program>
{
    public ConcurrentQueue<(LogLevel Level, string Text)> Logs { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:Accounts", connectionString);
        builder.UseSetting("ConnectionStrings:Cache", cacheConnection); // empty: no cache
        builder.UseSetting("ConnectionStrings:Messaging", messagingConnection); // empty: no worker
        builder.ConfigureLogging(logging => logging.AddProvider(new CollectingLoggerProvider(Logs)));
    }

    private sealed class CollectingLoggerProvider(ConcurrentQueue<(LogLevel, string)> logs)
        : ILoggerProvider, ILogger
    {
        public ILogger CreateLogger(string categoryName) => this;

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter) =>
            logs.Enqueue((logLevel, $"{formatter(state, exception)} {exception}"));

        public void Dispose()
        {
        }
    }
}
