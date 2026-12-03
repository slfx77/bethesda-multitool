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

    /// <summary>The entry does not have a recognized classic mesh format.</summary>
    NotAMesh,

    /// <summary>The reader failed, or the scene has no drawable part.</summary>
    Failed
}
