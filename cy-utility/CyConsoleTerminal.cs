using Windows.Win32;
using Windows.Win32.System.Console;

namespace cysirt.foundation
{
    /// <summary>
    /// Console terminal capabilities.
    /// </summary>
    public static class CyConsoleTerminal
    {
        private static readonly object ModeLock = new();

        // Null if the mode was not changed
        private static CONSOLE_MODE? _originalMode;

        /// <summary>
        /// Enables virtual terminal sequences (e.g. true color) for the console output.
        /// </summary>
        /// <returns>True if the output is a console that processes them.</returns>
        public static bool TryEnableVirtualTerminal()
        {
            if (Console.IsOutputRedirected)
            {
                return false;
            }

            try
            {
                // Must not be closed (no using)
                var output = PInvoke.GetStdHandle_SafeHandle(STD_HANDLE.STD_OUTPUT_HANDLE);

                if (output.IsInvalid || !PInvoke.GetConsoleMode(output, out CONSOLE_MODE mode))
                {
                    return false;
                }

                if ((mode & CONSOLE_MODE.ENABLE_VIRTUAL_TERMINAL_PROCESSING) != 0)
                {
                    return true;
                }

                lock (ModeLock)
                {
                    if (!PInvoke.SetConsoleMode(output, mode | CONSOLE_MODE.ENABLE_VIRTUAL_TERMINAL_PROCESSING))
                    {
                        return false;
                    }

                    _originalMode ??= mode;

                    return true;
                }
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// Restores the console mode changed by <see cref="TryEnableVirtualTerminal"/> on exit: the console is shared with
        /// the parent process (e.g. the shell).
        /// </summary>
        public static void RestoreConsoleMode()
        {
            lock (ModeLock)
            {
                if (_originalMode is not { } mode)
                {
                    return;
                }

                _originalMode = null;

                try
                {
                    var output = PInvoke.GetStdHandle_SafeHandle(STD_HANDLE.STD_OUTPUT_HANDLE);

                    if (!output.IsInvalid)
                    {
                        PInvoke.SetConsoleMode(output, mode);
                    }
                }
                catch
                {
                    // No console
                }
            }
        }
    }
}
