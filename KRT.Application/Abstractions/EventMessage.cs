namespace KRT.Application.Abstractions;

/// <summary>An event as stored in the outbox: <c>Content</c> is the JSON that is published.</summary>
public sealed record EventMessage(Guid EventId, string Type, string Content);
