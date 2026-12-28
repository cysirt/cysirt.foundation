using System.Diagnostics;
using System.Text;

namespace cysirt.foundation
{
    /// <summary>
    /// Console logging provider with colors and an optional status line below the last log entry.
    /// </summary>
    public sealed class CyLogProviderConsole : ICyLogProvider
    {
        // Milliseconds
        private const int StatusInterval = 100;

        // For consoles without braille font
        private static readonly string[] AsciiFrames = ["|", "/", "-", "\\"];

        // Log entries and status line never interleave
        private readonly object _consoleLock = new();
        private bool _disposed;

        private Timer? _statusTimer;
        private string[] _statusFrames = AsciiFrames;
        private bool _statusVirtualTerminal;
        private bool _statusCursorVisible = true;
        private long _statusStart;
        private int _statusFrame;
        private int _statusWidth;
        private string _statusPrimary = string.Empty;
        private string? _statusSecondary;

        // Null for the default colors
        private readonly string? _spinnerSequence;
        private readonly ConsoleColor? _spinnerFallback;
        private readonly string? _textSequence;
        private readonly ConsoleColor? _textFallback;
        private readonly string? _backgroundSequence;
        private readonly ConsoleColor? _backgroundFallback;

        // One space in front on a background
        private readonly string _statusIndent;

        private CyLogProviderConsole(CyConsoleColor? spinnerColor, CyConsoleColor? textColor, CyConsoleColor? backgroundColor)
        {
            _statusIndent = backgroundColor != null ? " " : string.Empty;
            _spinnerSequence = ToSequence(spinnerColor);
            _spinnerFallback = spinnerColor?.Fallback;
            _textSequence = ToSequence(textColor);
            _textFallback = textColor?.Fallback;
            _backgroundSequence = ToSequence(backgroundColor, background: true);
            _backgroundFallback = backgroundColor?.Fallback;
        }

        /// <summary>
        /// Creates a new console logging provider.
        /// </summary>
        /// <param name="spinnerColor">Color of the status line spinner, null for the default.</param>
        /// <param name="textColor">Color of the status line text, null for the default colors of its parts.</param>
        /// <param name="backgroundColor">Background of the whole status line, null for none.</param>
        public static CyLogProviderConsole Create(CyConsoleColor? spinnerColor = null, CyConsoleColor? textColor = null, CyConsoleColor? backgroundColor = null) =>
            new(spinnerColor, textColor, backgroundColor);

        /// <summary>
        /// Writes a log entry in the color of its level, a section without message as empty line.
        /// </summary>
        public void Log(DateTimeOffset timestamp, CyLog.LogLevel logLevel, string? scope, string message)
        {
            if (_disposed || message == null)
                return;

            var (foregroundColor, backgroundColor) = GetColors(logLevel);

            var entry = logLevel == CyLog.LogLevel.Section && string.IsNullOrEmpty(message)
                ? string.Empty
                : scope != null ? $"[{scope}] {message}" : message;

            lock (_consoleLock)
            {
                if (_disposed) return;

                // The entry takes the place of the status line, which is drawn again below it
                ClearStatus();

                var originalForegroundColor = Console.ForegroundColor;
                var originalBackgroundColor = Console.BackgroundColor;

                try
                {
                    if (foregroundColor.HasValue)
                        Console.ForegroundColor = foregroundColor.Value;
                    if (backgroundColor.HasValue)
                        Console.BackgroundColor = backgroundColor.Value;

                    Console.WriteLine(entry);
                }
                finally
                {
                    Console.ForegroundColor = originalForegroundColor;
                    Console.BackgroundColor = originalBackgroundColor;
                }

                DrawStatus();
            }
        }

