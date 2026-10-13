using Slfx77.Multitool.Core.Browsing;

namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>The preview a selected browser node takes for movie playback.</summary>
internal enum ClassicVideoRoute
{
    /// <summary>Not a movie leaf of a source opening: every video surface is hidden.</summary>
    None,

    /// <summary>A movie leaf of a Bethesda source (FLC/CEL, Daggerfall VID, Smacker, Bink or Interplay MVE), prepared for
    /// the retained decoded session and the native player. A strict decline is stated with its reason; nothing else
    /// plays it.</summary>
    Native
}

/// <summary>Chooses, once per selection, which video preview a node goes to.</summary>
/// <remarks>This is the only routing decision the browser makes for movies. Native admission is exactly
/// <see cref="FlicPreviewPreparation.IsCandidate" />: a leaf of a Bethesda source whose extension a movie adapter claims,
/// whatever its game profile. There is no second route: the frame-timer preview that once played a movie outside a
/// source opening, or a strict decline, is retired. Routing itself reads nothing.</remarks>
internal static class ClassicVideoRouting
{
    /// <summary>Routes a node by its source opening and extension without reading any bytes.</summary>
    /// <param name="snapshot">The current source opening, or null when no source is attached.</param>
    /// <param name="node">The selected tree node.</param>
    /// <returns>Native for an admitted movie leaf; otherwise None.</returns>
    internal static ClassicVideoRoute Select(BrowserSnapshot? snapshot, AssetNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        return snapshot is not null && FlicPreviewPreparation.IsCandidate(snapshot, node)
            ? ClassicVideoRoute.Native
            : ClassicVideoRoute.None;
    }
}
