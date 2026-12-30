using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;

namespace cysirt.foundation
{
    /// <summary>
    /// Thread-safe logger. Control characters and unpaired surrogates in messages and scopes are escaped (e.g. "\x1B"):
    /// collected data must neither split a log entry nor act as terminal sequence.
    /// </summary>
    public sealed class CyLog
    {
        /// <summary>
        /// Log levels, combined as flags to select the enabled levels.
        /// </summary>
        [Flags]
        public enum LogLevel
        {
            /// <summary>No level (nothing is logged).</summary>
            None = 0,

            /// <summary>Details for troubleshooting (enabled by default in debug builds only).</summary>
            Debug = 1 << 0,

            /// <summary>Progress and results.</summary>
            Information = 1 << 1,

            /// <summary>Highlighted notes, e.g. the application banner.</summary>
            Notice = 1 << 2,

            /// <summary>Problems that limit the collected data, the collection continues.</summary>
            Warning = 1 << 3,

            /// <summary>Failures, e.g. a collector or the output could not run.</summary>
            Error = 1 << 4,

            /// <summary>Section separators that structure the output.</summary>
            Section = 1 << 5,

            /// <summary>All levels.</summary>
            All = Debug | Information | Notice | Warning | Error | Section
        }

        private readonly object _providersLock = new();

        // Copy on write, logging iterates without locking
        private volatile ICyLogProvider[] _providers = [];
        private volatile LogLevel _logLevels;

        private volatile Observer[] _observers = [];
        private volatile LogLevel _observedLevels;

        // Flows into tasks started within the scope
        private static readonly AsyncLocal<string?> CurrentScope = new();

        static CyLog()
        {
            Instance._logLevels =
#if DEBUG
                LogLevel.Debug |
#endif
                LogLevel.Information | LogLevel.Warning | LogLevel.Error | LogLevel.Notice | LogLevel.Section;
        }

        private CyLog() { }

        private static CyLog Instance { get; } = new();

        /// <summary>
        /// Sets which log levels are enabled.
        /// </summary>
        public static void SetLogLevels(LogLevel logLevels)
        {
            Instance._logLevels = logLevels;
        }

        /// <summary>
        /// Checks if a log level is enabled or observed.
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool IsEnabled(LogLevel logLevel)
        {
            return ((Instance._logLevels | Instance._observedLevels) & logLevel) != 0;
        }

        /// <summary>
        /// Adds a logging provider.
        /// </summary>
        public static void AddProvider(ICyLogProvider provider)
        {
            ArgumentNullException.ThrowIfNull(provider);

            var instance = Instance;

            lock (instance._providersLock)
            {
                instance._providers = [.. instance._providers, provider];
            }
        }

        /// <summary>
        /// Removes a logging provider without disposing it.
        /// </summary>
        public static void RemoveProvider(ICyLogProvider provider)
        {
            ArgumentNullException.ThrowIfNull(provider);

            var instance = Instance;

            lock (instance._providersLock)
            {
                instance._providers = [.. instance._providers.Where(item => !ReferenceEquals(item, provider))];
            }
        }

        /// <summary>
        /// Passes the entries of the given levels (level, scope, message) to an observer until the returned object is
        /// disposed, also of levels that are not enabled.
        /// </summary>
        public static IDisposable Observe(LogLevel logLevels, Action<LogLevel, string?, string> action)
        {
            ArgumentNullException.ThrowIfNull(action);

            var observer = new Observer(logLevels, action);

            SetObservers(observers => [.. observers, observer]);

            return observer;
        }

        private static void SetObservers(Func<Observer[], Observer[]> change)
        {
            var instance = Instance;

            lock (instance._providersLock)
            {
                instance._observers = change(instance._observers);
                instance._observedLevels = instance._observers.Aggregate(LogLevel.None, (levels, item) => levels | item.LogLevels);
            }
        }

        private sealed class Observer(LogLevel logLevels, Action<LogLevel, string?, string> action) : IDisposable
        {
            public LogLevel LogLevels { get; } = logLevels;

            public Action<LogLevel, string?, string> Action { get; } = action;

            public void Dispose() => SetObservers(observers => [.. observers.Where(item => !ReferenceEquals(item, this))]);
        }

        /// <summary>
        /// Removes all providers and disposes them.
        /// </summary>
        public static void Shutdown()
        {
            var instance = Instance;
            ICyLogProvider[] providers;

            lock (instance._providersLock)
            {
                providers = instance._providers;
                instance._providers = [];
            }

            foreach (var provider in providers)
            {
                try
                {
                    provider.Dispose();
                }
                catch
                {
                }
            }
        }

