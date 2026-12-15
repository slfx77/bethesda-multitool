namespace BethesdaMultitool.Core.Repack;

/// <summary>
///     Result of the repacking process.
/// </summary>
public sealed record RepackResult
{
    public bool Success { get; set; }

    /// <summary>
    ///     True when the run stopped at its cancellation token. <see cref="Success" /> is then false and
    ///     <see cref="Error" /> reads "Operation canceled"; a caller shows a cancel, not a failure.
    /// </summary>
    public bool Canceled { get; set; }

    public string? Error { get; set; }

    /// <summary>
    ///     Files whose conversion failed, as archive name and path. They are in the output in their Xbox 360 format, which
    ///     the PC game cannot use; <see cref="Success" /> stays true.
    /// </summary>
    public IReadOnlyList<string> UnconvertedFiles { get; set; } = [];

    public int VideoFilesProcessed { get; set; }
    public int MusicFilesProcessed { get; set; }
    public int BsaFilesProcessed { get; set; }
    public int MenuFilesProcessed { get; set; }
    public int EsmFilesProcessed { get; set; }
    public int EspFilesProcessed { get; set; }
    public int IniFilesProcessed { get; set; }

    public int TotalFilesProcessed =>
        VideoFilesProcessed + MusicFilesProcessed + BsaFilesProcessed + MenuFilesProcessed + EsmFilesProcessed +
        EspFilesProcessed + IniFilesProcessed;
}
