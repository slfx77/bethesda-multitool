namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Thumbnails;

/// <summary>The lookup one actor tile dependency (<see cref="ActorTileDependency" />) records.</summary>
internal enum ActorTileDependencyKind
{
    /// <summary>A read through the mesh source plan, stated by its read receipt.</summary>
    MeshRead,

    /// <summary>A read through the texture source plan, stated by its read receipt.</summary>
    TextureRead,

    /// <summary>A mesh path probe (MeshArchiveSet.TryResolvePath), stated by its answer.</summary>
    MeshPathProbe,

    /// <summary>A bounded mesh read (MeshArchiveSet.TryExtractFileBounded), stated by the SHA-256 of its bytes.</summary>
    MeshBoundedRead
}
