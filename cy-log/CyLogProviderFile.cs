using System.Globalization;

namespace cysirt.foundation
{
    /// <summary>
    /// File logging provider, write errors are ignored.
    /// </summary>
    public sealed class CyLogProviderFile : ICyLogProvider
    {
        private readonly StreamWriter _writer;
        private readonly object _writeLock = new();
        private bool _disposed;

        private CyLogProviderFile(StreamWriter writer)
        {
            _writer = writer;
        }

        /// <summary>
        /// Creates the provider and a missing directory of the log file.
        /// </summary>
        /// <exception cref="IOException">The log file or its directory cannot be created or opened.</exception>
        /// <exception cref="UnauthorizedAccessException">Access to the log file or its directory is denied.</exception>
        public static ICyLogProvider Create(string fileName, bool append = true)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(fileName);

            var directoryName = Path.GetDirectoryName(Path.GetFullPath(fileName));

            if (!string.IsNullOrEmpty(directoryName))
            {
                Directory.CreateDirectory(directoryName);
            }

            var writer = new StreamWriter(fileName, append, System.Text.Encoding.UTF8)
            {
                AutoFlush = true
            };

            return new CyLogProviderFile(writer);
        }

        /// <summary>
        /// Writes a log entry with timestamp (UTC, milliseconds) and level, a section without message as empty line.
        /// </summary>
        public void Log(DateTimeOffset timestamp, CyLog.LogLevel logLevel, string? scope, string message)
        {
            if (_disposed) return;

            var level = logLevel switch
            {
                CyLog.LogLevel.Information => "INFORMATION",
                CyLog.LogLevel.Warning => "WARNING",
                CyLog.LogLevel.Error => "ERROR",
                CyLog.LogLevel.Notice => "NOTICE",
                CyLog.LogLevel.Debug => "DEBUG",
                CyLog.LogLevel.Section => "SECTION",
                _ => logLevel.ToString().ToUpperInvariant()
            };

            var logEntry = logLevel == CyLog.LogLevel.Section && string.IsNullOrEmpty(message)
                ? string.Empty
                : $"{timestamp.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture)} [{level}] {(scope != null ? $"[{scope}] " : string.Empty)}{message}";

            lock (_writeLock)
            {
                if (_disposed) return;

                try
                {
                    _writer.WriteLine(logEntry);
                }
                catch
                {
                }
            }
        }

        /// <summary>
        /// Closes the log file, further entries are ignored.
        /// </summary>
        public void Dispose()
        {
            if (_disposed)
                return;

            lock (_writeLock)
            {
                if (_disposed)
                    return;

                _disposed = true;
                _writer.Dispose();
            }
        }
    }
}
