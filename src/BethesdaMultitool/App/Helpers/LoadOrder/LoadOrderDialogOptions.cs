namespace BethesdaMultitool;

/// <summary>Configuration for the load-order picker dialog (title, allowed file types, optional subtitle CSV).</summary>
internal sealed record LoadOrderDialogOptions
{
    internal Func<string, Core.Vfs.InstallerPluginSource?>? FindMountedCandidate { get; init; }
    public required string Title { get; init; }
    public required string IntroText { get; init; }
    public string[] AllowedExtensions { get; init; } = [".esm", ".esp", ".dmp"];
    public bool AllowSubtitleCsv { get; init; }
    public string? SubtitleLabel { get; init; }
    public string? SubtitlePlaceholder { get; init; }
    public string? SubtitleCsvPath { get; init; }
    public string? PrimaryFilePath { get; init; }
    /// <summary>Discovered primary or supplementary plugins offered without selecting or merging them automatically.</summary>
    public IReadOnlyList<string> RecordCandidates { get; init; } = [];
}
