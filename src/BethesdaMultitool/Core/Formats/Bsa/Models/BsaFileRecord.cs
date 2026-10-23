namespace BethesdaMultitool.Core.Formats.Bsa.Models;

/// <summary>
///     BSA file record structure.
/// </summary>
public record BsaFileRecord
{
    /// <summary>64-bit hash of file name.</summary>
    public required ulong NameHash { get; init; }

    /// <summary>File size (bit 30 toggles compression from default).</summary>
    public required uint RawSize { get; init; }

    /// <summary>Offset to file data from start of archive.</summary>
    public required uint Offset { get; init; }

    /// <summary>File name (populated during parsing).</summary>
    public string? Name { get; set; }

    /// <summary>Parent folder (populated during parsing).</summary>
    public BsaFolderRecord? Folder { get; set; }

    /// <summary>Actual file size (without compression toggle bit).</summary>
    public uint Size => RawSize & 0x3FFFFFFF;

    /// <summary>Whether compression is toggled from archive default.</summary>
    public bool CompressionToggle => (RawSize & 0x40000000) != 0;

    /// <summary>
    ///     For an entry the archive stores without a name (the nameless Morrowind Xbox archive), the extension its
    ///     payload's magic implies, which its listing name carries after the hash: <c>.nif</c>, <c>.kf</c>,
    ///     <c>.dds</c>, or empty when the magic names none (<see cref="Parsing.MorrowindBsaParser" />). Derived from
    ///     the payload, never stored; null for every entry of any other archive, and for a nameless entry parsed for
    ///     its header only (<c>typePayloads: false</c>).
    /// </summary>
    public string? PayloadExtension { get; init; }

    /// <summary>
    ///     Full path (folder + filename), or for an entry stored without a name <c>unknown_</c>, its hash and
    ///     <see cref="PayloadExtension" />.
    /// </summary>
    public string FullPath => !string.IsNullOrEmpty(Folder?.Name) && Name is not null
        ? $"{Folder.Name}\\{Name}"
        : Name ?? $"unknown_{NameHash:X16}{PayloadExtension}";
}
