using BethesdaMultitool.Core.Assets;
using BethesdaMultitool.Core.Formats.Esm.Plugin.AssetPacking;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.WorldData;

namespace BethesdaMultitool.Core.Formats.Fallout4.Precombined;

/// <summary>
///     What the per-cell bake needs to know about Fallout 4 precombined art (FO4-PRECOMBINE rule R6b, BMT's art gate,
///     not the engine's): whether any <c>* - Geometry.csg</c> is mounted, whether a key's <c>_OC.NIF</c> resolves
///     in the mounted mesh sources, and, for one that does not, whether it is in a mesh source of a mount's directory
///     that is not mounted (BMT's guard 2, FO4-HIDE-ABSENT rule row 10). It owns nothing: the archive set and the
///     geometry set belong to the reference pipeline and its mesh cache.
/// </summary>
/// <param name="meshArchives">The mesh sources the decoder reads the NIF from.</param>
/// <param name="geometry">The geometry set the decoder reads the records from; null when no <c>.csg</c> exists.</param>
internal sealed class CombinedArtSource(MeshArchiveSet meshArchives, Lazy<CombinedSharedGeometrySet?> geometry)
    : ICombinedArtSource
{
    /// <summary>Whether a geometry set exists. The first call enumerates the directories; no file is opened.</summary>
    public bool HasGeometryFiles => geometry.Value is not null;

    /// <summary>
    ///     Whether <paramref name="modelPath" /> resolves to one entry of the mounted mesh sources, by the path the
    ///     decoder will ask for (<see cref="ReferenceModelPath.Normalize" />) and a recent probe
    ///     (<see cref="MeshArchiveSet.ContainsRecent" />). No bytes are read.
    /// </summary>
    /// <param name="modelPath">The R7 path, e.g. <c>PreCombined\0000E095_00000000_OC.NIF</c>.</param>
    /// <returns>True when the NIF can be drawn from.</returns>
    public bool HasModel(string modelPath) => meshArchives.ContainsRecent(ReferenceModelPath.Normalize(modelPath));

    /// <summary>
    ///     Whether <paramref name="modelPath" />, which does not resolve in the mounted mesh sources, is in a mesh
    ///     archive or loose file that BMT's discovery finds in the directory of a mount but that is not mounted
    ///     (<see cref="MeshArchiveSet.ExistsOutsideMounts" />, by the path <see cref="HasModel" /> asks for). BMT's guard
    ///     2 (FO4-HIDE-ABSENT rule row 10), not the engine's. The first call discovers and indexes the unmounted archives
    ///     by name; no model bytes are read. It also answers true for a path the mounted sources hold but cannot select
    ///     (<see cref="MeshArchiveSet.IsUnselectableRecent" />: ambiguous, or a mount whose check failed; review B1):
    ///     such a key is not known to be absent, so it is kept like an unmounted one. Unreadable sibling directories,
    ///     archive metadata or loose paths also prevent proof of absence and keep per-reference drawing.
    /// </summary>
    /// <param name="modelPath">The R7 path, e.g. <c>PreCombined\0000E095_00000001_OC.NIF</c>.</param>
    /// <returns>True when the NIF exists outside the mounts or source checks cannot prove its absence.</returns>
    public bool IsInUnmountedSource(string modelPath)
    {
        var path = ReferenceModelPath.Normalize(modelPath);
        return meshArchives.IsUnselectableRecent(path) || meshArchives.ExistsOutsideMounts(path);
    }

    /// <summary>
    ///     The directories the <c>.csg</c> files are looked for in, in mount order: the directory of each archive mount
    ///     and each loose-directory mount itself (a loose mount is the Data folder), each once, ordinal-ignore-case
    ///     (<see cref="MeshArchiveSet.MountDirectories" />, the rule guard 2 shares).
    /// </summary>
    /// <param name="plan">The mesh sources' plan.</param>
    /// <returns>The directories.</returns>
    internal static IReadOnlyList<string> GeometryDirectories(AssetSourcePlan plan) =>
        MeshArchiveSet.MountDirectories(plan);
}
