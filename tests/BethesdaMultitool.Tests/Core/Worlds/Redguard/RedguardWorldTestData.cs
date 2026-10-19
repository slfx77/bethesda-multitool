using System.Buffers.Binary;
using System.Text;
using BethesdaMultitool.Tests.Core.Formats.Redguard;
using BethesdaMultitool.Tests.Core.Modeling.Scene.Redguard;
using BethesdaMultitool.Tests.Helpers;

namespace BethesdaMultitool.Tests.Core.Worlds.Redguard;

/// <summary>
///     A synthetic Redguard install on disk for the world adapter, written from literal byte layouts (the scene reader's
///     fixtures, <see cref="RedguardSceneTestData" /> and <see cref="RedguardSceneTestInstall" />, and the writers here);
///     no production writer produces any byte of it.
/// </summary>
/// <remarks>
///     <para>
///         WORLD.INI: <c>start_world=1</c>, <c>start_marker=1</c>; world 1 names <c>maps\TEST.RGM</c> with TEST.WLD and
///         test.COL; world 5 names <c>MAPS\hall.rgm</c> with test.COL and no terrain; world 7 names <c>maps\test.rgm</c>
///         again with TEST.WLD and night.COL; world 9 names <c>maps\GONE.RGM</c>, which is absent; world 11 declares only a
///         Redbook track. Maps: TEST, HALL, LOOSE (no world names it, no ROB, no WLD) and BROKEN (an MPOB whose count does
///         not tile). Art: TEST.ROB (WALL, DOOR), HALL.ROB (WALL), TEXTURE.352, test.COL (entry i = (i, 255 - i, 7)),
///         night.COL (entry i = (7, i, 255 - i)) and, on request, TEXTURE.302 (record k a 2 x 2 of index k + 100).
///     </para>
///     <para>
///         On request, the sky world 1 names: SYSTEM.INI shaped like the shipped one
///         (<see cref="RedguardSkyTestData.ShippedSystemIni" />), <c>system\sky.GXA</c> (one 512 x 512 frame of the
///         xorshift32 stream of <see cref="SkySeed" />, its palette test.COL shifted right 2, so RG.EXE would not remap it)
///         and <c>3dart\HAZE.000</c> (the same stream's table; world 1 declares no <c>world_haze</c>, which reads 0).
///     </para>
///     <para>
///         TEST.WLD: every height index 0 but cells (11, 21) and (31, 40), index 10 (160 world units), so the quads at
///         (10, 20) and (30, 40) are not planar; every surface record 0 but cell (3, 5), record 42; scatter cleared.
///     </para>
///     <para>
///         TEST.RGM, MPOB: 0 DOORLOCK (type 1, DOOR.3D, MPSZ slot 0, a 512-unit yaw) at world (4000, -20, 50000); 1
///         ENTGATE (type 2); 2 X (type 6, world 7); 3 X (type 6, world 1); 4 WAVESND (type 2); 5 FIRE (type 3); 6 LAMP (type
///         4, radius 300); 7 ODD (type 9). MPSO: WALL at world (896, 0, 64128), inside cell (3, 5). MPSF: TEXTURE.352 record
///         1 at (6000, -10, 48000). MPSL: world 1 (radius 300), world 7 (radius 400), world 0 (radius 50). MPMK: slot 0 at
///         <see cref="MarkerA" />, slot 1 at <see cref="MarkerB" />, slot 2 unused. MPRP: one rope anchored at native
///         (6400, -30, 47000) x 256. MPSZ: row 0, half extents (10, 5, 20) and (30, 0, 40). WDNM: one graph of three nodes
///         joined 0-1 and 0-2, node 2 also naming a node 9 the graph does not hold.
///     </para>
/// </remarks>
internal static class RedguardWorldTestData
{
    /// <summary>MPMK slot 0: world (2752, -50, 60352), over quad (10, 20) at (0.75, 0.25), where the engine ground is 40.</summary>
    public static readonly (int X, int Y, int Z) MarkerA = (2752, -50, 60352);