        /// <summary>
        /// Starts a scope, e.g. the running collector: log entries of the current execution flow carry its name until the
        /// returned object is disposed.
        /// </summary>
        public static IDisposable BeginScope(string scope)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(scope);

            var previous = CurrentScope.Value;
            CurrentScope.Value = EscapeControlCharacters(scope);

            return new Scope(previous);
        }

        private sealed class Scope(string? previous) : IDisposable
        {
            public void Dispose() => CurrentScope.Value = previous;
        }

        /// <summary>
        /// Logs a message, all providers receive the same timestamp.
        /// </summary>
        public static void Log(LogLevel logLevel, string? message)
        {
            if (!IsEnabled(logLevel))
                return;

            var timestamp = DateTimeOffset.UtcNow;
            var scope = CurrentScope.Value;
            var entry = EscapeControlCharacters(message ?? string.Empty);

            foreach (var observer in Instance._observers)
            {
                if ((observer.LogLevels & logLevel) != 0)
                {
                    observer.Action(logLevel, scope, entry);
                }
            }

            // Observed only
            if ((Instance._logLevels & logLevel) == 0)
                return;

            foreach (var provider in Instance._providers)
            {
                try
                {
                    provider.Log(timestamp, logLevel, scope, entry);
                }
                catch
                {
                    // Continue with the other providers
                }
            }
        }

        // C0, DEL and C1 as "\x1B", unpaired surrogates (possible in file names, UTF-8 would replace them with U+FFFD) as "\uD800"
        private static string EscapeControlCharacters(string text)
        {
            var span = text.AsSpan();

            if (span.IndexOfAnyInRange('\u0000', '\u001F') < 0 && span.IndexOfAnyInRange('\u007F', '\u009F') < 0 && span.IndexOfAnyInRange('\uD800', '\uDFFF') < 0)
            {
                return text;
            }

            var builder = new StringBuilder(text.Length + 16);

            for (int i = 0; i < span.Length; i++)
            {
                var c = span[i];

                if (char.IsControl(c))
                {
                    builder.Append(CultureInfo.InvariantCulture, $"\\x{(int)c:X2}");
                }
                else if (char.IsHighSurrogate(c) && i + 1 < span.Length && char.IsLowSurrogate(span[i + 1]))
                {
                    builder.Append(c).Append(span[++i]);
                }
                else if (char.IsSurrogate(c))
                {
                    builder.Append(CultureInfo.InvariantCulture, $"\\u{(int)c:X4}");
                }
                else
                {
                    builder.Append(c);
                }
            }

            return builder.ToString();
        }

        // The compiler picks the string handler overload for $"..." messages, which are only built if the level is enabled

        /// <summary>
        /// Logs an information message.
        /// </summary>
        public static void Information(string message) => Log(LogLevel.Information, message);

        /// <summary>
        /// Logs an information message, built only if the level is enabled.
        /// </summary>
        public static void Information(ref CyLogStringHandler<CyLogLevelInformation> message) => Log(ref message);

        /// <summary>
        /// Logs a warning message.
        /// </summary>
        public static void Warning(string message) => Log(LogLevel.Warning, message);

        /// <summary>
        /// Logs a warning message, built only if the level is enabled.
        /// </summary>
        public static void Warning(ref CyLogStringHandler<CyLogLevelWarning> message) => Log(ref message);

        /// <summary>
        /// Logs an error message.
        /// </summary>
        public static void Error(string message) => Log(LogLevel.Error, message);

        /// <summary>
        /// Logs an error message, built only if the level is enabled.
        /// </summary>
        public static void Error(ref CyLogStringHandler<CyLogLevelError> message) => Log(ref message);

        /// <summary>
        /// Logs a notice message.
        /// </summary>
        public static void Notice(string message) => Log(LogLevel.Notice, message);

        /// <summary>
        /// Logs a notice message, built only if the level is enabled.
        /// </summary>
        public static void Notice(ref CyLogStringHandler<CyLogLevelNotice> message) => Log(ref message);

        /// <summary>
        /// Logs a section separator.
        /// </summary>
        public static void Section(string? message = null) => Log(LogLevel.Section, message);

        /// <summary>
        /// Logs a debug message.
        /// </summary>
        public static void Debug(string message) => Log(LogLevel.Debug, message);

        /// <summary>
        /// Logs a debug message, built only if the level is enabled.
        /// </summary>
        public static void Debug(ref CyLogStringHandler<CyLogLevelDebug> message) => Log(ref message);

        private static void Log<TLevel>(ref CyLogStringHandler<TLevel> message) where TLevel : ICyLogLevel
        {
            if (message.IsEnabled)
            {
                Log(TLevel.Level, message.ToStringAndClear());
            }
        }
    }
}
