namespace BethesdaMultitool.Core.Formats.Esm.Plugin.AssetPacking;

/// <summary>A mesh lookup that a <see cref="MeshArchiveSet" /> answers without a read receipt from its source plan.</summary>
internal enum MeshArchiveObservationKind
{
    /// <summary><see cref="MeshArchiveSet.TryResolvePath" />: whether a path resolves, without reading it.</summary>
    PathProbe,

    /// <summary><see cref="MeshArchiveSet.TryExtractFileBounded" />: a bounded read through the conversion resolver.</summary>
    BoundedRead
}
