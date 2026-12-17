namespace KRT.Application.Abstractions;

/// <summary>
/// An event as stored in the outbox: <c>Content</c> is the JSON that is published, and
/// <c>OccurredAt</c> is when the account changed.
/// </summary>
public sealed record EventMessage(Guid EventId, string Type, string Content, DateTimeOffset OccurredAt);
