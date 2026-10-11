using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;

namespace BethesdaMultitool.Tests.Core.Formats.BrotherhoodOfSteel;

/// <summary>
///     Builds a hand-made world section in the region order docs/formats/bos-level-worlds.md section 3.2 gives for each
///     console: the header, the region at <c>0xB8</c>, the shadow mask, (PS2) the automap, one ground patch, one ground
///     record, one cell list, a 1 x 1 cell table, a kd-tree of one split and two leaves, three elements (0 and 1 share one
///     payload, 2 is water), the payloads, the texture cell table, and (Xbox) the automap, index buffer and vertex block.
///     Every offset is computed here from the lengths the spec states, never read back from the code under test.
/// </summary>
internal static class BosWorldFixture
{
    /// <summary>Bytes of the region at <c>0xB8</c> the fixture writes (raw, an arbitrary pattern).</summary>
    public const int RegionB8Length = 16;

    /// <summary>The shadow mask is 16 x 16 cells: 32 bytes.</summary>
    public const int ShadowMaskLength = 32;

    /// <summary>Texture cells 5050 and 5051: a 4,096-byte chunk at 2,048, then none.</summary>
    public const int LowestCell = 5050;

    /// <summary>The pack length the cell table implies: the chunk at 2,048 plus its 4,096 bytes.</summary>
    public const int PackLength = 2048 + 4096;

    /// <summary>A PS2 automap: a <c>.tex</c> header with its GIF offset at 0x40 and one qword after it.</summary>
    private const int Ps2AutomapLength = 0x40 + 16;

    /// <summary>An Xbox automap: a 2 x 2 P8 texture, data at 0x38, then a 1,024-byte palette and 4 indices.</summary>
    private const int XboxAutomapLength = 0x38 + 1024 + 4;

    /// <summary>The PS2 packet's qwords: a three-NOP-and-DIRECT prologue qword and one more.</summary>
    private const int PacketQwords = 2;

    /// <summary>The Xbox mesh's vertices (and strip indices).</summary>
    private const int XboxVertices = 3;

    /// <summary>A split (12) plus a two-element leaf (6) plus a one-element leaf (4).</summary>
    private const int KdLength = 12 + 6 + 4;

    /// <summary>The ground patch's four samples.</summary>
    public static IReadOnlyList<short> PatchSamples { get; } = [16, 32, 48, 80];

    /// <summary>Builds the fixture for <paramref name="platform" />.</summary>
    public static World Build(BosPlatform platform)
    {
        var w = new Writer();
        w.Take(BosWorldHeader.AreaLength);
        var regionB8 = w.Take(RegionB8Length);
        var shadow = w.Take(ShadowMaskLength);
        var automap = platform == BosPlatform.Ps2 ? w.Take(Ps2AutomapLength) : 0;
        var patch = w.Take(BosGroundPatch.HeaderLength + 2 * PatchSamples.Count);
        var records = w.Take(BosGroundRecord.Length);
        var list = w.Take(4);
        var cellTable = w.Take(4);
        var kd = w.Take(KdLength);
        var elements = w.Take(3 * BosWorldElement.Length, 16);
        var groups = w.Position;
        var payload = platform == BosPlatform.Ps2
            ? w.Take(PacketQwords * 16)
            : w.Take(BosWorldPayloads.XboxMeshRecordLength, 128);
        var water = w.Take(BosWorldWaterRecord.Length, 16);
        var cells = w.Take(2 * BosWorldFile.TextureCellEntryLength);
        var indexBuffer = 0;
        var vertexBlock = 0;
        if (platform == BosPlatform.Xbox)
        {
            automap = w.Take(XboxAutomapLength, 16);
            indexBuffer = w.Take(2 * XboxVertices, 16);
            vertexBlock = w.Take(4 + BosWorldPayloads.XboxVertexLength * XboxVertices, 16);
        }

        var b = new byte[w.Position];
        var layout = new WorldLayout
        {
            RegionB8 = regionB8, ShadowMask = shadow, Automap = automap, Patch = patch, Records = records, List = list,
            CellTable = cellTable, Kd = kd, Elements = elements, Groups = groups, Payload = payload, Water = water,
            TextureCells = cells, IndexBuffer = indexBuffer, VertexBlock = vertexBlock
        };
        WriteHeader(b, layout, platform);
        for (var i = 0; i < RegionB8Length; i++)
        {
            b[regionB8 + i] = (byte)(0xA0 + i);
        }

        b.AsSpan(shadow, ShadowMaskLength).Fill(0x5A);
        WriteAutomap(b, automap, platform);
        WriteGround(b, layout);
        WriteKdTree(b, kd);
        WriteElements(b, layout, platform);
        WritePayloads(b, layout, platform);
        WriteI32(b, cells, 2048);
        WriteI32(b, cells + 4, 4096);
        return new World(b, layout);
    }

