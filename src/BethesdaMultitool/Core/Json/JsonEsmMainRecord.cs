namespace BethesdaMultitool.Core.Json;

/// <summary>
///     One main record found in a scanned file, as the recovery tab lists it.
/// </summary>
public sealed class JsonEsmMainRecord
{
    /// <summary>File offset of the record header.</summary>
    public long Offset { get; set; }

    /// <summary>The whole record: its header (24 bytes; 20 in Oblivion) plus its data size.</summary>
    public long Length { get; set; }

    /// <summary>The four-character record signature, as stored (NPC_, CELL, ...).</summary>
    public string? RecordType { get; set; }

    public uint FormId { get; set; }

    /// <summary>
    ///     This FormID's name in the analysis's FormID map (the recovery tab's name column), when it has one.
    /// </summary>
    public string? Name { get; set; }

    public bool IsBigEndian { get; set; }
}
