namespace BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;

/// <summary>
///     An UNPACK data format: components times bits per component, from the VIF1 CMD's vn (bits 2..3) and vl (bits
///     0..1). Only the six formats Fallout: Brotherhood of Steel's world and object packets use are read
///     (docs/formats/bos-level-worlds.md sections 6.3 and 15.2).
/// </summary>
internal enum BosVifFormat
{
    /// <summary>V2-16 (vn 1, vl 1): the UVs of a batch's output slots.</summary>
    V2By16,

    /// <summary>V3-8 (vn 2, vl 2): normals, and an object mesh's shell normals.</summary>
    V3By8,

    /// <summary>V3-16 (vn 2, vl 1): positions and strip triples.</summary>
    V3By16,

    /// <summary>V4-8 (vn 3, vl 2): an object mesh's skin weights.</summary>
    V4By8,

    /// <summary>V4-16 (vn 3, vl 1): the extra-copy head and the extra-copy qwords.</summary>
    V4By16,

    /// <summary>V4-32 (vn 3, vl 0): GIF tags.</summary>
    V4By32
}

/// <summary>The shape of each <see cref="BosVifFormat" />: components, bits per component, and its name.</summary>
internal static class BosVifFormats
{
    /// <summary>Components per vector.</summary>
    public static int Components(BosVifFormat format)
    {
        return format switch
        {
            BosVifFormat.V2By16 => 2,
            BosVifFormat.V3By8 or BosVifFormat.V3By16 => 3,
            _ => 4
        };
    }

    /// <summary>Bits per component.</summary>
    public static int Bits(BosVifFormat format)
    {
        return format switch
        {
            BosVifFormat.V3By8 or BosVifFormat.V4By8 => 8,
            BosVifFormat.V4By32 => 32,
            _ => 16
        };
    }

    /// <summary>The format's conventional name, such as <c>V3-16</c>.</summary>
    public static string Name(BosVifFormat format)
    {
        return format switch
        {
            BosVifFormat.V2By16 => "V2-16",
            BosVifFormat.V3By8 => "V3-8",
            BosVifFormat.V3By16 => "V3-16",
            BosVifFormat.V4By8 => "V4-8",
            BosVifFormat.V4By16 => "V4-16",
            _ => "V4-32"
        };
    }

    /// <summary>The format an UNPACK CMD byte names, or false for one no packet uses (S-32, V2-8, V4-5 and the rest).</summary>
    public static bool TryFromCommand(int command, out BosVifFormat format)
    {
        var shape = command & 0x0F;
        BosVifFormat? found = shape switch
        {
            0x5 => BosVifFormat.V2By16,
            0x9 => BosVifFormat.V3By16,
            0xA => BosVifFormat.V3By8,
            0xC => BosVifFormat.V4By32,
            0xD => BosVifFormat.V4By16,
            0xE => BosVifFormat.V4By8,
            _ => null
        };
        format = found.GetValueOrDefault();
        return found.HasValue;
    }
}

/// <summary>One VU qword as an UNPACK wrote it; components the format does not write are 0.</summary>
/// <param name="X">Component 0.</param>
/// <param name="Y">Component 1.</param>
/// <param name="Z">Component 2.</param>
/// <param name="W">Component 3.</param>
internal readonly record struct BosVifVector(int X, int Y, int Z, int W);

/// <summary>
///     One UNPACK of a VIF1 packet, decoded: the vectors it writes and the VU addresses they land on.
///     <para>
///         Values are sign- or zero-extended by USN (clear = signed) and, when the UNPACK ran in offset mode (STMOD 1),
///         have the row registers added in 32-bit wrapping arithmetic, which is what the VIF writes. The address is
///         relative to TOPS (every accepted UNPACK sets FLG); write <c>k</c> lands at
///         <c>Address + (k / WL) x CL + k mod WL</c>, the VIF's skipping write (spec 6.3 step h: STCYCL NREG, 1 puts UV
///         <c>j</c> at <c>129 + NREG x j</c>).
///     </para>
/// </summary>
internal sealed class BosVifUnpack
{
    /// <summary>Byte offset of the UNPACK's VIFcode in the packet.</summary>
    public required int Offset { get; init; }

    /// <summary>The data format.</summary>
    public required BosVifFormat Format { get; init; }

    /// <summary>True when USN is clear, so components are sign-extended.</summary>
    public required bool IsSigned { get; init; }

    /// <summary>ADDR (IMMEDIATE bits 0..9): the first write's VU address, relative to TOPS.</summary>
    public required int Address { get; init; }

    /// <summary>NUM, with 0 read as 256: the vectors written.</summary>
    public required int Count { get; init; }

    /// <summary>CL of the STCYCL in force.</summary>
    public required int CycleLength { get; init; }

    /// <summary>WL of the STCYCL in force.</summary>
    public required int WriteLength { get; init; }

    /// <summary>True when STMOD 1 (offset mode) was in force, so the row registers were added.</summary>
    public required bool OffsetMode { get; init; }

    /// <summary>
    ///     How many MSCALs came before this UNPACK. Each MSCAL flips the VU1 double buffer, so the UNPACKs of one
    ///     generation all write the same half (spec 6.3).
    /// </summary>
    public required int Generation { get; init; }

    /// <summary>Byte offset of the UNPACK's data (the word after its VIFcode).</summary>
    public required int DataOffset { get; init; }

    /// <summary>Bytes of data, padded to a whole word.</summary>
    public required int DataLength { get; init; }

    /// <summary>The written vectors, in write order.</summary>
    public required IReadOnlyList<BosVifVector> Vectors { get; init; }

    /// <summary>The VU address (relative to TOPS) write <paramref name="write" /> lands on.</summary>
    public int WriteAddress(int write)
    {
        return Address + write / WriteLength * CycleLength + write % WriteLength;
    }

    /// <summary>The address one past the last write.</summary>
    public int EndAddress => Count == 0 ? Address : WriteAddress(Count - 1) + 1;
}
