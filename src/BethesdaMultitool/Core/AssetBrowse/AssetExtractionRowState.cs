namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>Where one row of an Assets extraction run stands (<see cref="AssetExtractionRun" />).</summary>
internal enum AssetExtractionRowState
{
    /// <summary>Not started yet.</summary>
    Waiting,

    /// <summary>Being extracted now (a selected archive while its members are).</summary>
    Working,

    /// <summary>Written.</summary>
    Done,

    /// <summary>Not written; the row holds the reason.</summary>
    Failed
}
