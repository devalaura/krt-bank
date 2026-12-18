using System.Text.RegularExpressions;

namespace Infrastructure.Messaging;

internal static class RoutingKey
{
    // AccountCreated -> account.created
    public static string From(string eventType) =>
        Regex.Replace(eventType, "(?<!^)(?=[A-Z])", ".").ToLowerInvariant();
}
