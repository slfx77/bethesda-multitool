using System.Buffers.Binary;
using System.Security.Cryptography;

namespace BethesdaMultitool.Core.Media.Music;

/// <summary>
///     fmmidi.com, Daggerfall's FM (OPL2) MIDI driver: the A002 entry of <c>DAGGER\HMIMDRV.386</c>, read from the
///     user's install behind a SHA-256 allowlist and never embedded (DESIGN.md R4, R8: its tables are the driver's
///     data, read at run time). Its tables and its initial state are read straight out of the image, at A002 image
///     offsets (an image offset is the HMIMDRV.386 file offset less 0x5C), as fmmidi.com reads them
///     (TestOutput/re-batch-20261022/fm-driver-rules/REPORT.md, verified; the S3 prototype's D1,
///     TestOutput/music-fm-prototype-20261022/python/hmi_opl2_driver.py).
///     <list type="bullet">
///         <item>
///             <b>Container</b>: a 0x2C-byte header, then entries of a 0x30-byte header (name at +0, image size at
///             +0x24, device id at +0x28) followed by the image, tiling the file exactly. The Steam 1.07 file (equal to
///             the 1.0 CD's) holds 8 entries; fmmidi.com is the first, 0x318C bytes at file offset 0x5C.
///         </item>
///         <item>
///             <b>Tables</b>: the operator slot pairs at 0x2EE5 (modulator, carrier per voice; 18 bytes), the volume
///             table at 0x2F00 (64 bytes), the frequency table at 0x2F4C (103 u32: entry n is key n + 12) and the bend
///             table at 0x30E8 (12 u32). A read past a table reads the image bytes that follow, as the driver's does
///             (<see cref="ReadByte" />, <see cref="ReadUInt32" />); a read past the image is refused.
///         </item>
///         <item>
///             <b>Initial state</b> (the image as FALL.EXE loads it): the bend switch u32 at 0x25E0, then 16 u32 per
///             channel each of program (0x25E4), bend MSB (0x2648), bend flag (0x2688), bend range (0x26C8), channel
///             volume (0x270C) and sustain (0x27B0), and 9 u32 voice velocities (0x274C). In the shipped image: switch
///             1, programs 0, bend 64, flags 0, range 2, volume 127, velocity 127, sustain 0, every shadow 0.
///         </item>
///     </list>
/// </summary>
internal sealed class HmiDriverImage
{
    /// <summary>The driver container's file name in DAGGER.</summary>
    public const string FileName = "HMIMDRV.386";

    /// <summary>The installed HMIMDRV.386 (Steam 1.07, equal to the 1.0 CD's).</summary>
    public const string InstallSha256 = "a64e69c59f761fe3d23994fd07377564cf229a8656294383e874e0b6e53ac2fc";

    /// <summary>The device id of the FM (OPL2) driver, fmmidi.com, as HMISET.CFG names it.</summary>
    public const uint FmDeviceId = 0xA002;

    /// <summary>The operator slot pairs: (modulator, carrier) register offsets per voice.</summary>
    public const uint OperatorSlots = 0x2EE5;

    /// <summary>The volume table (64 bytes).</summary>
    public const uint VolumeTable = 0x2F00;

    /// <summary>The volume table's entries.</summary>
    public const int VolumeEntries = 64;

    /// <summary>The frequency table (u32 per key from key 12).</summary>
    public const uint FrequencyTable = 0x2F4C;

    /// <summary>The frequency table's entries.</summary>
    public const int FrequencyEntries = 103;

    /// <summary>The bend table (u32 per pitch class).</summary>
    public const uint BendTable = 0x30E8;

    /// <summary>The bend table's entries.</summary>
    public const int BendEntries = 12;

    /// <summary>The global bend switch (u32).</summary>
    public const uint BendSwitchOffset = 0x25E0;

    /// <summary>Each channel's program (16 u32).</summary>
    public const uint ProgramArray = 0x25E4;

    /// <summary>Each channel's pitch-bend MSB (16 u32).</summary>
    public const uint BendArray = 0x2648;

    /// <summary>Each channel's bend flag, set by any bend and never cleared (16 u32).</summary>
    public const uint BendFlagArray = 0x2688;

    /// <summary>Each channel's bend range (16 u32).</summary>
    public const uint BendRangeArray = 0x26C8;

    /// <summary>Each channel's volume, the last CC 7 (16 u32).</summary>
    public const uint ChannelVolumeArray = 0x270C;

    /// <summary>Each voice's velocity (9 u32).</summary>
    public const uint VoiceVelocityArray = 0x274C;

    /// <summary>Each channel's sustain (CC 64) value (16 u32).</summary>
    public const uint SustainArray = 0x27B0;

    /// <summary>The shortest image the driver model reads: through the bend table's end.</summary>
    public const int MinimumLength = (int)BendTable + 4 * BendEntries;

