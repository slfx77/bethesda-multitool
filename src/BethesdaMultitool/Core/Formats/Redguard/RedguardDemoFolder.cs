namespace BethesdaMultitool.Core.Formats.Redguard;

/// <summary>
///     Recognizes the game folder of the 1998 Redguard demo (its <c>Common_Files</c>). Explore asks only on its branch
///     for a source without records, to say why such a folder lists no actors; nothing here reads the demo as a game.
///     ⚠ Since RG-DEMO-DETECT the profile's install markers accept the demo's <c>ENGDEMO.RTX</c> (the database its
///     <c>SYSTEM.INI</c> names) beside <c>ENGLISH.RTX</c>, so the demo's folder opens as a Redguard install with
///     records and Explore no longer reaches this check for it; the check and its sentence stay until the Actors tab's
///     own work retires them.
///     <para>
///         The folder holds <c>WORLD.INI</c> and a <c>SYSTEM.INI</c> whose <c>[debug] demo_version</c> reads non-zero
///         through the game's own INI reader (<see cref="RedguardSystemIni.ReadInteger" />): the demo's file sets
///         <c>demo_version=1</c>, the Steam release's has no such key (both read 2026-11-24). Which code of the game
///         reads the key is not known: it is a mark of the file, not a behavior. A <c>SYSTEM.INI</c> that cannot be
///         read, or that is larger than <see cref="MaximumSystemIniBytes" />, is not the demo's (the demo's holds 5,290
///         bytes).
///     </para>
/// </summary>
internal static class RedguardDemoFolder
{
    /// <summary>The section of <c>SYSTEM.INI</c> that carries the demo's mark.</summary>
    public const string MarkSection = "debug";

    /// <summary>The key the demo's <c>SYSTEM.INI</c> sets to 1.</summary>
    public const string MarkKey = "demo_version";

    /// <summary>The largest <c>SYSTEM.INI</c> read; a larger file is not the demo's.</summary>
    public const long MaximumSystemIniBytes = 1 << 20;

    /// <summary>Whether <paramref name="folder" /> is the Redguard demo's game folder.</summary>
    /// <param name="folder">The folder Explore opened; a file or a missing path is not the demo's folder.</param>
    /// <returns>True when the folder holds WORLD.INI and a SYSTEM.INI whose demo mark is set.</returns>
    public static bool Matches(string folder)
    {
        ArgumentNullException.ThrowIfNull(folder);
        var systemIni = new FileInfo(Path.Combine(folder, RedguardSystemIni.FileName));
        if (!File.Exists(Path.Combine(folder, RedguardWorldIni.FileName)) || !systemIni.Exists ||
            systemIni.Length > MaximumSystemIniBytes)
        {
            return false;
        }

        try
        {
            return RedguardSystemIni.ReadInteger(File.ReadAllBytes(systemIni.FullName), MarkSection, MarkKey) != 0;
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
