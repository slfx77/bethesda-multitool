namespace BethesdaMultitool.Core.Modeling.Census;

/// <summary>How one command-line input of <c>mesh census</c> was expanded (plan section 1).</summary>
internal enum MeshCensusInputKind
{
    /// <summary>A loose file, read in its own folder.</summary>
    File,

    /// <summary>A directory, every file beneath it a candidate regardless of its extension.</summary>
    Directory,

    /// <summary>A <c>.bsa</c> or <c>.ba2</c> archive, opened by content, its entries named by <c>--entry</c> or <c>--all</c>.</summary>
    Archive
}
