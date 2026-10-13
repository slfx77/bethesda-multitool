using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Presentation;

namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>A document <see cref="NativeDocumentLowering" /> made presentable, with its framing bounds and what it hid.</summary>
/// <param name="Document">The composed document: no layer set, no source form, no declared basis, legacy +Y up.</param>
/// <param name="Bounds">The default scene's rest-pose bounds, measured through the presenter's own pose admission.</param>
/// <param name="HiddenLayerSets">The identities of the default-off layer sets with members, which are not drawn.</param>
/// <param name="HiddenNodes">The nodes the layer lowering suppressed (members of hidden sets and every node under them).</param>
/// <param name="DrawnNodes">The visible nodes with a mesh.</param>
/// <param name="Triangles">The triangles those nodes' meshes index.</param>
/// <param name="Images">The document's images.</param>
/// <param name="PixelBytes">The RGBA8 bytes its images decode to (<see cref="NativeDocumentLowering.PixelBytes" />).</param>
internal sealed record NativeDocumentLoweringResult(
    ModelDocument Document,
    Bounds3 Bounds,
    IReadOnlyList<string> HiddenLayerSets,
    int HiddenNodes,
    int DrawnNodes,
    long Triangles,
    int Images,
    long PixelBytes);
