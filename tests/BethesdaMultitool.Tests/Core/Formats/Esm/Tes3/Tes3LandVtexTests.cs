using System.Buffers.Binary;
using System.Text;
using BethesdaMultitool.Core.Formats.Esm.Parsing;
using BethesdaMultitool.Core.Formats.Esm.Runtime;
using BethesdaMultitool.Core.Formats.Tes3;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.Tes3;

/// <summary>
///     Morrowind LAND VTEX is stored as 16 sub-blocks of 4×4 (OpenMW's transposeTextureData), NOT
///     row-major. Reading it row-major scatters each vertex's land texture and the terrain renders as
///     per-cell stippled noise. These cover the de-swizzle in <see cref="Tes3LandParser" />.
/// </summary>
public class Tes3LandVtexTests
{
    [Fact]
    public void Parse_DeswizzlesVtex_From4x4BlockOrderToRowMajor()
    {
        // Storage filled sequentially 0..255; after de-swizzle, storage position p (readPos) lands at
        // grid (x = x1*4 + x2, y = y1*4 + y2) where p = ((y1*4 + x1)*4 + y2)*4 + x2.
        var land = BuildLandWithSequentialVtex();
        var draft = Tes3LandParser.Parse(land, land.Length);

        Assert.NotNull(draft);
        var tex = draft.TextureIndices;
        Assert.NotNull(tex);
        const int size = 16;

        Assert.Equal(0, tex[0 * size + 0]); // readPos 0  → (0,0)
        Assert.Equal(1, tex[0 * size + 1]); // readPos 1  → (1,0)
        Assert.Equal(3, tex[0 * size + 3]); // readPos 3  → (3,0)
        Assert.Equal(4, tex[1 * size + 0]); // readPos 4  → (0,1)  (next inner row of block 0)
        Assert.Equal(16, tex[0 * size + 4]); // readPos 16 → (4,0)  (next outer block, x1=1)
        Assert.Equal(255, tex[15 * size + 15]); // readPos 255 → (15,15)
    }

    [Fact]
    public void Parse_DeswizzledVtex_IsAPermutationOfAllStorageValues()
    {
        var land = BuildLandWithSequentialVtex();
        var tex = Tes3LandParser.Parse(land, land.Length)!.TextureIndices!;

        var seen = new HashSet<int>();
        foreach (var v in tex)
        {
            seen.Add(v);
        }

        Assert.Equal(256, seen.Count); // every storage value 0..255 appears exactly once
    }

    [Theory]
    [InlineData(7u, true)]
    [InlineData(4u, true)]
    [InlineData(5u, true)]
    [InlineData(1u, false)]
    [InlineData(3u, false)]
    public void TheResolvedGridFollowsTheDataTextureFlag(uint dataFlags, bool gridKept)
    {
        // Morrowind.exe reads VTEX only under LAND DATA's 0x04 (0x4cac10, at 0x4cad3b) and runs no texture pass on a
        // land without it. Near miss: the stored VTEX drawn whatever the flag. The stored indices stay either way.
        var land = BuildLandWithSequentialVtex(dataFlags);
        var draft = Tes3LandParser.Parse(land, land.Length)!;
        Assert.Equal(dataFlags, draft.DataFlags);

        var visual = Tes3RecordParser.BuildLandVisualData(draft, new Dictionary<int, uint> { [0] = 0xF0000001u });
        Assert.NotNull(draft.TextureIndices);
        // The record's own visual data stays either way, so a plugin LAND still replaces the master's in a merge.
        Assert.NotNull(visual);
        Assert.NotNull(visual.TextureIndices);
        Assert.Equal(gridKept, visual.VtexTextureFormIds is not null);
        if (gridKept)
        {
            Assert.Equal(0xF0000001u, visual.VtexTextureFormIds![0 * 16 + 1]); // stored 1 at (1, 0) names LTEX index 0
            Assert.Equal(0u, visual.VtexTextureFormIds[0]); // stored 0: the default
        }
    }