    private static void WriteHeader(byte[] b, WorldLayout l, BosPlatform platform)
    {
        WriteI32(b, 0x00, 3);
        WriteI32(b, 0x04, l.Kd);
        WriteI32(b, 0x08, 0);
        WriteI32(b, 0x0C, 0);
        WriteI32(b, 0x10, 1);
        WriteI32(b, 0x14, 1);
        WriteI32(b, 0x18, l.CellTable);
        WriteI32(b, 0x1C, 1);
        WriteI32(b, 0x20, l.Records);
        WriteI32(b, 0x24, l.Elements);
        WriteI32(b, 0x28, -1);
        WriteI32(b, 0x2C, -1);
        WriteI32(b, 0x38, BosWorldHeader.AreaLength);
        WriteI32(b, 0x3C, -16);
        WriteI32(b, 0x40, -16);
        WriteI32(b, 0x44, 16);
        WriteI32(b, 0x48, 16);
        WriteI32(b, 0x4C, l.ShadowMask);
        WriteI32(b, 0x50, 0);
        WriteI32(b, 0x54, l.Groups);
        WriteI32(b, 0x58, LowestCell);
        WriteI32(b, 0x5C, LowestCell + 1);
        WriteI32(b, 0x60, platform == BosPlatform.Ps2 ? 2 : 3);
        WriteI32(b, 0x64, l.TextureCells);
        BinaryPrimitives.WriteSingleLittleEndian(b.AsSpan(0x68), 720f);
        WriteI32(b, 0x6C, l.Automap);
    }

    private static void WriteAutomap(byte[] b, int at, BosPlatform platform)
    {
        if (platform == BosPlatform.Ps2)
        {
            // BosTexture's header: u16 width, height at +0, qwords at +6, flags at +8, the GIF offset at +0x10.
            WriteU16(b, at, 16);
            WriteU16(b, at + 2, 16);
            WriteU16(b, at + 6, 1);
            WriteI32(b, at + 8, 0x2450);
            WriteI32(b, at + 0x10, 0x40);
            b.AsSpan(at + 0x40, 16).Fill(0x33);
            return;
        }

        // BosXboxTexture's header: u16 width, height, u32 flags (0x4000 = palettized), u32 data offset 0x38.
        WriteU16(b, at, 2);
        WriteU16(b, at + 2, 2);
        WriteI32(b, at + 4, 0x4014);
        WriteI32(b, at + 8, 0x38);
        b.AsSpan(at + 0x38, 1024 + 4).Fill(0x44);
    }

    private static void WriteGround(byte[] b, WorldLayout l)
    {
        WriteI32(b, l.Patch, 0);
        WriteI32(b, l.Patch + 4, 0);
        WriteI32(b, l.Patch + 8, 2);
        WriteI32(b, l.Patch + 12, 2);
        WriteU16(b, l.Patch + 0x12, 5);
        for (var i = 0; i < PatchSamples.Count; i++)
        {
            BinaryPrimitives.WriteInt16LittleEndian(b.AsSpan(l.Patch + BosGroundPatch.HeaderLength + 2 * i),
                PatchSamples[i]);
        }

        WriteU16(b, l.Records + 4, 8);
        WriteU16(b, l.Records + 6, 8);
        WriteI32(b, l.Records + 0x0C, l.Patch);
        WriteU16(b, l.Records + 0x16, 10);
        WriteU16(b, l.Records + 0x18, 32767);
        WriteU16(b, l.List, 0);
        WriteU16(b, l.List + 2, 0xFFFF);
        WriteI32(b, l.CellTable, l.List);
    }

    /// <summary>
    ///     The split is on x: the first child holds elements 0 and 1 (largest x 12, so +2 = 3), the second the water
    ///     element 2 (smallest x 40, so +4 = 10); z runs 0 to 8 (+6 = 0, +8 = 2); bit 14 is set for the water below.
    /// </summary>
    private static void WriteKdTree(byte[] b, int at)
    {
        WriteU16(b, at, 0xC000);
        WriteU16(b, at + 2, 3);
        WriteU16(b, at + 4, 10);
        WriteU16(b, at + 6, 0);
        WriteU16(b, at + 8, 2);
        WriteU16(b, at + 10, 4);
        WriteU16(b, at + 12, 2);
        WriteU16(b, at + 14, 0);
        WriteU16(b, at + 16, 1);
        WriteU16(b, at + 18, 1);
        WriteU16(b, at + 20, 2);
    }