    /// <summary>MPMK slot 1 (WORLD.INI's start): world (7872, -10, 55232), over quad (30, 40), engine ground 80.</summary>
    public static readonly (int X, int Y, int Z) MarkerB = (7872, -10, 55232);

    /// <summary>The registry (see the type remarks).</summary>
    public const string Registry =
        "[world]\r\nstart_world=1\r\nstart_marker=1\r\n" +
        "world_map[1]=maps\\TEST.RGM\r\nworld_world[1]=maps\\TEST.WLD\r\nworld_palette[1]=3dart\\test.COL\r\n" +
        "world_sky[1]=system\\sky.GXA\r\nworld_redbook[1]=2\r\n" +
        "world_map[5]=MAPS\\hall.rgm\r\nworld_palette[5]=3DART\\test.COL\r\n" +
        "world_map[7]=maps\\test.rgm\r\nworld_world[7]=maps\\TEST.WLD\r\nworld_palette[7]=3dart\\night.COL\r\n" +
        "world_map[9]=maps\\GONE.RGM\r\n" +
        "world_redbook[11]=3\r\n";

    /// <summary>The xorshift32 seed of the optional sky image and HAZE table (see the type remarks).</summary>
    public const uint SkySeed = 1019;

    /// <summary>test.COL's stored 768 bytes: entry i = (i, 255 - i, 7).</summary>
    /// <returns>The bytes.</returns>
    public static byte[] TestPaletteRgb()
    {
        return XnGineTestTextureBuilder.Rgb768(static i => ((byte)i, (byte)(255 - i), 7));
    }

    /// <summary>Writes the install (see the type remarks).</summary>
    /// <param name="surfaceTextures">Whether to write TEXTURE.302, so the surface is drawn from its records.</param>
    /// <param name="sky">Whether to write SYSTEM.INI, world 1's sky image and HAZE.000.</param>
    /// <returns>The install, which the caller disposes.</returns>
    public static Install CreateInstall(bool surfaceTextures = false, bool sky = false)
    {
        var install = new Install();
        install.Write("WORLD.INI", Encoding.ASCII.GetBytes(Registry));
        install.Write("maps/TEST.RGM", TestMap());
        install.Write("maps/TEST.WLD", Terrain());
        install.Write("maps/HALL.RGM", HallMap());
        install.Write("maps/LOOSE.RGM", LooseMap());
        install.Write("maps/BROKEN.RGM", RedguardSceneTestData.Rgm(("MPOB", [1, 0, 0, 0])));
        install.Write("3dart/TEST.ROB", RedguardSceneTestData.Rob(("WALL", 0, RedguardSceneTestInstall.Wall()),
            ("DOOR", 256, RedguardSceneTestInstall.Door())));
        install.Write("3dart/HALL.ROB", RedguardSceneTestData.Rob(("WALL", 0, RedguardSceneTestInstall.Wall())));
        install.Write("3dart/TEXTURE.352", RedguardSceneTestInstall.Texture());
        install.Write("3dart/test.COL", XnGineTestTextureBuilder.ColFile(TestPaletteRgb()));
        install.Write("3dart/night.COL", XnGineTestTextureBuilder.ColFile(
            XnGineTestTextureBuilder.Rgb768(static i => (7, (byte)i, (byte)(255 - i)))));
        if (surfaceTextures)
        {
            var records = Enumerable.Range(0, 64).Select(static k =>
                new XnGineTestTextureBuilder.TextureRecord(2, 2, [Enumerable.Repeat((byte)(k + 100), 4).ToArray()]))
                .ToArray();
            install.Write("3dart/TEXTURE.302", XnGineTestTextureBuilder.TextureFile("Landscape", records).Bytes);
        }

        if (sky)
        {
            var (texels, haze) = RedguardSkyTestData.Xorshift(SkySeed, 512);
            install.Write("SYSTEM.INI", Encoding.ASCII.GetBytes(RedguardSkyTestData.ShippedSystemIni));
            install.Write("system/sky.GXA",
                RedguardSkyTestData.Gxa(512, 512, texels, RedguardSkyTestData.SixBit(TestPaletteRgb())));
            install.Write("3dart/HAZE.000", haze);
        }

        return install;
    }

