using System.Buffers.Binary;

namespace BethesdaMultitool.Core.Formats.Arena;

/// <summary>
///     One word of the load image that a DOS loader adds the load segment to, addressed the way an
///     MZ relocation table stores it: a segment relative to the image start, and an offset.
/// </summary>
internal readonly record struct ArenaExeRelocation(ushort Segment, ushort Offset)
{
    /// <summary>Byte offset of the relocated word inside the load image (<c>Segment x 16 + Offset</c>).</summary>
    public int ImageOffset => Segment * 16 + Offset;
}

/// <summary>
///     What follows the compressed stream in a PKLITE executable: the relocation table, walked the
///     way the stub walks it, and the original program's initial registers (SS and CS relative to
///     the load segment).
/// </summary>
internal sealed record ArenaExeRelocationTrailer(
    IReadOnlyList<ArenaExeRelocation> Relocations,
    int GroupCount,
    ushort Ss,
    ushort Sp,
    ushort Cs,
    ushort Ip);

/// <summary>
///     An unpacked Arena executable with everything a DOS loader needs: the load image, the
///     relocation table, the initial registers and the memory-allocation fields. Produced by
///     <see cref="ArenaExeUnpacker.UnpackExecutable" />; <see cref="ToMzExecutable" /> writes it back
///     out as a standard, unpacked MZ file (what a disassembler such as Ghidra's MZ loader expects).
///     <para>
///         Measured on the retail executables 2026-10-07 (TestOutput/arena-exe-re-20261007):
///         ACD.EXE v1.07 4,044 relocations in 5 groups, SS:SP 4A8F:0080, CS:IP 0000:0000, image
///         305,520 bytes; A.EXE v1.06 3,908 relocations, 4A57:0080, 304,624 bytes; the v1.04 floppy
///         A.EXE 3,799 relocations, 492C:0080, 299,840 bytes. Loaded at segment 0x01A3 (PSP 0x0193),
///         the ACD.EXE image agrees with the live memory window of every retail SAVEGAME on
///         26,044 of 26,064 bytes, including all 325 relocated words in that window; unrelocated,
///         0 of those 325 match.
///     </para>
/// </summary>
internal sealed class ArenaExeLoadImage
{
    /// <summary>File offset of the relocation table in the MZ that <see cref="ToMzExecutable" /> writes.</summary>
    public const int MzRelocationTableOffset = 0x40;

    private const int ParagraphSize = 16;
    private const int PageSize = 512;

    /// <summary>Wraps an unpacked image and its loader data; see <see cref="ArenaExeUnpacker.UnpackExecutable" />.</summary>
    public ArenaExeLoadImage(
        byte[] image,
        IReadOnlyList<ArenaExeRelocation> relocations,
        int relocationGroupCount,
        ushort initialSs,
        ushort initialSp,
        ushort initialCs,
        ushort initialIp,
        ushort minAlloc,
        ushort maxAlloc)
    {
        ArgumentNullException.ThrowIfNull(image);
        ArgumentNullException.ThrowIfNull(relocations);
        Image = image;
        Relocations = relocations;
        RelocationGroupCount = relocationGroupCount;
        InitialSs = initialSs;
        InitialSp = initialSp;
        InitialCs = initialCs;
        InitialIp = initialIp;
        MinAlloc = minAlloc;
        MaxAlloc = maxAlloc;
    }

    /// <summary>The decompressed load image, unrelocated, byte-identical to <see cref="ArenaExeUnpacker.Unpack" />.</summary>
    public byte[] Image { get; }

    /// <summary>The original relocation table, in stored order.</summary>
    public IReadOnlyList<ArenaExeRelocation> Relocations { get; }

    /// <summary>Groups in the packed table, empty ones included (informational).</summary>
    public int RelocationGroupCount { get; }

    /// <summary>Initial SS, relative to the load segment.</summary>
    public ushort InitialSs { get; }

    /// <summary>Initial SP.</summary>
    public ushort InitialSp { get; }

    /// <summary>Initial CS, relative to the load segment.</summary>
    public ushort InitialCs { get; }

    /// <summary>Initial IP.</summary>
    public ushort InitialIp { get; }

