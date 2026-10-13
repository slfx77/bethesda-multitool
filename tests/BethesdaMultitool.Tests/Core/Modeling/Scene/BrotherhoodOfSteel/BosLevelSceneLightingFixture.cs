using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using BethesdaMultitool.Tests.Core.Formats.BrotherhoodOfSteel;
using static BethesdaMultitool.Tests.Core.Formats.BrotherhoodOfSteel.BosWorldTextureFixture;

namespace BethesdaMultitool.Tests.Core.Modeling.Scene.BrotherhoodOfSteel;

/// <summary>
///     A synthetic PS2 level for the S11 world vertex lighting, laid out as the S4 and S10 fixtures'
///     (<see cref="BosLevelSceneFixture" />, <see cref="BosLevelSceneAlphaFixture" />): <c>DATA/C1/TSL/TSL.DDF</c> holds the
///     level record (keyed by the chosen long name; <c>+0xC0..+0xC2</c> A = (20, 20, 10), <c>+0xD0..+0xD3</c> B = the
///     chosen color with A 0x80) and the light record <see cref="LampName" /> (class 10: color (100, 50, 25, 8), radius 16,
///     persistent, +0xDC 1.0), plus, under the long name DOCKS_1, the record LIGHT_orange_large its start-up script creates;
///     the placement list places the lamp at the origin. Every byte is written here from the reports' layouts and the S1 to
///     S10 fixtures, never read back from the code under test.
/// </summary>
/// <remarks>
///     <para>
///         Three elements share one packet (a program-70 quad of four pool vertices at stored (0, 0), (64, 0), (0, 64),
///         (64, 64), i.e. world 0 to 16, whose strip keeps triangles (0, 1, 2) and (1, 2, 3), slot UVs at texel corners (0,
///         0), (16, 0), (0, 16), (16, 16)): <see cref="LitElement" /> (plain, flags 0x1, at the origin, texture 0x40),
///         <see cref="FarElement" /> (plain, at world x 1000: the query visits no cell of the lamp, texture 0x80) and
///         <see cref="UntexturedElement" /> (texture cell 0, at the origin). The lamp reaches pool vertex 0 of the two
///         elements at the origin with attenuation 1 and the others with 0 (distance 16 = the radius, or more).
///     </para>
///     <para>
///         The texture chunk is <see cref="BosLevelSceneAlphaFixture.Chunk" />'s: 16 x 16 textures whose texel i is logical
///         index i over one palette block, stored entry s = (s, 255 - s, s ^ 0x5A) with alpha min(s, 0x80).
///     </para>
/// </remarks>
internal static class BosLevelSceneLightingFixture
{
    /// <summary>The directory code and file stem.</summary>
    public const string Code = "TSL";

    /// <summary>A long name no start-up script entry names.</summary>
    public const string OrdinaryName = "TEST_3a";

    /// <summary>The lamp record's name.</summary>
    public const string LampName = "test_lamp";

    /// <summary>The element the lamp lights at its pool vertex 0.</summary>
    public const int LitElement = 0;

    /// <summary>The element no light reaches.</summary>
    public const int FarElement = 1;

    /// <summary>The untextured element at the origin.</summary>
    public const int UntexturedElement = 2;

    /// <summary>The level file's path.</summary>
    public const string DataFilePath = "DATA/C1/" + Code + "/" + Code + ".DDF";

    /// <summary>The level clump's path.</summary>
    public const string LevelClumpPath = "DATA/C1/" + Code + "/" + Code + ".CLP";

    /// <summary>The texture clump's path.</summary>
    public const string TextureClumpPath = "DATA/C1/" + Code + "/" + Code + "_T.CLP";

    /// <summary>A's R (+0xC0); G is <see cref="AmbientGreen" />, B <see cref="AmbientBlue" />.</summary>
    public const byte AmbientRed = 20;

    /// <summary>A's G.</summary>
    public const byte AmbientGreen = 20;

    /// <summary>A's B.</summary>
    public const byte AmbientBlue = 10;

    /// <summary>The lamp's R.</summary>
    public const byte LampRed = 100;

    /// <summary>The lamp's G.</summary>
    public const byte LampGreen = 50;

