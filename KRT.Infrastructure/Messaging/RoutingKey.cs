using System.Text.RegularExpressions;

namespace KRT.Infrastructure.Messaging;

internal static class RoutingKey
{
    // AccountCreated -> account.created
    public static string From(string eventType) =>
        Regex.Replace(eventType, "(?<!^)(?=[A-Z])", ".").ToLowerInvariant();
}