    /// <summary>
    ///     Extra paragraphs the program asks DOS for beyond its image. ⚠ DERIVED, not stored: PKLITE
    ///     keeps no copy of the original value, so this is the stub's total request (stub image
    ///     paragraphs + stub e_minalloc) minus the rebuilt image's paragraphs, which makes the
    ///     rebuilt file ask DOS for exactly what the packed one did (ACD.EXE 0x0339, A.EXE v1.06
    ///     0x0327, v1.04 0x0321). The program's own start-up code sizes its stack and heap from the
    ///     memory it finds, so the field only has to be large enough, and this value is.
    /// </summary>
    public ushort MinAlloc { get; }

    /// <summary>The stub's e_maxalloc, carried over unchanged (0xFFFF on every retail executable).</summary>
    public ushort MaxAlloc { get; }

    /// <summary>Byte offset of the entry point inside <see cref="Image" />.</summary>
    public int EntryImageOffset => InitialCs * ParagraphSize + InitialIp;

    /// <summary>
    ///     A copy of the image as DOS leaves it after loading at <paramref name="loadSegment" />
    ///     (the PSP segment + 0x10): every relocated word incremented by the load segment, modulo
    ///     0x10000.
    /// </summary>
    public byte[] LoadAt(ushort loadSegment)
    {
        var loaded = Image.AsSpan().ToArray();
        foreach (var relocation in Relocations)
        {
            var at = loaded.AsSpan(relocation.ImageOffset, 2);
            BinaryPrimitives.WriteUInt16LittleEndian(at, (ushort)(BinaryPrimitives.ReadUInt16LittleEndian(at) + loadSegment));
        }

        return loaded;
    }

    /// <summary>
    ///     Writes a standard MZ executable: the 28-byte header, zeros to <see cref="MzRelocationTableOffset" />
    ///     (so the e_lfanew slot reads 0 and no loader mistakes the file for NE/PE), one 4-byte
    ///     (offset, segment) entry per relocation, zero padding to a paragraph, then the image.
    ///     Checksum and overlay number are 0.
    /// </summary>
    public byte[] ToMzExecutable()
    {
        var headerLength = MzRelocationTableOffset + Relocations.Count * 4;
        headerLength = (headerLength + ParagraphSize - 1) / ParagraphSize * ParagraphSize;
        var total = headerLength + Image.Length;
        if (Relocations.Count > ushort.MaxValue || headerLength / ParagraphSize > ushort.MaxValue
            || (total + PageSize - 1) / PageSize > ushort.MaxValue)
        {
            throw new InvalidOperationException("The image is too large for an MZ header.");
        }

        var file = new byte[total];
        var header = file.AsSpan(0, headerLength);
        header[0] = (byte)'M';
        header[1] = (byte)'Z';
        BinaryPrimitives.WriteUInt16LittleEndian(header[2..], (ushort)(total % PageSize));
        BinaryPrimitives.WriteUInt16LittleEndian(header[4..], (ushort)((total + PageSize - 1) / PageSize));
        BinaryPrimitives.WriteUInt16LittleEndian(header[6..], (ushort)Relocations.Count);
        BinaryPrimitives.WriteUInt16LittleEndian(header[8..], (ushort)(headerLength / ParagraphSize));
        BinaryPrimitives.WriteUInt16LittleEndian(header[10..], MinAlloc);
        BinaryPrimitives.WriteUInt16LittleEndian(header[12..], MaxAlloc);
        BinaryPrimitives.WriteUInt16LittleEndian(header[14..], InitialSs);
        BinaryPrimitives.WriteUInt16LittleEndian(header[16..], InitialSp);
        // 18: checksum, left 0.
        BinaryPrimitives.WriteUInt16LittleEndian(header[20..], InitialIp);
        BinaryPrimitives.WriteUInt16LittleEndian(header[22..], InitialCs);
        BinaryPrimitives.WriteUInt16LittleEndian(header[24..], MzRelocationTableOffset);
        // 26: overlay number, left 0; 0x1C..0x3F stay 0.

        for (var i = 0; i < Relocations.Count; i++)
        {
            var entry = header[(MzRelocationTableOffset + i * 4)..];
            BinaryPrimitives.WriteUInt16LittleEndian(entry, Relocations[i].Offset);
            BinaryPrimitives.WriteUInt16LittleEndian(entry[2..], Relocations[i].Segment);
        }

        Image.CopyTo(file.AsSpan(headerLength));
        return file;
    }
}
