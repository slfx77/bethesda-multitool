// Ported from NeversoftMultitool, src/NeversoftMultitool/Core/Formats/DiscImage/
// CueTrack.cs, DiscTrackRegion.cs and DiscFileEntry.cs at commit 314bc9e0 (2026-08-14).

namespace BethesdaMultitool.Core.Formats.DiscImage;

/// <summary>One <c>TRACK</c> of a cue sheet, with the length of the file it lives in.</summary>
/// <param name="Number">The track's number.</param>
/// <param name="Type">Its type as the sheet writes it, such as <c>MODE1/2352</c> or <c>AUDIO</c>.</param>
/// <param name="FilePath">The file that holds it.</param>
/// <param name="FileLength">That file's length in bytes, 0 when it does not exist.</param>
/// <param name="SectorSize">The bytes of one of its sectors.</param>
/// <param name="Index01Frames">Where its INDEX 01 is, in sectors from the file's start.</param>
/// <param name="IsSectorData">
///     Whether the file holds sectors (<c>BINARY</c>) and not a sound file of its own, such as Battlespire's
///     <c>Track02.ogg</c>.
/// </param>
internal sealed record CueTrack(
    int Number,
    string Type,
    string FilePath,
    long FileLength,
    int SectorSize,
    long Index01Frames,
    bool IsSectorData = true)
{
    public bool IsAudio => Type.Equals("AUDIO", StringComparison.OrdinalIgnoreCase);
}

/// <summary>
///     One physical track region inside a raw image set: a byte range of a file mapped to an
///     absolute LBA range.
/// </summary>
internal sealed record DiscTrackRegion(
    long StartLba,
    long SectorCountValue,
    string FilePath,
    long FileByteOffset,
    int PhysicalSectorSize,
    bool IsAudio)
{
    public long EndLba => StartLba + SectorCountValue;
}

/// <summary>One file (or directory) of the disc's filesystem.</summary>
internal sealed record DiscFileEntry(
    string Directory,
    string Name,
    long ExtentLba,
    long Size,
    bool IsDirectory)
{
    public string FullPath => Directory.Length == 0 ? Name : $"{Directory}/{Name}";

    /// <summary>
    ///     True when the file's extent, <see cref="ExtentLba" /> plus the sectors <see cref="Size" /> needs, runs past
    ///     the last sector of the image it was listed from; <see cref="Iso9660FileSystem" /> sets it. The file stays
    ///     listed at its declared size, and <see cref="DiscImageBackend" /> refuses to read it, by name, before reading
    ///     or allocating anything: its bytes past the image do not exist, so a read could only fail at the first
    ///     sector that is not there. A size whose extent fits the image cannot be told from a real file of that size,
    ///     so it is read as one: one array of that size, which <c>DiscImageBackend.Extract</c> refuses only above
    ///     <see cref="Array.MaxLength" />. An empty file reads no sector and is never flagged.
    /// </summary>
    public bool ExtentPastImage { get; init; }
}
