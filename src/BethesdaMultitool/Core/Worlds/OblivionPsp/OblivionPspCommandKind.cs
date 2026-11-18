namespace BethesdaMultitool.Core.Worlds.OblivionPsp;

/// <summary>How BMT reads the bytes of one Oblivion PSP entity command (<see cref="OblivionPspCommandValue" />).</summary>
/// <remarks>
///     The commands are stored little-endian. The kind is BMT's reading of the stored bytes, not a type the data
///     declares: a command carries no type tag, and four bytes such as <c>41 00 00 00</c> are both a padded string
///     ("A") and the word 65.
/// </remarks>
internal enum OblivionPspCommandKind
{
    /// <summary>A padded string (<c>OblivionPspPaddedText</c>): Latin-1 text, a NUL, then pad bytes.</summary>
    Text,

    /// <summary>Four bytes read as a little-endian u32.</summary>
    Word,

    /// <summary>
    ///     Four bytes that are a padded string whose bytes after the NUL are all 0x00 (or that has none) and also a
    ///     little-endian u32: both forms are kept and shown.
    /// </summary>
    Ambiguous,

    /// <summary>Bytes that are neither a padded string nor four bytes.</summary>
    Bytes
}
