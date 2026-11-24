namespace BethesdaMultitool.CLI.Shared;

/// <summary>
///     Where the Windows executable registers its native captures (CORE-SPLIT): this library compiles once for every
///     platform, so the Windows-only code it once reached through <c>#if WINDOWS_GUI</c> is reached through
///     <see cref="Backend" /> instead.
/// </summary>
internal static class WindowsNativeCapture
{
    /// <summary>
    ///     The registered captures: set once by <c>Program.Main</c> in the Windows executable, before any command or
    ///     window runs; null in the portable executable and in the test host, where every caller takes the portable
    ///     path it took before (the text of its old <c>#else</c> branch).
    /// </summary>
    internal static IWindowsNativeCapture? Backend { get; set; }
}
