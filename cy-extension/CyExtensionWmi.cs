using System.Globalization;

namespace cysirt.foundation
{
    /// <summary>
    /// Namespaces and values of WMI (see <see cref="CyWmiConnection"/>).
    /// </summary>
    public static class CyExtensionWmi
    {
        // E.g. MSFT_NetTCPConnection, MSFT_NetUDPEndpoint, MSFT_DNSClientCache
        public const string NamespaceStandardCimv2 = @"\\.\ROOT\StandardCimv2";

        /// <summary>
        /// Converts a CIM_DATETIME ("yyyyMMddHHmmss.ffffff+UUU", offset in minutes) to UTC, null if not a valid absolute time.
        /// </summary>
        public static DateTimeOffset? ToDateTimeOffset(object? value)
        {
            if (value is not string dmtf || dmtf.Length != 25 || (dmtf[21] != '+' && dmtf[21] != '-'))
            {
                return null;
            }

            if (!DateTime.TryParseExact(dmtf.AsSpan(0, 21), "yyyyMMddHHmmss.ffffff", CultureInfo.InvariantCulture, DateTimeStyles.None, out var dateTime) ||
                !int.TryParse(dmtf.AsSpan(22, 3), NumberStyles.None, CultureInfo.InvariantCulture, out var offsetMinutes))
            {
                return null;
            }

            var offset = TimeSpan.FromMinutes(dmtf[21] == '-' ? -offsetMinutes : offsetMinutes);

            return new DateTimeOffset(dateTime, offset).ToUniversalTime();
        }
    }
}
