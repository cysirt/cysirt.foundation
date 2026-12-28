namespace cysirt.foundation
{
    /// <summary>
    /// Marker for a log level, type argument of <see cref="CyLogStringHandler{TLevel}"/>.
    /// </summary>
    public interface ICyLogLevel
    {
        /// <summary>
        /// The log level of the marker.
        /// </summary>
        static abstract CyLog.LogLevel Level { get; }
    }
}
