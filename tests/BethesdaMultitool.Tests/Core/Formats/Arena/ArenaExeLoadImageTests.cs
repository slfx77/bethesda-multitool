using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.Arena;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Arena;

/// <summary>
///     Synthetic vectors for <see cref="ArenaExeUnpacker.UnpackExecutable" />,
///     <see cref="ArenaExeUnpacker.ParseRelocationTrailer" /> and <see cref="ArenaExeLoadImage" />.
///     <para>
///         The relocation-table rules are the PKLITE stub's own (stub 0x020F..0x0251 in every retail
///         Arena executable): a u16 count per group, 0xFFFF ends the table, the k-th NON-EMPTY group
///         addresses segment k x 0x0FFF, and a count of 0 re-reads without advancing. Every expected
///         byte below was worked out by hand and cross-checked against the Python reference
///         (TestOutput/arena-exe-re-20261007/scripts/pklite_mz.py), so these pin the format, not
///         the implementation.
///     </para>
/// </summary>
public class ArenaExeLoadImageTests
{
    /// <summary>
    ///     A 772-byte packed executable: a 96-byte MZ stub header (e_minalloc 0x0010), zeros to the
    ///     payload at 752, the "ABAB" stream (two literals, a length-2 copy at distance 2, the end
    ///     code), a one-entry relocation table relocating the word at offset 2, and SS:SP:CS:IP =
    ///     0000:0004:0000:0000.
    /// </summary>
    private static byte[] BuildPackedExe()
    {
        var file = new byte[772];
        file[0] = (byte)'M';
        file[1] = (byte)'Z';
        BinaryPrimitives.WriteUInt16LittleEndian(file.AsSpan(2), 772 % 512); // e_cblp = 260
        BinaryPrimitives.WriteUInt16LittleEndian(file.AsSpan(4), 2); // e_cp
        BinaryPrimitives.WriteUInt16LittleEndian(file.AsSpan(8), 6); // e_cparhdr: 96-byte header
        BinaryPrimitives.WriteUInt16LittleEndian(file.AsSpan(10), 0x0010); // e_minalloc
        BinaryPrimitives.WriteUInt16LittleEndian(file.AsSpan(12), 0xFFFF); // e_maxalloc
        BinaryPrimitives.WriteUInt16LittleEndian(file.AsSpan(24), 0x1C); // e_lfarlc

        byte[] tail =
        [
            0xAC, 0x03, 0x4E, 0x4C, 0x02, 0xFF, // stream: "AB", copy 2 at distance 2, end
            0x01, 0x00, 0x02, 0x00, 0xFF, 0xFF, // relocations: one group of one (offset 2), end
            0x00, 0x00, 0x04, 0x00, 0x00, 0x00, 0x00, 0x00 // SS, SP, CS, IP
        ];
        tail.CopyTo(file.AsSpan(ArenaExeUnpacker.CompressedStart));
        return file;
    }

    [Fact]
    public void UnpackExecutable_RecoversImageRelocationsAndRegisters()
    {
        var executable = ArenaExeUnpacker.UnpackExecutable(BuildPackedExe(), "T.EXE");

        Assert.Equal("ABAB"u8.ToArray(), executable.Image);
        ArenaExeRelocation[] expectedRelocations = [new(0, 2)];
        Assert.Equal(expectedRelocations, executable.Relocations);
        Assert.Equal(1, executable.RelocationGroupCount);
        Assert.Equal(0, executable.InitialSs);
        Assert.Equal(4, executable.InitialSp);
        Assert.Equal(0, executable.InitialCs);
        Assert.Equal(0, executable.InitialIp);
        Assert.Equal(0xFFFF, executable.MaxAlloc);

        // Stub image (772 - 96 = 676 bytes) is 43 paragraphs; 43 + 0x10 = 59 requested in total;
        // the 4-byte image is 1 paragraph, so the rebuilt file asks for 58 more.
        Assert.Equal(58, executable.MinAlloc);
    }

    [Fact]
    public void UnpackExecutable_ImageIsByteIdenticalToUnpack()
    {
        var exe = BuildPackedExe();

        Assert.Equal(ArenaExeUnpacker.Unpack(exe, "T.EXE"), ArenaExeUnpacker.UnpackExecutable(exe, "T.EXE").Image);
    }

    [Fact]
    public void ToMzExecutable_WritesTheStandardHeaderTableAndImage()
    {
        var mz = ArenaExeUnpacker.UnpackExecutable(BuildPackedExe(), "T.EXE").ToMzExecutable();

        // 0x40 fixed area + one 4-byte entry = 0x44, padded to 0x50; + 4 image bytes = 84.
        byte[] expected =
        [
            0x4D, 0x5A, 0x54, 0x00, 0x01, 0x00, 0x01, 0x00, // MZ, e_cblp 84, e_cp 1, e_crlc 1
            0x05, 0x00, 0x3A, 0x00, 0xFF, 0xFF, 0x00, 0x00, // e_cparhdr 5, e_minalloc 58, e_maxalloc, e_ss 0
            0x04, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, // e_sp 4, e_csum 0, e_ip 0, e_cs 0
            0x40, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, // e_lfarlc 0x40, e_ovno 0, zeros
            0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00,
            0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00,
            0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00,
            0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, // ..0x3F: e_lfanew reads 0
            0x02, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, // relocation (offset 2, segment 0), pad
            0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00,
            0x41, 0x42, 0x41, 0x42 // "ABAB"
        ];

        Assert.Equal(expected, mz);
    }

