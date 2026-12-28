using System.Globalization;
using System.Runtime.CompilerServices;

namespace cysirt.foundation
{
    /// <summary>Marker for <see cref="CyLog.LogLevel.Debug"/>.</summary>
    public readonly struct CyLogLevelDebug : ICyLogLevel
    {
        public static CyLog.LogLevel Level => CyLog.LogLevel.Debug;
    }

    /// <summary>Marker for <see cref="CyLog.LogLevel.Information"/>.</summary>
    public readonly struct CyLogLevelInformation : ICyLogLevel
    {
        public static CyLog.LogLevel Level => CyLog.LogLevel.Information;
    }

    /// <summary>Marker for <see cref="CyLog.LogLevel.Notice"/>.</summary>
    public readonly struct CyLogLevelNotice : ICyLogLevel
    {
        public static CyLog.LogLevel Level => CyLog.LogLevel.Notice;
    }

    /// <summary>Marker for <see cref="CyLog.LogLevel.Warning"/>.</summary>
    public readonly struct CyLogLevelWarning : ICyLogLevel
    {
        public static CyLog.LogLevel Level => CyLog.LogLevel.Warning;
    }

    /// <summary>Marker for <see cref="CyLog.LogLevel.Error"/>.</summary>
    public readonly struct CyLogLevelError : ICyLogLevel
    {
        public static CyLog.LogLevel Level => CyLog.LogLevel.Error;
    }

    /// <summary>
    /// Interpolated string handler for log messages: not built if the log level is disabled, formatted with the invariant culture.
    /// </summary>
    [InterpolatedStringHandler]
    public ref struct CyLogStringHandler<TLevel> where TLevel : ICyLogLevel
    {
        private DefaultInterpolatedStringHandler _builder;
        private readonly bool _enabled;

        /// <summary>
        /// Called by the compiler; it skips all Append calls if <paramref name="shouldAppend"/> is false.
        /// </summary>
        public CyLogStringHandler(int literalLength, int formattedCount, out bool shouldAppend)
        {
            shouldAppend = _enabled = CyLog.IsEnabled(TLevel.Level);
            _builder = shouldAppend ? new DefaultInterpolatedStringHandler(literalLength, formattedCount, CultureInfo.InvariantCulture) : default;
        }

        internal readonly bool IsEnabled => _enabled;

        /// <summary>Called by the compiler.</summary>
        public void AppendLiteral(string value) => _builder.AppendLiteral(value);

        /// <summary>Called by the compiler.</summary>
        public void AppendFormatted<T>(T value) => _builder.AppendFormatted(value);

        /// <summary>Called by the compiler.</summary>
        public void AppendFormatted<T>(T value, string? format) => _builder.AppendFormatted(value, format);

        /// <summary>Called by the compiler.</summary>
        public void AppendFormatted<T>(T value, int alignment, string? format = null) => _builder.AppendFormatted(value, alignment, format);

        /// <summary>Called by the compiler.</summary>
        public void AppendFormatted(ReadOnlySpan<char> value) => _builder.AppendFormatted(value);

        /// <summary>Called by the compiler.</summary>
        public void AppendFormatted(string? value) => _builder.AppendFormatted(value);

        internal string ToStringAndClear() => _builder.ToStringAndClear();
    }
}
