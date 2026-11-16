namespace BethesdaMultitool;

/// <summary>
///     One row in the DMP→ESM converter's dialogue-audio CSV list. Mirrors the CLI's
///     repeatable <c>--dialogue-audio-csv</c> option: each path points at a Fallout
///     Audio Transcriber CSV export that supplies voice audio/lip requests for INFO
///     records present in the ESM or DMP. Used in tandem with asset packing and a
///     secondary data folder containing the audio.
/// </summary>
public sealed class DialogueCsvEntry
{
    public required string Path { get; init; }

    /// <summary>The row's accessible name: the CSV path it shows.</summary>
    public override string ToString() => RowAccessibleName.Columns(Path);
}
