using BethesdaMultitool.Core.Assets;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;

/// <summary>
///     An explicitly referenced HDPT with its selected record owner. Authored morph roles and
///     extra-part references remain in <see cref="Definition" />; no shape identity is inferred.
/// </summary>
internal sealed record NpcHeadPartSource(
    uint FormId,
    AssetRecordOwner Owner,
    HdptScanEntry Definition,
    string? MeshPath);
