using BethesdaMultitool.Core.Analysis;
using BethesdaMultitool.Core.Formats.Esm.Export.Support;
using BethesdaMultitool.Core;
using BethesdaMultitool.Core.Formats.Esm.Export;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Records;
using BethesdaMultitool.Core.Ui;

namespace BethesdaMultitool;

/// <summary>
///     A single entry in the load order. Each represents one ESM, ESP, or DMP file
///     with its parsed records and resolver. Entries later in the list (higher index)
///     override records from earlier entries, matching the game's DLC loading semantics.
/// </summary>
internal sealed class LoadOrderEntry : IDisposable
{
    /// <summary>Full path to the ESM/ESP/DMP file.</summary>
    public required string FilePath { get; init; }

    internal Core.Vfs.InstallerPluginSource? MountedSource { get; init; }
    internal AnalysisResult? MountedAnalysis { get; set; }

    /// <summary>Display name (filename only) for the UI list.</summary>
    public string DisplayName => Path.GetFileName(FilePath);

    /// <summary>The detected file type (EsmFile or Minidump).</summary>
    public AnalysisFileType FileType { get; init; }

    /// <summary>FormID resolver built from this file's records.</summary>
    public FormIdResolver? Resolver { get; set; }

    /// <summary>Full RecordCollection parsed from this file (needed for world map terrain).</summary>
    public RecordCollection? Records { get; set; }
    /// <summary>Lightweight physical headers and LAND components retained with the same parsed snapshot.</summary>
    public EsmRecordScanResult? SelectionEvidence { get; set; }

    /// <summary>True if this entry has been successfully loaded and parsed.</summary>
    public bool IsLoaded => Resolver != null;

    public void Dispose()
    {
        Records = null;
        Resolver = null;
        SelectionEvidence = null;
        MountedAnalysis = null;
    }

    /// <summary>The row's accessible name in the load order dialog: the file name the row shows.</summary>
    public override string ToString() => RowAccessibleName.Columns(DisplayName);
}
