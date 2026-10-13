using Slfx77.Multitool.Core.Browsing;

namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>The preview a selected browser node takes for movie playback.</summary>
internal enum ClassicVideoRoute
{
    /// <summary>Not a movie: every video surface is hidden.</summary>
    None,

    /// <summary>A movie leaf of a Bethesda source (FLC/CEL, Daggerfall VID, Smacker, Bink or Interplay MVE), prepared for
    /// the retained decoded session and the native player. A strict decline plays the bytes already read through the
    /// detached legacy frames.</summary>
    Native,

    /// <summary>A playable movie the native route does not admit (no source opening, or one that is not a Bethesda
    /// source), played by the existing frame-timer preview and its own transport; a strict native decline also ends up
    /// in that preview.</summary>
    Legacy
}

/// <summary>Chooses, once per selection, which video preview a node goes to.</summary>
/// <remarks>This is the only routing decision the browser makes for movies. Native admission is exactly
/// <see cref="FlicPreviewPreparation.IsCandidate" />: a leaf of a Bethesda source whose extension a movie clip opens,
/// whatever its game profile. A strict decline inside that route hands the bytes it already read to the same detached
/// frames the legacy route decodes, so a node routed natively is never read twice. Routing itself reads nothing.</remarks>
internal static class ClassicVideoRouting
{
    /// <summary>Routes a node by its source opening and extension without reading any bytes.</summary>
    /// <param name="snapshot">The current source opening, or null when no source is attached.</param>
    /// <param name="node">The selected tree node.</param>
    /// <returns>Native for an admitted movie leaf; Legacy for any other playable movie; otherwise None.</returns>
    internal static ClassicVideoRoute Select(BrowserSnapshot? snapshot, AssetNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        if (snapshot is not null && FlicPreviewPreparation.IsCandidate(snapshot, node))
        {
            return ClassicVideoRoute.Native;
        }

        return ClassicVideoClip.CanOpenAnyVideo(node) ? ClassicVideoRoute.Legacy : ClassicVideoRoute.None;
    }
}
