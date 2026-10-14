using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Formats.Xngine.Flic;

/// <summary>
///     Chooses the <see cref="FlicPlayback" /> a FLIC takes from the game its source declares and the entry's place in
///     that source: the one rule the browser's player, the gallery's poster and the CLI's <c>video</c> commands share.
/// </summary>
/// <remarks>
///     <para>
///         Arena's player draws the FLICs Arena ships: the 20 at its data root (17 <c>.FLC</c> and 3 <c>.CEL</c>, the
///         same bytes on the 1994 CD and in the Steam install). ACD.EXE names 15 of them by bare file name, so it opens
///         them from the data directory; the other five (END01.FLC, END02.FLC, JAGARDTH.FLC, JAGRSHLD.FLC and
///         WARHAFT.FLC) it names nowhere, and they draw the same under either playback. So an entry of a source
///         recognized as Arena takes <see cref="FlicPlayback.ArenaAcd" /> when it sits at the source's root (a loose file
///         of the install root, an entry of the install's <c>GLOBAL.BSA</c>, a file at the root of the CD image) and the
///         format anywhere below it.
///     </para>
///     <para>
///         The root rule is what keeps the CD's two bundled demos right. <c>DEMOS\NCAA2</c> (45 FLICs, played by its own
///         DEMO.EXE) and <c>DEMOS\DELTAV</c> (ANIM.001 and 25 entries of its own GLOBAL.BSA, played by D.EXE) are not
///         drawn by ACD.EXE, and Arena's fill would change 1,648 of their 3,800 display frames (59 of the 71 files,
///         measured 2026-10-13). D.EXE shares the fill but places it through the cel's screen origin, which no playback
///         here models yet; NCAA's player has not been read.
///     </para>
///     <para>
///         Every other game, and a source no game was recognized for, takes <see cref="FlicPlayback.Format" />:
///         Daggerfall's and Battlespire's players fill a pair correctly.
///     </para>
/// </remarks>
internal static class FlicPlaybackRouting
{
    /// <summary>The playback of one FLIC entry.</summary>
    /// <param name="game">The game the source declares, or null when none was recognized.</param>
    /// <param name="pathInSource">
    ///     The entry's path inside its source: a virtual path, an archive entry name, or a loose file's name when its
    ///     directory is the source.
    /// </param>
    /// <returns>
    ///     <see cref="FlicPlayback.ArenaAcd" /> for an entry at the root of an Arena source; otherwise
    ///     <see cref="FlicPlayback.Format" />.
    /// </returns>
    internal static FlicPlayback Select(BethesdaGame? game, string pathInSource)
    {
        ArgumentNullException.ThrowIfNull(pathInSource);
        return game == BethesdaGame.Arena && IsAtRoot(pathInSource) ? FlicPlayback.ArenaAcd : FlicPlayback.Format;
    }

    /// <summary>True for a path with no directory part, once its separators are normalized and a leading one dropped.</summary>
    private static bool IsAtRoot(string path)
    {
        var normalized = path.Replace('/', '\\').TrimStart('\\');
        return normalized.Length > 0 && !normalized.Contains('\\', StringComparison.Ordinal);
    }
}