    [Fact]
    public void TheTextureFlagWithoutVtexGivesAnAllDefaultGrid()
    {
        // 86 LANDs of the Steam masters set the flag without a VTEX: the engine keeps its -1 (default) grid and still
        // blends those squares toward textured neighbours, so the grid exists, all 0. Near miss: null, which reads as
        // "no texture pass".
        var buf = new List<byte>();
        AppendSub(buf, "INTV", Grid());
        AppendSub(buf, "DATA", BitConverter.GetBytes(4u));
        var land = buf.ToArray();
        var draft = Tes3LandParser.Parse(land, land.Length)!;

        var visual = Tes3RecordParser.BuildLandVisualData(draft, new Dictionary<int, uint>());
        Assert.NotNull(visual);
        Assert.Equal(new uint[256], visual.VtexTextureFormIds);
        Assert.Null(draft.TextureIndices);
    }

    [Theory]
    [InlineData(0x20u, false, 0u)]
    [InlineData(0u, true, 0u)]
    [InlineData(0x40u, false, 0x00F00000u)]
    public void DeletedLandscapeTextureUsesTheDefaultAndRetainsTheAuthoredIndex(
        uint flags, bool hasDele, uint expected)
    {
        var file = new List<byte>();
        AddRecord("TES3", [], 0);
        var ltex = new List<byte>();
        AppendSub(ltex, "NAME", "mud"u8.ToArray());
        AppendSub(ltex, "INTV", new byte[4]);
        AppendSub(ltex, "DATA", "mud.tga"u8.ToArray());
        if (hasDele)
        {
            AppendSub(ltex, "DELE", new byte[4]);
        }

        AddRecord("LTEX", ltex.ToArray(), flags);
        AddRecord("LAND", BuildLandWithSequentialVtex(4), 0);
        var cell = new List<byte>();
        var cellData = new byte[12];
        Grid().CopyTo(cellData, 4);
        AppendSub(cell, "DATA", cellData);
        AddRecord("CELL", cell.ToArray(), 0);

        var bytes = file.ToArray();
        var scan = EsmDescriptorScanner.Scan(bytes).ScanResult;
        var context = new RecordParserContext(scan, null, new ByteArrayMemoryAccessor(bytes), bytes.Length, null);
        var records = new Tes3RecordParser(context).ParseAll();
        var visual = Assert.Single(records.Cells).LandVisualData!;
        Assert.Equal(1u, visual.TextureIndices![1]);
        Assert.Equal(expected, visual.VtexTextureFormIds![1]);
        Assert.Equal("mud.tga", Assert.Single(records.TextureSets).DiffuseTexture);

        void AddRecord(string signature, byte[] payload, uint headerFlags)
        {
            file.AddRange(Encoding.ASCII.GetBytes(signature));
            file.AddRange(BitConverter.GetBytes(payload.Length));
            file.AddRange(new byte[4]);
            file.AddRange(BitConverter.GetBytes(headerFlags));
            file.AddRange(payload);
        }
    }

    private static byte[] Grid()
    {
        var grid = new byte[8];
        BinaryPrimitives.WriteInt32LittleEndian(grid, 7);
        BinaryPrimitives.WriteInt32LittleEndian(grid.AsSpan(4), -3);
        return grid;
    }

    private static byte[] BuildLandWithSequentialVtex(uint dataFlags)
    {
        var buf = new List<byte>();
        AppendSub(buf, "INTV", Grid());
        AppendSub(buf, "DATA", BitConverter.GetBytes(dataFlags));
        var vtex = new byte[256 * 2];
        for (var i = 0; i < 256; i++)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(vtex.AsSpan(i * 2), (ushort)i);
        }

        AppendSub(buf, "VTEX", vtex);
        return [.. buf];
    }

    private static byte[] BuildLandWithSequentialVtex()
    {
        var buf = new List<byte>();
        var grid = new byte[8];
        BinaryPrimitives.WriteInt32LittleEndian(grid, 7);
        BinaryPrimitives.WriteInt32LittleEndian(grid.AsSpan(4), -3);
        AppendSub(buf, "INTV", grid);

        var vtex = new byte[256 * 2];
        for (var i = 0; i < 256; i++)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(vtex.AsSpan(i * 2), (ushort)i);
        }

        AppendSub(buf, "VTEX", vtex);
        return [.. buf];
    }

    private static void AppendSub(List<byte> buf, string signature, byte[] data)
    {
        buf.AddRange(Encoding.ASCII.GetBytes(signature)); // 4-char signature
        var size = new byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(size, (uint)data.Length); // TES3: 4-byte subrecord size
        buf.AddRange(size);
        buf.AddRange(data);
    }
}