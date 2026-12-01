using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using BethesdaMultitool.Tests.Core.Formats.BrotherhoodOfSteel;
using static BethesdaMultitool.Tests.Core.Formats.BrotherhoodOfSteel.BosWorldTextureFixture;

namespace BethesdaMultitool.Tests.Core.Modeling.Scene.BrotherhoodOfSteel;

/// <summary>
///     A synthetic PS2 level for the S10 alpha rules, laid out as the S4 fixture's (<see cref="BosLevelSceneFixture" />,
///     docs/formats/bos-level-worlds.md sections 1 to 9): <c>DATA/C1/TSA/TSA.DDF</c> (one class-8 level record keyed by the
///     chosen long name, its <c>+0xD0..+0xD3</c> = 40, 40, 60, <see cref="RecordAlpha" /> like the docks levels'),
///     <c>TSA.CLP</c> (the world, a one-entry placement list, a script, a voice directory, the S4 water texture) and
///     <c>TSA_T.CLP</c> (the pack <c>&lt;long name&gt;.tex</c> and the authoring strings naming the long name). Every byte
///     is written here from the spec's layouts and the S1 to S4 fixtures, never read back from the code under test.
/// </summary>
/// <remarks>
///     <para>
///         Three elements, each with its retail flags and its retail packet prologue: <see cref="PlainElement" /> (flags
///         0x0001, ALPHA_1 = 2 and TEST_1 0x587F4, one program-70 quad), <see cref="CutoutElement" /> (0x0401, ALPHA_1 = 1
///         and TEST_1 0x582F5, the same quad) and <see cref="EnvironmentElement" /> (0x0011: ALPHA_2 = 0x2A, ALPHA_1 = 9 and
///         TEST_1 0x587F4, a program-72 quad of two kept triangles, then a FLUSH, a second DIRECT setting ALPHA_1 =
///         <see cref="DarkeningAlpha1" /> (or 9 for the control) and TEST_1 0x587F4, and a program-70 triangle).
///     </para>
///     <para>
///         The texture chunk holds three 16 x 16 descriptors (0x40, 0x80, 0xC0) over ONE palette block whose stored entry s
///         is (R, G, B) = (s, 255 - s, s ^ 0x5A) with alpha <see cref="StoredAlpha" />(s) = min(s, 0x80), read on the PS2
///         at logical index i with bits 3 and 4 of s swapped (GS CSM1); every texture's texel i is logical index i, so each
///         index is used once.
///     </para>
/// </remarks>
internal static class BosLevelSceneAlphaFixture
{
    /// <summary>The directory code and file stem.</summary>
    public const string Code = "TSA";

    /// <summary>A long name no start-up script entry names: the record's A is the level's Af.</summary>
    public const string OrdinaryName = "TEST_2a";

    /// <summary>The long name of the docks level whose start script sets A = 0x80 over the record's 0x64.</summary>
    public const string OverrideName = "DOCKS_3";

    /// <summary>The record's A (<c>+0xD3</c>), DOCKS_3's retail value.</summary>
    public const byte RecordAlpha = 0x64;

    /// <summary>The ALPHA_1 the environment packet's second DIRECT writes: the plain darkening.</summary>
    public const int DarkeningAlpha1 = 2;

    /// <summary>The plain element.</summary>
    public const int PlainElement = 0;

    /// <summary>The cutout element.</summary>
    public const int CutoutElement = 1;

    /// <summary>The flag-0x10 element.</summary>
    public const int EnvironmentElement = 2;

    /// <summary>The level file's path.</summary>
    public const string DataFilePath = "DATA/C1/" + Code + "/" + Code + ".DDF";

    /// <summary>The level clump's path.</summary>
    public const string LevelClumpPath = "DATA/C1/" + Code + "/" + Code + ".CLP";

    /// <summary>The texture clump's path.</summary>
    public const string TextureClumpPath = "DATA/C1/" + Code + "/" + Code + "_T.CLP";