    /// <summary>TEST.RGM (see the type remarks).</summary>
    public static byte[] TestMap()
    {
        return RedguardSceneTestData.Rgm(
            ("MPOB", Objects(
                new ObjectRow(1, "DOORLOCK", "DOOR.3D", (4000 * 256, -20 * 256, 50000 * 256), (0, 512, 0), 0),
                new ObjectRow(2, "ENTGATE", "", (5000 * 256, 0, 49000 * 256)),
                new ObjectRow(6, "X", "", (5100 * 256, 0, 49100 * 256), WorldIndex: 7),
                new ObjectRow(6, "X", "", (5200 * 256, 0, 49200 * 256), WorldIndex: 1),
                new ObjectRow(2, "WAVESND", "", (5300 * 256, 0, 49300 * 256)),
                new ObjectRow(3, "FIRE", "", (5400 * 256, 0, 49400 * 256)),
                new ObjectRow(4, "LAMP", "", (5500 * 256, 0, 49500 * 256), LightRadius: 300),
                new ObjectRow(9, "ODD", "", (5600 * 256, 0, 49600 * 256)))),
            ("MPSO", RedguardSceneTestData.Statics(
                new RedguardSceneTestData.StaticRow("WALL", (896, 0, 64128), RedguardSceneTestData.IdentityMatrix))),
            ("MPSF", RedguardSceneTestData.Flats(((6000, -10, 48000), 352, 1))),
            ("MPSL", RedguardSceneTestData.Lights((1, (6100, -20, 48100), 300), (7, (6200, -20, 48200), 400),
                (0, (6300, -20, 48300), 50))),
            ("MPMK", RedguardSceneTestData.Markers((MarkerA, true), (MarkerB, true), ((0, 0, 0), false))),
            ("MPRP", Ropes((6400 * 256, -30 * 256, 47000 * 256))),
            ("MPSZ", MeshSizes(((10, 5, 20), (30, 0, 40)))),
            ("WDNM", Navigation(
            [
                ((7000, -2, 46000), [1, 2]),
                ((7100, -2, 46000), [0]),
                ((7000, -2, 46100), [0, 9])
            ])));
    }

    /// <summary>HALL.RGM: two WALL statics, a world entry for world 2, then one for world 5; no used marker.</summary>
    public static byte[] HallMap()
    {
        return RedguardSceneTestData.Rgm(
            ("MPOB", Objects(
                new ObjectRow(6, "X", "", (32100 * 256, 0, 33100 * 256), WorldIndex: 2),
                new ObjectRow(6, "X", "", (32200 * 256, -12 * 256, 33200 * 256), WorldIndex: 5))),
            ("MPSO", RedguardSceneTestData.Statics(
                new RedguardSceneTestData.StaticRow("WALL", (32000, 0, 33000), RedguardSceneTestData.IdentityMatrix),
                new RedguardSceneTestData.StaticRow("WALL", (32300, 0, 33000), RedguardSceneTestData.IdentityMatrix))),
            ("MPMK", RedguardSceneTestData.Markers(((0, 0, 0), false))));
    }

    /// <summary>LOOSE.RGM: one entry, ENTDOOR, at world (1000, -5, 2000), and nothing else.</summary>
    public static byte[] LooseMap()
    {
        return RedguardSceneTestData.Rgm(
            ("MPOB", Objects(new ObjectRow(2, "ENTDOOR", "", (1000 * 256, -5 * 256, 2000 * 256)))));
    }

    /// <summary>TEST.WLD (see the type remarks).</summary>
    public static byte[] Terrain()
    {
        return Wld(static (x, z) => (x, z) is (11, 21) or (31, 40) ? (byte)10 : (byte)0,
            static (x, z) => (x, z) is (3, 5) ? (byte)42 : (byte)0);
    }

