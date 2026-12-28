namespace cysirt.foundation
{
    /// <summary>
    /// True color, with the console color used if virtual terminal sequences are not available.
    /// </summary>
    public readonly record struct CyConsoleColor(byte Red, byte Green, byte Blue, ConsoleColor Fallback);
}
