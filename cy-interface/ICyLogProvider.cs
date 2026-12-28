namespace cysirt.foundation
{
    /// <summary>
    /// Logging provider of <see cref="CyLog"/>: must be thread-safe and ignore entries after Dispose.
    /// </summary>
    public interface ICyLogProvider : IDisposable
    {
        /// <summary>
        /// Writes a log entry of an enabled level; control characters are already escaped, <paramref name="scope"/> is
        /// null outside of a scope.
        /// </summary>
        void Log(DateTimeOffset timestamp, CyLog.LogLevel logLevel, string? scope, string message);
    }
}
