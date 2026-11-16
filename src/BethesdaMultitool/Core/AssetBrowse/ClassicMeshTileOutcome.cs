namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>What preparing a classic mesh tile found.</summary>
internal enum ClassicMeshTileOutcome
{
    /// <summary>The scene is ready to capture.</summary>
    Prepared,

    /// <summary>The bytes could not be read (the ordinary "no preview").</summary>
    Unreadable,

    /// <summary>The entry is larger than the preview's read budget.</summary>
    TooLarge,

    /// <summary>A Redguard 3dfx mesh (tag v4.0 or v5.0), which no reader decodes yet.</summary>
    Fxart,

    /// <summary>Not an XnGine v2.5-v2.7 mesh, or a .3DC whose frame stack does not tile.</summary>
    NotAMesh,

    /// <summary>The reader failed, or the scene has no drawable part.</summary>
    Failed
}
