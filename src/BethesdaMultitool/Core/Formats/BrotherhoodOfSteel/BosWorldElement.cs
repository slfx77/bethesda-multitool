using System.Buffers.Binary;
using System.Numerics;

namespace BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;

/// <summary>
///     One 80-byte world element (docs/formats/bos-level-worlds.md section 4): a piece of level geometry with its own
///     bounds, texture descriptor, position and rotation, sharing its geometry payload with other elements.
///     <para>
///         Everything is kept as stored. Positions are quarter world units and bounds world units (spec 4, 5.1);
///         <see cref="Word3E" /> and <see cref="Word40" /> are the cosine and sine x 32767 when flag <c>0x0001</c> is
///         clear, and the rotation code plus leftover data (bits 3..15 of <c>+0x3E</c> and all of <c>+0x40</c>, not
///         read by the draw) when it is set (spec 4, 5.2, 5.3). No rotation is applied here.
///     </para>
/// </summary>
internal sealed class BosWorldElement
{
    /// <summary>Bytes per element.</summary>
    public const int Length = 80;

    /// <summary>Flag 0x0001: the axis-aligned rotation code form.</summary>
    public const ushort AxisAlignedFlag = 0x0001;

    /// <summary>Flag 0x0002: the cosine/sine form (not tested by the draw).</summary>
    public const ushort CosineSineFlag = 0x0002;

    /// <summary>Flag 0x0010: a second, environment-mapped pass.</summary>
    public const ushort EnvironmentPassFlag = 0x0010;

    /// <summary>Flag 0x0080: a water element, whose payload is a 144-byte water record and which has no geometry.</summary>
    public const ushort WaterFlag = 0x0080;

    /// <summary>Flag 0x0400: an alpha-tested cutout (meaning of alpha not established, spec 17).</summary>
    public const ushort CutoutFlag = 0x0400;

    /// <summary>Position in the element array.</summary>
    public required int Index { get; init; }

    /// <summary>
    ///     <c>+0x00</c>: offset of the payload. PS2: the element's VIF packet. Xbox: a 16-byte mesh record. Water (either
    ///     console): a 144-byte water record.
    /// </summary>
    public required uint PayloadOffset { get; init; }

    /// <summary><c>+0x04</c>: offset of an embedded texture, 0 = none; zero on every element of both discs.</summary>
    public required uint EmbeddedTextureOffset { get; init; }

    /// <summary>
    ///     <c>+0x08</c>: on the PS2 the packet length in 16-byte qwords (14 or more on every drawable retail element),
    ///     on the Xbox 1, and 0 on water on both. This is the word <see cref="BosWorldFile.TryDetectPlatform" /> reads.
    /// </summary>
    public required uint Word08 { get; init; }

    /// <summary><c>+0x10</c>: bounding-box minimum, world units.</summary>
    public required Vector3 BoundsMin { get; init; }

    /// <summary><c>+0x20</c>: bounding-box maximum, world units.</summary>
    public required Vector3 BoundsMax { get; init; }

    /// <summary><c>+0x30</c>: byte offset of the element's texture descriptor in its texture cell's chunk (spec 9.3).</summary>
    public required uint DescriptorOffset { get; init; }

    /// <summary><c>+0x34</c>: texture cell number, 0 = none.</summary>
    public required short TextureCell { get; init; }

    /// <summary><c>+0x36</c>: position x, quarter world units.</summary>
    public required short PositionX { get; init; }

    /// <summary><c>+0x38</c>: position y, quarter world units.</summary>
    public required short PositionY { get; init; }

    /// <summary><c>+0x3A</c>: position z, quarter world units.</summary>
    public required short PositionZ { get; init; }

    /// <summary><c>+0x3C</c>: flags (spec 4.1).</summary>
    public required ushort Flags { get; init; }

    /// <summary><c>+0x3E</c>, raw: the cosine x 32767, or the rotation code in bits 0..2 plus leftover data.</summary>
    public required ushort Word3E { get; init; }