        /// <summary>
        /// Shows the status line, not if the output is redirected.
        /// </summary>
        public void StartStatus()
        {
            if (Console.IsOutputRedirected)
            {
                return;
            }

            lock (_consoleLock)
            {
                if (_disposed || _statusTimer != null)
                {
                    return;
                }

                _statusVirtualTerminal = CyConsoleTerminal.TryEnableVirtualTerminal();
                _statusFrames = SupportsBraille() ? CreateRingFrames() : AsciiFrames;
                _statusStart = Stopwatch.GetTimestamp();
                _statusFrame = 0;

                try
                {
                    _statusCursorVisible = Console.CursorVisible;
                    Console.CursorVisible = false;
                }
                catch
                {
                    // No console
                }

                _statusTimer = new Timer(_ => AdvanceStatus(), null, 0, StatusInterval);
            }
        }

        /// <summary>
        /// Sets the text of the status line, e.g. "4/14" (highlighted) and "process".
        /// </summary>
        public void SetStatus(string primary, string? secondary = null)
        {
            // Null would make the status timer throw on a thread pool thread, which ends the process
            ArgumentNullException.ThrowIfNull(primary);

            lock (_consoleLock)
            {
                _statusPrimary = primary;
                _statusSecondary = secondary;

                DrawStatus();
            }
        }

        /// <summary>
        /// Removes the status line.
        /// </summary>
        public void StopStatus()
        {
            Timer? timer;

            lock (_consoleLock)
            {
                timer = _statusTimer;

                if (timer == null)
                {
                    return;
                }

                ClearStatus();

                _statusTimer = null;

                try
                {
                    Console.CursorVisible = _statusCursorVisible;
                }
                catch
                {
                    // No console
                }
            }

            timer.Dispose();
        }

        private void AdvanceStatus()
        {
            lock (_consoleLock)
            {
                if (_statusTimer == null || _disposed)
                {
                    return;
                }

                _statusFrame++;

                DrawStatus();
            }
        }

        // Called within the lock
        private void DrawStatus()
        {
            if (_statusTimer == null)
            {
                return;
            }

            var spinner = _statusFrames[_statusFrame % _statusFrames.Length];
            var elapsed = Stopwatch.GetElapsedTime(_statusStart);
            // The "h" format would only show the hours of the last day
            var time = elapsed.TotalHours >= 1 ? $@"{(int)elapsed.TotalHours}:{elapsed:mm\:ss}" : elapsed.ToString(@"mm\:ss");

            var secondary = _statusSecondary;
            var maximum = GetMaximumWidth();

            // A wrapped line cannot be erased, the secondary part is shortened
            var fixedLength = _statusIndent.Length + spinner.Length + 1 + _statusPrimary.Length + 3 + time.Length;

            if (secondary != null)
            {
                var available = maximum - fixedLength - 1;

                secondary = available <= 1 ? null : secondary.Length > available ? secondary[..(available - 1)] + "…" : secondary;
            }

            var length = fixedLength + (secondary != null ? secondary.Length + 1 : 0);

            try
            {
                if (_statusVirtualTerminal)
                {
                    // ESC[K erases remainders of a longer previous status, in the background color up to the end of the line
                    var builder = new StringBuilder("\r");

                    builder.Append(_backgroundSequence).Append(_statusIndent).Append(_spinnerSequence ?? "\u001b[96m").Append(spinner).Append(' ');
                    builder.Append(_textSequence ?? "\u001b[97m").Append(_statusPrimary);

                    if (secondary != null)
                    {
                        builder.Append(' ').Append(_textSequence ?? "\u001b[37m").Append(secondary);
                    }

                    builder.Append(_textSequence ?? "\u001b[90m").Append(" · ").Append(time).Append("\u001b[K\u001b[0m");

                    Console.Write(builder.ToString());

                    _statusWidth = length;
                }
                else
                {
                    var originalForeground = Console.ForegroundColor;
                    var originalBackground = Console.BackgroundColor;

                    if (_backgroundFallback is { } background)
                    {
                        Console.BackgroundColor = background;
                    }

                    Console.Write("\r" + _statusIndent);
                    Write(spinner + " ", _spinnerFallback ?? ConsoleColor.Cyan);
                    Write(_statusPrimary, _textFallback ?? ConsoleColor.White);

                    if (secondary != null)
                    {
                        Write(" " + secondary, _textFallback ?? ConsoleColor.Gray);
                    }

                    Write(" - " + time, _textFallback ?? ConsoleColor.DarkGray);

                    // Spaces over the remainders of a longer previous status, with a background up to the end of the line
                    var width = _backgroundFallback != null ? Math.Max(maximum, length) : length;
                    var padding = Math.Max(_statusWidth, width) - length;

                    if (padding > 0)
                    {
                        Console.Write(new string(' ', padding));
                    }

                    Console.ForegroundColor = originalForeground;
                    Console.BackgroundColor = originalBackground;

                    _statusWidth = width;
                }
            }
            catch
            {
                // Must never break the logging
            }
        }