    /// <summary>
    ///     A stored WLD (the scene reader's literal layout) whose height (quarter 0) and surface (quarter 2) layers hold the
    ///     given cell values and whose scatter layer (quarter 1) is cleared, as on every retail file.
    /// </summary>
    /// <param name="height">The layer-0 byte of cell (x, z).</param>
    /// <param name="surface">The layer-2 byte of cell (x, z).</param>
    /// <returns>The file.</returns>
    public static byte[] Wld(Func<int, int, byte> height, Func<int, int, byte> surface)
    {
        var bytes = RedguardSceneTestData.Wld();
        for (var z = 0; z < 256; z++)
        {
            for (var x = 0; x < 256; x++)
            {
                var tile = (z / 128) * 2 + x / 128;
                var cell = (z % 128) * 128 + x % 128;
                var payload = 1184 + tile * 65558 + 22;
                bytes[payload + cell] = height(x, z);
                bytes[payload + 16384 + cell] = 0;
                bytes[payload + 2 * 16384 + cell] = surface(x, z);
            }
        }

        return bytes;
    }

    /// <summary>MPOB rows at the 66-byte layout, with the light radius (+54), MPSZ slot (+56) and world index (+58).</summary>
    public static byte[] Objects(params ObjectRow[] rows)
    {
        var payload = new byte[4 + 66 * rows.Length];
        BinaryPrimitives.WriteUInt32LittleEndian(payload, (uint)rows.Length);
        for (var i = 0; i < rows.Length; i++)
        {
            var row = payload.AsSpan(4 + 66 * i, 66);
            var r = rows[i];
            BinaryPrimitives.WriteUInt16LittleEndian(row[4..], r.Type);
            Encoding.ASCII.GetBytes(r.Name).CopyTo(row[6..]);
            Encoding.ASCII.GetBytes(r.Mesh).CopyTo(row[15..]);
            BinaryPrimitives.WriteUInt16LittleEndian(row[24..], r.Mesh.Length > 0 ? (ushort)1 : (ushort)0);
            Vector(row[26..], r.Position);
            Vector(row[38..], r.Angles ?? (0, 0, 0));
            BinaryPrimitives.WriteUInt16LittleEndian(row[54..], r.LightRadius);
            BinaryPrimitives.WriteInt16LittleEndian(row[56..], r.MeshSlot);
            BinaryPrimitives.WriteUInt16LittleEndian(row[58..], r.WorldIndex);
        }

        return payload;
    }

    /// <summary>MPRP rows at the 80-byte layout: anchor +4, link count 24 at +32, CTTORT01 at +34, ROPELINK at +43.</summary>
    public static byte[] Ropes(params (int X, int Y, int Z)[] anchors)
    {
        var payload = new byte[4 + 80 * anchors.Length];
        BinaryPrimitives.WriteUInt32LittleEndian(payload, (uint)anchors.Length);
        for (var i = 0; i < anchors.Length; i++)
        {
            var row = payload.AsSpan(4 + 80 * i, 80);
            Vector(row[4..], anchors[i]);
            BinaryPrimitives.WriteUInt16LittleEndian(row[32..], 24);
            "CTTORT01"u8.CopyTo(row[34..]);
            "ROPELINK"u8.CopyTo(row[43..]);
        }

        return payload;
    }

    /// <summary>MPSZ rows (49 bytes, no count): a zero byte, the total, three zeros, then the two half extents.</summary>
    public static byte[] MeshSizes(params ((int X, int Y, int Z) Positive, (int X, int Y, int Z) Negative)[] rows)
    {
        var payload = new byte[49 * rows.Length];
        for (var i = 0; i < rows.Length; i++)
        {
            var row = payload.AsSpan(49 * i, 49);
            var (a, b) = rows[i];
            Vector(row[1..], (a.X + b.X, a.Y + b.Y, a.Z + b.Z));
            Vector(row[25..], a);
            Vector(row[37..], b);
        }

        return payload;
    }

