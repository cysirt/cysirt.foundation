using System.Diagnostics;
using System.Globalization;

namespace cysirt.foundation
{
    /// <summary>
    /// Extension methods for Stopwatch.
    /// </summary>
    public static class CyExtensionStopwatch
    {
        /// <summary>
        /// Gets the elapsed time as "hh:mm:ss.fff", from one day on as "d.hh:mm:ss.fff".
        /// </summary>
        public static string ToDuration(this Stopwatch stopwatch)
        {
            ArgumentNullException.ThrowIfNull(stopwatch);

            var elapsed = stopwatch.Elapsed;

            return elapsed.ToString(elapsed.Days > 0 ? @"d\.hh\:mm\:ss\.fff" : @"hh\:mm\:ss\.fff", CultureInfo.InvariantCulture);
        }
    }
}