    /// <summary><c>+0x40</c>, raw: the sine x 32767, or leftover data on axis-aligned elements.</summary>
    public required ushort Word40 { get; init; }

    /// <summary>
    ///     True when <c>+0x0C</c>, <c>+0x1C</c>, <c>+0x2C</c> and <c>+0x42..+0x4F</c> are zero, as they are on every
    ///     element of both discs. Reported, not refused.
    /// </summary>
    public required bool ReservedBytesZero { get; init; }

    /// <summary>True for a water element (flag 0x0080).</summary>
    public bool IsWater => (Flags & WaterFlag) != 0;

    /// <summary>True when flag 0x0001 selects the axis-aligned rotation code.</summary>
    public bool IsAxisAligned => (Flags & AxisAlignedFlag) != 0;

    /// <summary>Bits 0..2 of <c>+0x3E</c>: the rotation code, meaningful only when <see cref="IsAxisAligned" />.</summary>
    public int RotationCode => Word3E & 7;

    /// <summary><c>+0x3E</c> as a signed cosine x 32767, meaningful only when <see cref="IsAxisAligned" /> is false.</summary>
    public short Cosine => unchecked((short)Word3E);

    /// <summary><c>+0x40</c> as a signed sine x 32767, meaningful only when <see cref="IsAxisAligned" /> is false.</summary>
    public short Sine => unchecked((short)Word40);

    /// <summary>Reads element <paramref name="index" /> from its 80 bytes.</summary>
    public static BosWorldElement Read(ReadOnlySpan<byte> bytes, int index)
    {
        if (bytes.Length < Length)
        {
            throw new ArgumentException("An element needs 80 bytes.", nameof(bytes));
        }

        return new BosWorldElement
        {
            Index = index,
            PayloadOffset = BinaryPrimitives.ReadUInt32LittleEndian(bytes),
            EmbeddedTextureOffset = BinaryPrimitives.ReadUInt32LittleEndian(bytes[0x04..]),
            Word08 = BinaryPrimitives.ReadUInt32LittleEndian(bytes[0x08..]),
            BoundsMin = ReadVector(bytes, 0x10),
            BoundsMax = ReadVector(bytes, 0x20),
            DescriptorOffset = BinaryPrimitives.ReadUInt32LittleEndian(bytes[0x30..]),
            TextureCell = BinaryPrimitives.ReadInt16LittleEndian(bytes[0x34..]),
            PositionX = BinaryPrimitives.ReadInt16LittleEndian(bytes[0x36..]),
            PositionY = BinaryPrimitives.ReadInt16LittleEndian(bytes[0x38..]),
            PositionZ = BinaryPrimitives.ReadInt16LittleEndian(bytes[0x3A..]),
            Flags = BinaryPrimitives.ReadUInt16LittleEndian(bytes[0x3C..]),
            Word3E = BinaryPrimitives.ReadUInt16LittleEndian(bytes[0x3E..]),
            Word40 = BinaryPrimitives.ReadUInt16LittleEndian(bytes[0x40..]),
            ReservedBytesZero = BinaryPrimitives.ReadUInt32LittleEndian(bytes[0x0C..]) == 0 &&
                                BinaryPrimitives.ReadUInt32LittleEndian(bytes[0x1C..]) == 0 &&
                                BinaryPrimitives.ReadUInt32LittleEndian(bytes[0x2C..]) == 0 &&
                                !bytes[0x42..Length].ContainsAnyExcept((byte)0)
        };
    }

    private static Vector3 ReadVector(ReadOnlySpan<byte> bytes, int at)
    {
        return new Vector3(
            BinaryPrimitives.ReadSingleLittleEndian(bytes[at..]),
            BinaryPrimitives.ReadSingleLittleEndian(bytes[(at + 4)..]),
            BinaryPrimitives.ReadSingleLittleEndian(bytes[(at + 8)..]));
    }
}
