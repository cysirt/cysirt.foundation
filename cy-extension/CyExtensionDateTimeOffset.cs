using System.Globalization;

namespace cysirt.foundation
{
    /// <summary>
    /// Extension methods for DateTimeOffset.
    /// </summary>
    public static class CyExtensionDateTimeOffset
    {
        /// <summary>
        /// Converts to an ISO 8601 string in UTC, e.g. "2026-10-13T09:45:21.7800000Z".
        /// </summary>
        public static string ToStringIso(this DateTimeOffset dateTimeOffset)
            => dateTimeOffset.UtcDateTime.ToString("O", CultureInfo.InvariantCulture);
    }
}
