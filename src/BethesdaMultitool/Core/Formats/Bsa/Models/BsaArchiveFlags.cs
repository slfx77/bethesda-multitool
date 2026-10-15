namespace BethesdaMultitool.Core.Formats.Bsa.Models;

/// <summary>
///     BSA archive flags.
/// </summary>
[Flags]
public enum BsaArchiveFlags : uint
{
    None = 0,

    /// <summary>Include directory names in archive.</summary>
    IncludeDirectoryNames = 0x0001,

    /// <summary>Include file names in archive.</summary>
    IncludeFileNames = 0x0002,

    /// <summary>Files are compressed by default.</summary>
    CompressedArchive = 0x0004,

    /// <summary>Retain directory names (?).</summary>
    RetainDirectoryNames = 0x0008,

    /// <summary>Retain file names (?).</summary>
    RetainFileNames = 0x0010,

    /// <summary>Retain file name offsets (?).</summary>
    RetainFileNameOffsets = 0x0020,

    /// <summary>
    ///     Xbox 360 archive. Every count, size and offset is still little-endian; only the 64-bit name hashes
    ///     change, keeping their low dword little-endian and storing their high dword big-endian. Measured
    ///     2026-10-14 by recomputing each file name's hash: the Xbox form matches 446 of 446 (Skyrim X360
    ///     Interface), 23 of 23 (Fallout 3 X360 Misc) and 115 of 115 (Oblivion X360 Misc) and the both-little-endian
    ///     form none, while the Fallout 3 PC Misc archive (flags 0x7) matches the little-endian form 127 of 127 and
    ///     the Xbox form none. The G7 survey of the same day found the Xbox form on every file of all 22 Xbox 360
    ///     archives of those three games.
    /// </summary>
    Xbox360Archive = 0x0040,

    /// <summary>Retain strings during startup (?).</summary>
    RetainStringsDuringStartup = 0x0080,

    /// <summary>Embed file names in file data blocks.</summary>
    EmbedFileNames = 0x0100,

    /// <summary>XMem codec compression (Xbox 360).</summary>
    XMemCodec = 0x0200
}
