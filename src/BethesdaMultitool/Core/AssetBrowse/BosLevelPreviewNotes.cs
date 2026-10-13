using Slfx77.Multitool.Core.Localization;
using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>
///     What the native document preview's notes show for one Brotherhood of Steel level: the default-off layer sets it does
///     not draw and the reader's diagnostics. Holds no document, so a live-language binding over it retains no geometry.
/// </summary>
/// <param name="HiddenLayerSets">The identities of the hidden default-off layer sets with members.</param>
/// <param name="HiddenNodes">The nodes those sets suppressed.</param>
/// <param name="Diagnostics">The reader's diagnostics, in its order.</param>
internal sealed record BosLevelPreviewNotes(
    IReadOnlyList<string> HiddenLayerSets,
    int HiddenNodes,
    IReadOnlyList<SceneDiagnostic> Diagnostics)
{
    /// <summary>The resource key of the line naming the default-off layer sets the preview does not draw.</summary>
    internal const string HiddenLayersKey = "BosLevel_HiddenLayers";

    /// <summary>The resource key of the line counting the diagnostics past <see cref="MaximumDiagnosticLines" />.</summary>
    internal const string MoreNotesKey = "NativeDocument_MoreNotes";

    /// <summary>The diagnostics listed before the rest are counted.</summary>
    internal const int MaximumDiagnosticLines = 48;

    /// <summary>Whether there is anything to note.</summary>
    internal bool IsEmpty => HiddenLayerSets.Count == 0 && Diagnostics.Count == 0;

    /// <summary>
    ///     The notes text: a line naming the hidden default-off layer sets, then each diagnostic's message, at most
    ///     <see cref="MaximumDiagnosticLines" /> of them and a line counting the rest.
    /// </summary>
    /// <param name="catalog">The display catalog, which resolves the keyed lines and any keyed diagnostic.</param>
    /// <returns>The text, one note per line; empty when <see cref="IsEmpty" />.</returns>
    internal string Format(IStringCatalog catalog)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        var lines = new List<string>(Math.Min(Diagnostics.Count, MaximumDiagnosticLines) + 2);
        if (HiddenLayerSets.Count > 0)
        {
            lines.Add(catalog.Format(HiddenLayersKey, string.Join(", ", HiddenLayerSets), HiddenNodes));
        }

        var shown = Math.Min(Diagnostics.Count, MaximumDiagnosticLines);
        for (var index = 0; index < shown; index++)
        {
            lines.Add(Diagnostics[index].Message.Resolve(catalog));
        }

        if (Diagnostics.Count > shown)
        {
            lines.Add(catalog.Format(MoreNotesKey, Diagnostics.Count - shown));
        }

        return string.Join(Environment.NewLine, lines);
    }
}