    private static readonly int[][] Quad = [[0, 0, 0], [64, 0, 0], [0, 64, 0], [64, 64, 0]];

    private static readonly int[][] Triangle = [[0, 0, 0], [64, 0, 0], [0, 64, 0]];

    /// <summary>The one placement: Player1, a marker.</summary>
    private static readonly BosLevelSceneFixture.Placement[] Placements = [new("Player1", 0, 10f, 20f, 30f, [])];

    /// <summary>The stored alpha of palette entry <paramref name="stored" />: min(s, 0x80).</summary>
    public static int StoredAlpha(int stored)
    {
        return Math.Min(stored, 0x80);
    }

    /// <summary>The level as path to bytes.</summary>
    /// <param name="longName">The long name the record is keyed by and the pack is named after.</param>
    /// <param name="recordAlpha">The record's <c>+0xD3</c>.</param>
    /// <param name="darkeningAlpha1">The ALPHA_1 the environment packet's second DIRECT writes.</param>
    /// <returns>The files.</returns>
    public static Dictionary<string, byte[]> Files(string longName = OrdinaryName, byte recordAlpha = RecordAlpha,
        int darkeningAlpha1 = DarkeningAlpha1)
    {
        var (pack, cells) = Pack(Chunk());
        var lower = longName.ToLowerInvariant();
        return new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase)
        {
            [DataFilePath] = BosLevelFixture.DataFile(BosLevelFixture.Record(LevelRecord(longName, recordAlpha))),
            [LevelClumpPath] = BosClumpFixture.Build(256,
            [
                new BosClumpFixture.Entry(BosLevelFixture.WorldTag, World(cells, darkeningAlpha1)),
                new BosClumpFixture.Entry(BosLevelFixture.PlacementTag, BosLevelSceneFixture.PlacementList(Placements)),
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

    /// <summary>The level record: keyed by the long name's name hash, <c>+0xD0..+0xD3</c> = 40, 40, 60, <paramref name="alpha" />.</summary>
    /// <param name="longName">The long name.</param>
    /// <param name="alpha">The record's A.</param>
    /// <returns>The record payload.</returns>
    public static byte[] LevelRecord(string longName, byte alpha)
    {
        var record = BosLevelFixture.LevelRecord(BosNameHash.Compute(longName), []);
        record[BosLevelAmbient.ColorOffset] = 40;
        record[BosLevelAmbient.ColorOffset + 1] = 40;
        record[BosLevelAmbient.ColorOffset + 2] = 60;
        record[BosLevelAmbient.AlphaOffset] = alpha;
        return record;
    }

    /// <summary>
    ///     The level record with a chosen B (<c>+0xD0..+0xD2</c>) and world ambient slot A (<c>+0xC0..+0xC2</c>). With A = 0
    ///     the PS2 chain's unlit color min(255, B + A) and the Xbox chain's B agree, so a test of the palette's order or
    ///     alpha holds on both chains.
    /// </summary>
    /// <param name="longName">The long name.</param>
    /// <param name="alpha">The record's A byte <c>+0xD3</c> (Af).</param>
    /// <param name="color">B.</param>
    /// <param name="ambientSlot">The world ambient slot A.</param>
    /// <returns>The record payload.</returns>
    public static byte[] LevelRecord(string longName, byte alpha, (byte R, byte G, byte B) color,
        (byte R, byte G, byte B) ambientSlot)
    {
        var record = LevelRecord(longName, alpha);
        record[BosLevelAmbient.ColorOffset] = color.R;
        record[BosLevelAmbient.ColorOffset + 1] = color.G;
        record[BosLevelAmbient.ColorOffset + 2] = color.B;
        record[0xC0] = ambientSlot.R;
        record[0xC1] = ambientSlot.G;
        record[0xC2] = ambientSlot.B;
        return record;
    }

    /// <summary>
    ///     The texture chunk: three 16 x 16 descriptors (0x40, 0x80, 0xC0) over one palette block (see the type remarks),
    ///     each texture's texel i logical index i.
    /// </summary>
    /// <returns>The chunk bytes.</returns>
    public static byte[] Chunk()
    {
        var b = new ChunkBuilder(BosPlatform.Ps2, 3);
        for (var i = 0; i < 3; i++)
        {
            b.SetDescriptor(i, 16, 16);
        }

        var palette = b.Append(PaletteBlock(DistinctColours(StoredAlpha),
            new byte[BosWorldTexturePalette.ContextTableLength], RawByteCode));
        for (var i = 0; i < 3; i++)
        {
            var block = b.Append(RawBlock(static texel => texel));
            b.AppendDataArea(i, palette, new Group(0, 0, 0, 0, block));
        }

        return b.Build();
    }

    /// <summary>
    ///     The world section: the header, 16 raw bytes at 0xB8, a one-leaf kd-tree naming the three elements, the
    ///     elements, the three packets and the texture cell table.
    /// </summary>
    /// <param name="cells">The pack's cells.</param>
    /// <param name="darkeningAlpha1">The ALPHA_1 of the environment packet's second DIRECT.</param>
    /// <returns>The section bytes.</returns>
    public static byte[] World(IReadOnlyList<BosWorldTextureCell> cells, int darkeningAlpha1)
    {
        ArgumentNullException.ThrowIfNull(cells);
        byte[][] packets = [BosLevelSceneFixture.Packet(), CutoutPacket(), EnvironmentPacket(darkeningAlpha1)];
        var at = BosWorldHeader.AreaLength;
        var regionB8 = at;
        at += 16;
        var kd = at;
        at += 2 + 2 * packets.Length;
        var elements = Align(at, 16);
        at = elements + packets.Length * BosWorldElement.Length;
        var offsets = new int[packets.Length];
        for (var i = 0; i < packets.Length; i++)
        {
            offsets[i] = Align(at, 16);
            at = offsets[i] + packets[i].Length;
        }

        var cellTable = Align(at, 4);
        at = cellTable + cells.Count * BosWorldFile.TextureCellEntryLength;
        var w = new byte[at];
        BosWorldFixture.WriteI32(w, 0x00, packets.Length);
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
        BosWorldFixture.WriteU16(w, kd, (ushort)packets.Length);
        ushort[] flags =
        [
            BosWorldElement.AxisAlignedFlag, BosWorldElement.AxisAlignedFlag | BosWorldElement.CutoutFlag,
            BosWorldElement.AxisAlignedFlag | BosWorldElement.EnvironmentPassFlag
        ];
        for (var i = 0; i < packets.Length; i++)
        {
            BosWorldFixture.WriteU16(w, kd + 2 + 2 * i, (ushort)i);
            WriteElement(w, elements + i * BosWorldElement.Length, offsets[i], packets[i].Length / 16, 0x40 * (i + 1),
                (short)(40 + 160 * i), flags[i]);
            packets[i].CopyTo(w, offsets[i]);
        }

        for (var i = 0; i < cells.Count; i++)
        {
            BosWorldFixture.WriteI32(w, cellTable + 8 * i, cells[i].Offset);
            BosWorldFixture.WriteI32(w, cellTable + 8 * i + 4, cells[i].Size);
        }

        return w;
    }

    /// <summary>The cutout packet: three NOPs, a DIRECT setting ALPHA_1 = 1 and TEST_1 0x582F5, one program-70 quad.</summary>
    public static byte[] CutoutPacket()
    {
        return new BosVifPacketBuilder().Nop().Nop().Nop()
            .Direct(BosVifPacketBuilder.AddressDataPayload(BosWorldAlpha.Alpha1Register, 1,
                BosWorldAlpha.Test1Register, 0x582F5))
            .WorldBatch(new BosVifTestBatch
            {
                Positions = Quad,
                Triples = [[0, 0, 0], [3, 3, 3], [6, 6, 6], [9, 9, 9]],
                Nloop = 4
            }).Build();
    }

    /// <summary>
    ///     The flag-0x10 packet (spec 6.2): three NOPs, a DIRECT setting ALPHA_2 = 0x2A, ALPHA_1 = 9 and TEST_1 0x587F4, a
    ///     program-72 quad (two kept triangles, NREG 4 control values 4 s + 1), a FLUSH, a DIRECT setting ALPHA_1 =
    ///     <paramref name="darkeningAlpha1" /> and TEST_1 0x587F4, then a program-70 triangle (one kept triangle).
    /// </summary>
    /// <param name="darkeningAlpha1">The second DIRECT's ALPHA_1.</param>
    /// <returns>The packet bytes.</returns>
    public static byte[] EnvironmentPacket(int darkeningAlpha1)
    {
        return new BosVifPacketBuilder().Nop().Nop().Nop()
            .Direct(AddressData((0x43, 0x2A), (BosWorldAlpha.Alpha1Register, 9), (BosWorldAlpha.Test1Register, 0x587F4)))
            .WorldBatch(new BosVifTestBatch
            {
                Positions = Quad,
                Triples = [[1, 1, 1], [5, 5, 5], [9, 9, 9], [13, 13, 13]],
                Program = 72,
                Nloop = 4
            })
            .Flush()
            .Direct(BosVifPacketBuilder.AddressDataPayload(BosWorldAlpha.Alpha1Register, darkeningAlpha1,
                BosWorldAlpha.Test1Register, 0x587F4))
            .WorldBatch(new BosVifTestBatch
            {
                Positions = Triangle,
                Triples = [[0, 0, 0], [3, 3, 3], [6, 6, 6]],
                Nloop = 3
            }).Build();
    }

    /// <summary>A PACKED A+D tag (NLOOP n, EOP, NREG 1, REGS 0xE) and its (value, register) qwords.</summary>
    private static byte[] AddressData(params (int Register, long Value)[] writes)
    {
        var payload = new byte[16 + 16 * writes.Length];
        BinaryPrimitives.WriteUInt64LittleEndian(payload, (ulong)writes.Length | (1UL << 15) | (1UL << 60));
        BinaryPrimitives.WriteUInt64LittleEndian(payload.AsSpan(8), 0xE);
        for (var i = 0; i < writes.Length; i++)
        {
            BinaryPrimitives.WriteInt64LittleEndian(payload.AsSpan(16 + 16 * i), writes[i].Value);
            BinaryPrimitives.WriteInt64LittleEndian(payload.AsSpan(24 + 16 * i), writes[i].Register);
        }

        return payload;
    }

    private static int Align(int value, int unit)
    {
        return (value + unit - 1) / unit * unit;
    }

    /// <summary>
    ///     One element: payload, qwords, descriptor, cell, rotation code 0, position (x, 80, 12) in quarter units and the
    ///     box its 64 x 64 quad covers at it: (x / 4 .. x / 4 + 16, 20 .. 36, 3).
    /// </summary>
    private static void WriteElement(byte[] w, int at, int payload, int qwords, int descriptor, short x, ushort flags)
    {
        BosWorldFixture.WriteI32(w, at, payload);
        BosWorldFixture.WriteI32(w, at + 8, qwords);
        float[] min = [x / 4f, 20f, 3f];
        float[] max = [x / 4f + 16f, 36f, 3f];
        short[] position = [x, 80, 12];
        for (var k = 0; k < 3; k++)
        {
            BinaryPrimitives.WriteSingleLittleEndian(w.AsSpan(at + 0x10 + 4 * k), min[k]);
            BinaryPrimitives.WriteSingleLittleEndian(w.AsSpan(at + 0x20 + 4 * k), max[k]);
            BinaryPrimitives.WriteInt16LittleEndian(w.AsSpan(at + 0x36 + 2 * k), position[k]);
        }

        BosWorldFixture.WriteI32(w, at + 0x30, descriptor);
        BinaryPrimitives.WriteInt16LittleEndian(w.AsSpan(at + 0x34), (short)FirstCell);
        BosWorldFixture.WriteU16(w, at + 0x3C, flags);
    }
}
