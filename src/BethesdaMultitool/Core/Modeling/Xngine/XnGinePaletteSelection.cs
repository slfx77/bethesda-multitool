using System.Text.Json.Nodes;
using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Modeling.Xngine;

/// <summary>
///     Which palette a Daggerfall or Redguard read's images and solid colors use, and why (cut-1c plan section 5): the
///     choice is an interpretation of its own, separate from how the palette's bytes expand, so its rule and provenance
///     travel with every image and material row that depends on it.
/// </summary>
/// <param name="Palette">The document palette ordinal, or null when the chosen file is unavailable.</param>
/// <param name="What">What was chosen (for example "Redguard world palette").</param>
/// <param name="Provenance">ReverseEngineered for the games' own rules, Assumed for a fallback.</param>
/// <param name="Evidence">Why this palette applies.</param>
/// <param name="Reason">Why no palette is available, or null.</param>
internal sealed record XnGinePaletteSelection(
    int? Palette,
    string What,
    SceneValueProvenance Provenance,
    string Evidence,
    string? Reason)
{
    /// <summary>The selection as a native-row field.</summary>
    public JsonObject ToJson()
    {
        return new JsonObject
        {
            ["rule"] = What,
            ["provenance"] = Provenance.ToString(),
            ["evidence"] = Evidence
        };
    }
}