        // Leaves the cursor at the start of the empty last line, called within the lock
        private void ClearStatus()
        {
            if (_statusTimer == null || _statusWidth == 0)
            {
                return;
            }

            try
            {
                Console.Write(_statusVirtualTerminal ? "\r\u001b[2K" : "\r" + new string(' ', _statusWidth) + "\r");
            }
            catch
            {
                // Must never break the logging
            }

            _statusWidth = 0;
        }

        private static void Write(string text, ConsoleColor color)
        {
            Console.ForegroundColor = color;
            Console.Write(text);
        }

        private static string? ToSequence(CyConsoleColor? color, bool background = false) =>
            color is { } value ? $"\u001b[{(background ? 48 : 38)};2;{value.Red};{value.Green};{value.Blue}m" : null;

        private static int GetMaximumWidth()
        {
            try
            {
                // One character less than the window: writing the last column moves the cursor to the next line
                return Math.Max(20, Console.WindowWidth - 1);
            }
            catch
            {
                return 79;
            }
        }

        // Windows Terminal and Visual Studio Code have braille fonts, the classic console has not
        private static bool SupportsBraille() =>
            !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("WT_SESSION")) ||
            string.Equals(Environment.GetEnvironmentVariable("TERM_PROGRAM"), "vscode", StringComparison.OrdinalIgnoreCase);

        // Ring of braille dots over two characters (border of a 4×4 dot grid) with a gap of two dots running clockwise
        private static string[] CreateRingFrames()
        {
            // Bit of a dot by column and row
            int[][] bits = [[0x01, 0x02, 0x04, 0x40], [0x08, 0x10, 0x20, 0x80]];

            // Clockwise from the top left
            (int X, int Y)[] ring = [(0, 0), (1, 0), (2, 0), (3, 0), (3, 1), (3, 2), (3, 3), (2, 3), (1, 3), (0, 3), (0, 2), (0, 1)];

            var frames = new string[ring.Length];

            for (int frame = 0; frame < ring.Length; frame++)
            {
                int left = 0, right = 0;

                for (int i = 0; i < ring.Length; i++)
                {
                    // Gap
                    if ((i - frame + ring.Length) % ring.Length <= 1)
                    {
                        continue;
                    }

                    var (x, y) = ring[i];
                    var bit = bits[x & 1][y];

                    if (x < 2) left |= bit; else right |= bit;
                }

                frames[frame] = new string([(char)(0x2800 + left), (char)(0x2800 + right)]);
            }

            return frames;
        }

        private static (ConsoleColor?, ConsoleColor?) GetColors(CyLog.LogLevel logLevel)
        {
            return logLevel switch
            {
                CyLog.LogLevel.Information => (ConsoleColor.White, null),
                CyLog.LogLevel.Warning => (ConsoleColor.Yellow, null),
                CyLog.LogLevel.Error => (ConsoleColor.Red, null),
                CyLog.LogLevel.Notice => (ConsoleColor.White, ConsoleColor.Blue),
                CyLog.LogLevel.Debug => (ConsoleColor.DarkGray, null),
                CyLog.LogLevel.Section => (ConsoleColor.White, null),
                _ => (null, null)
            };
        }

        /// <summary>
        /// Removes the status line, further entries are ignored.
        /// </summary>
        public void Dispose()
        {
            // First, so a concurrent StartStatus cannot start a status line after it stopped
            lock (_consoleLock)
            {
                _disposed = true;
            }

            StopStatus();
        }
    }
}
