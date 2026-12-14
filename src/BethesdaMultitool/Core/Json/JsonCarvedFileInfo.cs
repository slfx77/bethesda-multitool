namespace BethesdaMultitool.Core.Json;

/// <summary>
///     Information about a carved file.
/// </summary>
public sealed class JsonCarvedFileInfo
{
    public string? FileType { get; set; }
    public long Offset { get; set; }
    public long Length { get; set; }
    public string? FileName { get; set; }

    /// <summary>
    ///     The file's category name (FileCategory), the grouping the recovery tab's File types filter uses.
    /// </summary>
    public string? Category { get; set; }

    /// <summary>
    ///     True when the dump holds only the start of the file (the scanner's contiguous run ends first).
    /// </summary>
    public bool IsTruncated { get; set; }
}