    private const int ContainerHeaderLength = 0x2C;
    private const int EntryHeaderLength = 0x30;
    private const int EntryImageSizeOffset = 0x24;
    private const int EntryDeviceOffset = 0x28;

    private readonly byte[] _image;

    private HmiDriverImage(byte[] image)
    {
        _image = image;
        Sha256 = Convert.ToHexStringLower(SHA256.HashData(image));
    }

    /// <summary>The image's length in bytes (0x318C in the shipped file).</summary>
    public int Length => _image.Length;

    /// <summary>The image's SHA-256 (for a receipt; the allowlist is on the container).</summary>
    public string Sha256 { get; }

    /// <summary>
    ///     The A002 image of an installed HMIMDRV.386, refusing a container whose SHA-256 is not
    ///     <see cref="InstallSha256" /> (<see cref="NotSupportedException" />): an unknown driver build is refused, not
    ///     guessed at.
    /// </summary>
    public static HmiDriverImage FromInstallFile(ReadOnlySpan<byte> file)
    {
        var actual = Convert.ToHexStringLower(SHA256.HashData(file));
        if (!string.Equals(actual, InstallSha256, StringComparison.Ordinal))
        {
            throw new NotSupportedException(
                $"{FileName} has SHA-256 {actual}, not the allowlisted {InstallSha256}: an unknown driver build is " +
                "refused.");
        }

        return FromImage(ExtractImage(file, FmDeviceId));
    }

    /// <summary>
    ///     An image a caller supplies (a test's made-up image). It must reach the bend table's end
    ///     (<see cref="MinimumLength" />); nothing else is checked.
    /// </summary>
    public static HmiDriverImage FromImage(ReadOnlySpan<byte> image)
    {
        if (image.Length < MinimumLength)
        {
            throw new InvalidDataException(
                $"A driver image of {image.Length} bytes ends before the bend table's end (0x{MinimumLength:X}).");
        }

        return new HmiDriverImage(image.ToArray());
    }

    /// <summary>
    ///     Walks a driver container and returns the image of the entry for <paramref name="deviceId" />. Refuses a
    ///     container whose entries do not tile it exactly or that has no such entry. With two entries for one device
    ///     the LAST is taken [Assumed: the game's loader rule for that case was not read]; it never arises in the
    ///     allowlisted file, whose 8 entries name 8 different devices (A002, A009, A008, A000, A001, A004, A00A, A006).
    /// </summary>
    public static byte[] ExtractImage(ReadOnlySpan<byte> file, uint deviceId)
    {
        byte[]? image = null;
        long offset = ContainerHeaderLength;
        while (offset + EntryHeaderLength <= file.Length)
        {
            var entry = file[(int)offset..];
            var size = BinaryPrimitives.ReadUInt32LittleEndian(entry[EntryImageSizeOffset..]);
            var device = BinaryPrimitives.ReadUInt32LittleEndian(entry[EntryDeviceOffset..]);
            if (size > file.Length - offset - EntryHeaderLength)
            {
                throw new InvalidDataException(
                    $"{FileName}: the entry at 0x{offset:X} declares a 0x{size:X}-byte image past the file's end.");
            }

            if (device == deviceId)
            {
                image = entry.Slice(EntryHeaderLength, (int)size).ToArray();
            }

            offset += EntryHeaderLength + size;
        }

        if (offset != file.Length)
        {
            throw new InvalidDataException(
                $"{FileName}: the entries end at 0x{offset:X}, not at the file's end (0x{file.Length:X}).");
        }

        return image ?? throw new InvalidDataException($"{FileName}: no entry for device 0x{deviceId:X4}.");
    }

    /// <summary>
    ///     The image byte at <paramref name="offset" /> (a 32-bit offset, wrapped as the driver's address arithmetic
    ///     wraps it). An offset past the image is refused (<see cref="NotSupportedException" />): what the driver would
    ///     read there is not in the image.
    /// </summary>
    public byte ReadByte(uint offset)
    {
        if (offset >= (uint)_image.Length)
        {
            throw new NotSupportedException(
                $"A table read at image offset 0x{offset:X} is outside the driver image (0x{_image.Length:X} bytes).");
        }

        return _image[offset];
    }

    /// <summary>
    ///     The little-endian u32 at <paramref name="offset" />. A read reaching past the image is refused
    ///     (<see cref="NotSupportedException" />).
    /// </summary>
    public uint ReadUInt32(uint offset)
    {
        if ((ulong)offset + 4 > (ulong)_image.Length)
        {
            throw new NotSupportedException(
                $"A table read at image offset 0x{offset:X} is outside the driver image (0x{_image.Length:X} bytes).");
        }

        return BinaryPrimitives.ReadUInt32LittleEndian(_image.AsSpan((int)offset, 4));
    }

    /// <summary>The <paramref name="count" /> bytes at <paramref name="offset" /> (for a receipt or a test).</summary>
    public ReadOnlySpan<byte> Slice(int offset, int count)
    {
        return _image.AsSpan(offset, count);
    }
}