    /// <summary>
    ///     WDNM with one graph: a count, then the body length and the body (node counts, a centre, radius 500, then per node
    ///     its length 8 + 4 routes, u16 x, i16 y, u16 z, a zero byte, the route count and the routes, distance 1 each).
    /// </summary>
    public static byte[] Navigation(((int X, int Y, int Z) Position, int[] Routes)[] nodes)
    {
        using var body = new MemoryStream();
        Span<byte> word = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(word, (uint)nodes.Length);
        body.Write(word);
        body.Write(word);
        var centre = new byte[12];
        Vector(centre, nodes[0].Position);
        body.Write(centre);
        BinaryPrimitives.WriteUInt32LittleEndian(word, 500);
        body.Write(word);
        foreach (var (position, routes) in nodes)
        {
            var node = new byte[12 + 4 * routes.Length];
            BinaryPrimitives.WriteUInt32LittleEndian(node, (uint)(8 + 4 * routes.Length));
            BinaryPrimitives.WriteUInt16LittleEndian(node.AsSpan(4), (ushort)position.X);
            BinaryPrimitives.WriteInt16LittleEndian(node.AsSpan(6), (short)position.Y);
            BinaryPrimitives.WriteUInt16LittleEndian(node.AsSpan(8), (ushort)position.Z);
            node[11] = (byte)routes.Length;
            for (var k = 0; k < routes.Length; k++)
            {
                BinaryPrimitives.WriteUInt16LittleEndian(node.AsSpan(12 + 4 * k), (ushort)routes[k]);
                BinaryPrimitives.WriteUInt16LittleEndian(node.AsSpan(14 + 4 * k), 1);
            }

            body.Write(node);
        }

        var bytes = body.ToArray();
        var payload = new byte[8 + bytes.Length];
        BinaryPrimitives.WriteUInt32LittleEndian(payload, 1);
        BinaryPrimitives.WriteUInt32LittleEndian(payload.AsSpan(4), (uint)bytes.Length);
        bytes.CopyTo(payload, 8);
        return payload;
    }

    private static void Vector(Span<byte> target, (int X, int Y, int Z) value)
    {
        BinaryPrimitives.WriteInt32LittleEndian(target, value.X);
        BinaryPrimitives.WriteInt32LittleEndian(target[4..], value.Y);
        BinaryPrimitives.WriteInt32LittleEndian(target[8..], value.Z);
    }

    /// <summary>One MPOB row's literal fields.</summary>
    /// <param name="Type">The type word.</param>
    /// <param name="Name">The object name (at most 9 bytes).</param>
    /// <param name="Mesh">The mesh name (at most 9 bytes), empty for a row without a mesh.</param>
    /// <param name="Position">The native position (world units x 256).</param>
    /// <param name="Angles">The three 2,048-per-turn angle words, or null for none.</param>
    /// <param name="MeshSlot">The MPSZ slot, -1 for none.</param>
    /// <param name="WorldIndex">The world index (type 6).</param>
    /// <param name="LightRadius">The light radius (type 4).</param>
    internal sealed record ObjectRow(
        ushort Type,
        string Name,
        string Mesh,
        (int X, int Y, int Z) Position,
        (int X, int Y, int Z)? Angles = null,
        short MeshSlot = -1,
        ushort WorldIndex = 0,
        ushort LightRadius = 0);

    /// <summary>A temporary Redguard data directory, deleted on disposal.</summary>
    internal sealed class Install : IDisposable
    {
        /// <summary>Creates an empty directory under the temporary folder.</summary>
        public Install()
        {
            Root = Path.Combine(Path.GetTempPath(), "bmt-redguard-world-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Root);
        }

        /// <summary>The data root.</summary>
        public string Root { get; }

        /// <summary>Writes one file under the root, creating its directory.</summary>
        /// <param name="relative">The path, with slashes.</param>
        /// <param name="bytes">The content.</param>
        public void Write(string relative, byte[] bytes)
        {
            var path = Path.Combine(Root, relative.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, bytes);
        }

        /// <inheritdoc />
        public void Dispose()
        {
            try
            {
                Directory.Delete(Root, recursive: true);
            }
            catch (IOException)
            {
                // A file still open on a slow machine; the folder is in the temporary directory.
            }
            catch (UnauthorizedAccessException)
            {
                // As above.
            }
        }
    }
}