    /// <summary>The lamp's B.</summary>
    public const byte LampBlue = 25;

    /// <summary>The lamp's A.</summary>
    public const byte LampAlpha = 8;

    private static readonly int[][] Quad = [[0, 0, 0], [64, 0, 0], [0, 64, 0], [64, 64, 0]];

    private static readonly int[][] CornerUvs = [[0, 0], [256, 0], [0, 256], [256, 256]];

    /// <summary>The level as path to bytes.</summary>
    /// <param name="longName">The long name the record is keyed by and the pack is named after.</param>
    /// <param name="red">B's R (+0xD0).</param>
    /// <param name="green">B's G.</param>
    /// <param name="blue">B's B.</param>
    /// <returns>The files.</returns>
    public static Dictionary<string, byte[]> Files(string longName = OrdinaryName, byte red = 60, byte green = 40,
        byte blue = 30)
    {
        var (pack, cells) = Pack(BosLevelSceneAlphaFixture.Chunk());
        var lower = longName.ToLowerInvariant();
        var records = new List<(uint Key, byte[] Payload)>
        {
            BosLevelFixture.Record(LevelRecord(longName, red, green, blue)),
            BosLevelFixture.Record(BosWorldLightFixture.LightRecord(BosNameHash.Compute(LampName),
                (LampRed, LampGreen, LampBlue, LampAlpha), 16f)),
            BosLevelFixture.Record(BosWorldLightFixture.LightRecord(BosNameHash.Compute("LIGHT_orange_large"),
                (255, 193, 132, 0), 200f))
        };
        BosLevelSceneFixture.Placement[] placements = [new(LampName, 0, 0f, 0f, 0f, []), new("Player1", 0, 5f, 5f, 0f, [])];
        return new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase)
        {
            [DataFilePath] = BosLevelFixture.DataFile([.. records]),
            [LevelClumpPath] = BosClumpFixture.Build(256,
            [
                new BosClumpFixture.Entry(BosLevelFixture.WorldTag, World(cells)),
                new BosClumpFixture.Entry(BosLevelFixture.PlacementTag, BosLevelSceneFixture.PlacementList(placements)),
                new BosClumpFixture.Entry(BosLevelFixture.ScriptTag, [9, 10, 11, 12]),
                new BosClumpFixture.Entry(BosLevelFixture.VoiceTag, [13, 14]),
                new BosClumpFixture.Entry(BosLevelFixture.WaterTag, BosLevelSceneFixture.WaterTexture())
            ], "c1/" + Code + "/" + Code + ".clp"),
            [TextureClumpPath] = BosClumpFixture.Build(4096,
            [
                new BosClumpFixture.Entry(BosAssetHash.Compute(lower + ".hsh"), [1, 0, 0, 0]),
                new BosClumpFixture.Entry(BosAssetHash.Compute(lower + ".tex"), pack),
                new BosClumpFixture.Entry(BosAssetHash.Compute(lower + ".vat"), new byte[16])
            ], lower + ".vat\0ets/levels/" + longName + "/" + longName + ".vat")
        };
    }

    /// <summary>The level record: keyed by the long name, A = (20, 20, 10), B = (R, G, B, 0x80).</summary>
    public static byte[] LevelRecord(string longName, byte red, byte green, byte blue)
    {
        var record = BosLevelFixture.LevelRecord(BosNameHash.Compute(longName), []);
        record[0xC0] = AmbientRed;
        record[0xC1] = AmbientGreen;
        record[0xC2] = AmbientBlue;
        record[BosLevelAmbient.ColorOffset] = red;
        record[BosLevelAmbient.ColorOffset + 1] = green;
        record[BosLevelAmbient.ColorOffset + 2] = blue;
        record[BosLevelAmbient.AlphaOffset] = 0x80;
        return record;
    }

    /// <summary>The shared packet: the retail prologue and one program-70 quad with the corner UVs.</summary>
    public static byte[] Packet()
    {
        return new BosVifPacketBuilder().Prologue().WorldBatch(new BosVifTestBatch
        {
            Positions = Quad,
            Triples = [[0, 0, 0], [3, 3, 3], [6, 6, 6], [9, 9, 9]],
            Nloop = 4,
            Uvs = CornerUvs
        }).Build();
    }

    /// <summary>The world section: header, 16 raw bytes at 0xB8, a one-leaf kd-tree, the three elements, the packet and the cell table.</summary>
    public static byte[] World(IReadOnlyList<BosWorldTextureCell> cells)
    {
        ArgumentNullException.ThrowIfNull(cells);
        var packet = Packet();
        var at = BosWorldHeader.AreaLength;
        var regionB8 = at;
        at += 16;
        var kd = at;
        at += 2 + 2 * 3;
        var elements = Align(at, 16);
        at = elements + 3 * BosWorldElement.Length;
        var payload = Align(at, 16);
        at = payload + packet.Length;
        var cellTable = Align(at, 4);
        at = cellTable + cells.Count * BosWorldFile.TextureCellEntryLength;
        var w = new byte[at];
        BosWorldFixture.WriteI32(w, 0x00, 3);
        BosWorldFixture.WriteI32(w, 0x04, kd);
        BosWorldFixture.WriteI32(w, 0x18, regionB8);
        BosWorldFixture.WriteI32(w, 0x20, regionB8);
        BosWorldFixture.WriteI32(w, 0x24, elements);
        BosWorldFixture.WriteI32(w, 0x28, -1);
        BosWorldFixture.WriteI32(w, 0x2C, -1);
        BosWorldFixture.WriteI32(w, 0x38, regionB8);
        BosWorldFixture.WriteI32(w, 0x4C, regionB8);
        BosWorldFixture.WriteI32(w, 0x54, regionB8);
        BosWorldFixture.WriteI32(w, 0x58, cells[0].CellNumber);
        BosWorldFixture.WriteI32(w, 0x5C, cells[^1].CellNumber);
        BosWorldFixture.WriteI32(w, 0x60, 2);
        BosWorldFixture.WriteI32(w, 0x64, cellTable);
        BinaryPrimitives.WriteSingleLittleEndian(w.AsSpan(0x68), 720f);
        BosWorldFixture.WriteU16(w, kd, 3);
        for (var i = 0; i < 3; i++)
        {
            BosWorldFixture.WriteU16(w, kd + 2 + 2 * i, (ushort)i);
        }

        var qwords = packet.Length / 16;
        WriteElement(w, elements, payload, qwords, 0x40, (short)FirstCell, 0);
        WriteElement(w, elements + BosWorldElement.Length, payload, qwords, 0x80, (short)FirstCell, 4000);
        WriteElement(w, elements + 2 * BosWorldElement.Length, payload, qwords, 0, 0, 0);
        packet.CopyTo(w, payload);
        for (var i = 0; i < cells.Count; i++)
        {
            BosWorldFixture.WriteI32(w, cellTable + 8 * i, cells[i].Offset);
            BosWorldFixture.WriteI32(w, cellTable + 8 * i + 4, cells[i].Size);
        }

        return w;
    }

    private static int Align(int value, int unit)
    {
        return (value + unit - 1) / unit * unit;
    }

    /// <summary>One plain axis-aligned element (rotation code 0) at (x, 0, 0) quarter units, its box the quad's.</summary>
    private static void WriteElement(byte[] w, int at, int payload, int qwords, int descriptor, short cell, short x)
    {
        BosWorldFixture.WriteI32(w, at, payload);
        BosWorldFixture.WriteI32(w, at + 8, qwords);
        float[] min = [x / 4f, 0f, 0f];
        float[] max = [x / 4f + 16f, 16f, 0f];
        for (var k = 0; k < 3; k++)
        {
            BinaryPrimitives.WriteSingleLittleEndian(w.AsSpan(at + 0x10 + 4 * k), min[k]);
            BinaryPrimitives.WriteSingleLittleEndian(w.AsSpan(at + 0x20 + 4 * k), max[k]);
        }

        BinaryPrimitives.WriteInt16LittleEndian(w.AsSpan(at + 0x36), x);
        BosWorldFixture.WriteI32(w, at + 0x30, descriptor);
        BinaryPrimitives.WriteInt16LittleEndian(w.AsSpan(at + 0x34), cell);
        BosWorldFixture.WriteU16(w, at + 0x3C, BosWorldElement.AxisAlignedFlag);
    }
}
