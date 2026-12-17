namespace KRT.Infrastructure.Messaging;

/// <summary>The broker cannot be used right now, whatever the event is.</summary>
internal sealed class MessagingUnavailableException(Exception innerException)
    : Exception("RabbitMQ is unavailable.", innerException);
