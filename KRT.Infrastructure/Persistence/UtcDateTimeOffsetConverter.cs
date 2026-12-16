using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace KRT.Infrastructure.Persistence;

// Npgsql only writes DateTimeOffset with offset 0 to "timestamp with time zone".
// Converting on the way in lets any offset be saved; the instant does not change.
public class UtcDateTimeOffsetConverter() : ValueConverter<DateTimeOffset, DateTimeOffset>(
    value => value.ToUniversalTime(),
    value => value);