    [Fact]
    public void LoadAt_AddsTheLoadSegmentToEveryRelocatedWord()
    {
        var executable = ArenaExeUnpacker.UnpackExecutable(BuildPackedExe(), "T.EXE");

        // The word at offset 2 is "AB" = 0x4241; + 0x1234 = 0x5475. The rest is untouched, and the
        // unrelocated Image is not modified by loading.
        byte[] expected = [0x41, 0x42, 0x75, 0x54];
        Assert.Equal(expected, executable.LoadAt(0x1234));
        Assert.Equal("ABAB"u8.ToArray(), executable.Image);
    }

    [Fact]
    public void LoadAt_WrapsModulo64K()
    {
        var executable = new ArenaExeLoadImage(
            [0xF0, 0xFF], [new ArenaExeRelocation(0, 0)], 1, 0, 0, 0, 0, 0, 0xFFFF);

        byte[] expected = [0x10, 0x00];
        Assert.Equal(expected, executable.LoadAt(0x0020));
    }

    /// <summary>Builds <c>prefix</c> filler bytes followed by the given table and an 8-byte trailer.</summary>
    private static byte[] Trailer(int prefix, byte[] table, ushort ss, ushort sp, ushort cs, ushort ip)
    {
        var file = new byte[prefix + table.Length + ArenaExeUnpacker.TrailerLength];
        table.CopyTo(file.AsSpan(prefix));
        var registers = file.AsSpan(prefix + table.Length);
        BinaryPrimitives.WriteUInt16LittleEndian(registers, ss);
        BinaryPrimitives.WriteUInt16LittleEndian(registers[2..], sp);
        BinaryPrimitives.WriteUInt16LittleEndian(registers[4..], cs);
        BinaryPrimitives.WriteUInt16LittleEndian(registers[6..], ip);
        return file;
    }

    [Fact]
    public void ParseRelocationTrailer_AdvancesTheSegmentPerNonEmptyGroupOnly()
    {
        // Group of two, an EMPTY group, a group of one, end. The stub advances by 0x0FFF after the
        // first group and NOT after the empty one, so the third entry is in segment 0x0FFF. A walker
        // that advanced on every group would put it in 0x1FFE.
        byte[] table =
        [
            0x02, 0x00, 0x10, 0x00, 0x20, 0x00,
            0x00, 0x00,
            0x01, 0x00, 0x30, 0x00,
            0xFF, 0xFF
        ];
        var exe = Trailer(10, table, 0x1234, 0x0080, 0x0001, 0x0002);

        var trailer = ArenaExeUnpacker.ParseRelocationTrailer(exe, 10, -1, "T.EXE");

        ArenaExeRelocation[] expected = [new(0, 0x10), new(0, 0x20), new(0x0FFF, 0x30)];
        Assert.Equal(expected, trailer.Relocations);
        Assert.Equal(3, trailer.GroupCount);
        Assert.Equal(0x1234, trailer.Ss);
        Assert.Equal(0x0080, trailer.Sp);
        Assert.Equal(0x0001, trailer.Cs);
        Assert.Equal(0x0002, trailer.Ip);
        Assert.Equal(0x0FFF * 16 + 0x30, trailer.Relocations[2].ImageOffset);
    }

    [Fact]
    public void ParseRelocationTrailer_EmptyTableIsJustTheTerminator()
    {
        var exe = Trailer(4, [0xFF, 0xFF], 0, 4, 0, 0);

        var trailer = ArenaExeUnpacker.ParseRelocationTrailer(exe, 4, 4, "T.EXE");

        Assert.Empty(trailer.Relocations);
        Assert.Equal(0, trailer.GroupCount);
    }

    [Fact]
    public void ParseRelocationTrailer_TableMustEndWhereTheTrailerBegins()
    {
        // Two stray bytes between the terminator and the registers.
        var exe = Trailer(4, [0xFF, 0xFF, 0x00, 0x00], 0, 4, 0, 0);

        var ex = Assert.Throws<InvalidDataException>(() => ArenaExeUnpacker.ParseRelocationTrailer(exe, 4, -1, "T.EXE"));
        Assert.Contains("register trailer", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ParseRelocationTrailer_MissingTerminatorThrows()
    {
        // A group of one and no 0xFFFF before the registers.
        var exe = Trailer(4, [0x01, 0x00, 0x00, 0x00], 0, 4, 0, 0);

        var ex = Assert.Throws<InvalidDataException>(() => ArenaExeUnpacker.ParseRelocationTrailer(exe, 4, -1, "T.EXE"));
        Assert.Contains("0xFFFF terminator", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ParseRelocationTrailer_RelocationOutsideTheImageThrows()
    {
        // Offset 3 needs bytes 3 and 4 of a 4-byte image.
        var exe = Trailer(4, [0x01, 0x00, 0x03, 0x00, 0xFF, 0xFF], 0, 4, 0, 0);

        var ex = Assert.Throws<InvalidDataException>(() => ArenaExeUnpacker.ParseRelocationTrailer(exe, 4, 4, "T.EXE"));
        Assert.Contains("outside its", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void UnpackExecutable_RequiresAnMzHeaderThatDeclaresTheFileLength()
    {
        var noSignature = BuildPackedExe();
        noSignature[0] = 0;
        Assert.Throws<InvalidDataException>(() => ArenaExeUnpacker.UnpackExecutable(noSignature, "T.EXE"));

        var wrongLength = BuildPackedExe();
        BinaryPrimitives.WriteUInt16LittleEndian(wrongLength.AsSpan(2), 100);
        var ex = Assert.Throws<InvalidDataException>(() => ArenaExeUnpacker.UnpackExecutable(wrongLength, "T.EXE"));
        Assert.Contains("declaring", ex.Message, StringComparison.Ordinal);
    }
}
