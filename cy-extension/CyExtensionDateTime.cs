using System.Globalization;

namespace cysirt.foundation
{
    /// <summary>
    /// Extension methods for DateTime.
    /// </summary>
    public static class CyExtensionDateTime
    {
        /// <summary>
        /// Converts to an ISO 8601 string in UTC, e.g. "2026-10-13T09:45:21.7800000Z"; an unspecified time is of <paramref name="defaultKind"/>.
        /// </summary>
        public static string ToStringIso(this DateTime dateTime, DateTimeKind defaultKind = DateTimeKind.Utc)
            => dateTime.ToDateTimeOffset(defaultKind).UtcDateTime.ToString("O", CultureInfo.InvariantCulture);

        /// <summary>
        /// Converts to a DateTimeOffset; an unspecified time is of <paramref name="defaultKind"/>.
        /// </summary>
        public static DateTimeOffset ToDateTimeOffset(this DateTime dateTime, DateTimeKind defaultKind = DateTimeKind.Utc)
        {
            return dateTime.Kind switch
            {
                DateTimeKind.Utc => new DateTimeOffset(dateTime, TimeSpan.Zero),
                DateTimeKind.Local => new DateTimeOffset(dateTime),
                DateTimeKind.Unspecified => defaultKind switch
                {
                    DateTimeKind.Utc => new DateTimeOffset(DateTime.SpecifyKind(dateTime, DateTimeKind.Utc), TimeSpan.Zero),
                    DateTimeKind.Local => new DateTimeOffset(DateTime.SpecifyKind(dateTime, DateTimeKind.Local)),
                    DateTimeKind.Unspecified => throw new ArgumentOutOfRangeException(nameof(defaultKind), defaultKind, "defaultKind cannot be Unspecified when dateTime.Kind is Unspecified"),
                    _ => throw new ArgumentOutOfRangeException(nameof(defaultKind), defaultKind, "Invalid DateTimeKind for defaultKind parameter")
                },
                _ => throw new ArgumentOutOfRangeException(nameof(dateTime), dateTime.Kind, "Invalid DateTimeKind")
            };
        }
    }
}