    private static void WriteElements(byte[] b, WorldLayout l, BosPlatform platform)
    {
        var drawnWord = platform == BosPlatform.Ps2 ? PacketQwords : 1;
        WriteElement(b, l.Elements, new ElementSpec
        {
            Payload = l.Payload, Word08 = drawnWord, Min = [0, 0, 0], Max = [10, 10, 8], Descriptor = 0x40,
            Cell = LowestCell, Position = [1, 2, 3], Flags = 0x0001, Word3E = 0x0003
        });
        WriteElement(b, l.Elements + BosWorldElement.Length, new ElementSpec
        {
            Payload = l.Payload, Word08 = drawnWord, Min = [4, 20, 0], Max = [12, 30, 6], Descriptor = 0x80,
            Cell = LowestCell, Position = [4, 5, 6], Flags = 0x0002, Word3E = 32767
        });
        WriteElement(b, l.Elements + 2 * BosWorldElement.Length, new ElementSpec
        {
            Payload = l.Water, Word08 = 0, Min = [40, 0, 2], Max = [60, 20, 2], Position = [7, 8, 9], Flags = 0x0081
        });
    }

    private static void WriteElement(byte[] b, int at, ElementSpec e)
    {
        WriteI32(b, at, e.Payload);
        WriteI32(b, at + 8, e.Word08);
        for (var k = 0; k < 3; k++)
        {
            BinaryPrimitives.WriteSingleLittleEndian(b.AsSpan(at + 0x10 + 4 * k), e.Min[k]);
            BinaryPrimitives.WriteSingleLittleEndian(b.AsSpan(at + 0x20 + 4 * k), e.Max[k]);
            BinaryPrimitives.WriteInt16LittleEndian(b.AsSpan(at + 0x36 + 2 * k), e.Position[k]);
        }

        WriteI32(b, at + 0x30, e.Descriptor);
        WriteU16(b, at + 0x34, (ushort)e.Cell);
        WriteU16(b, at + 0x3C, e.Flags);
        WriteU16(b, at + 0x3E, e.Word3E);
    }

    private static void WritePayloads(byte[] b, WorldLayout l, BosPlatform platform)
    {
        if (platform == BosPlatform.Ps2)
        {
            // Three NOPs and a DIRECT (spec 6.2), then a qword of packet data.
            WriteI32(b, l.Payload + 12, 0x50000001);
            b.AsSpan(l.Payload + 16, 16).Fill(0x11);
        }
        else
        {
            WriteI32(b, l.Payload, l.VertexBlock);
            WriteI32(b, l.Payload + 4, XboxVertices);
            WriteI32(b, l.Payload + 8, l.IndexBuffer);
            WriteI32(b, l.Payload + 12, XboxVertices);
            for (var i = 0; i < XboxVertices; i++)
            {
                WriteU16(b, l.IndexBuffer + 2 * i, (ushort)i);
            }

            WriteI32(b, l.VertexBlock, BosWorldPayloads.XboxVertexLength * XboxVertices);
            b.AsSpan(l.VertexBlock + 4, BosWorldPayloads.XboxVertexLength * XboxVertices).Fill(0x22);
        }

        // Water: no neighbours, the runtime words zero, and a recognisable 128-byte block.
        for (var k = 0; k < 4; k++)
        {
            WriteU16(b, l.Water + 2 * k, 0xFFFF);
        }

        b.AsSpan(l.Water + 16, BosWorldWaterRecord.Length - 16).Fill(0x77);
    }

    public static void WriteI32(byte[] b, int at, int value)
    {
        BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(at), value);
    }

    public static void WriteU16(byte[] b, int at, ushort value)
    {
        BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(at), value);
    }

    /// <summary>Where each structure of the fixture starts (0 for one the console does not have there).</summary>
    internal sealed class WorldLayout
    {
        public required int RegionB8 { get; init; }
        public required int ShadowMask { get; init; }
        public required int Automap { get; init; }
        public required int Patch { get; init; }
        public required int Records { get; init; }
        public required int List { get; init; }
        public required int CellTable { get; init; }
        public required int Kd { get; init; }
        public required int Elements { get; init; }
        public required int Groups { get; init; }
        public required int Payload { get; init; }
        public required int Water { get; init; }
        public required int TextureCells { get; init; }
        public required int IndexBuffer { get; init; }
        public required int VertexBlock { get; init; }
    }

    /// <summary>One element's stored fields.</summary>
    private sealed class ElementSpec
    {
        public required int Payload { get; init; }
        public required int Word08 { get; init; }
        public required IReadOnlyList<float> Min { get; init; }
        public required IReadOnlyList<float> Max { get; init; }
        public int Descriptor { get; init; }
        public int Cell { get; init; }
        public required IReadOnlyList<short> Position { get; init; }
        public required ushort Flags { get; init; }
        public ushort Word3E { get; init; }
    }

    /// <summary>The section bytes and where each structure starts.</summary>
    internal sealed record World(byte[] Bytes, WorldLayout Layout);

    /// <summary>Lays structures out back to back, each optionally aligned.</summary>
    private sealed class Writer
    {
        public int Position { get; private set; }

        public int Take(int length, int align = 1)
        {
            Position = (Position + align - 1) / align * align;
            var at = Position;
            Position += length;
            return at;
        }
    }
}
