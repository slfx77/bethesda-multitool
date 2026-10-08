using System.Buffers.Binary;
using BethesdaMultitool.Tests.Core.Formats.Daggerfall;
using BethesdaMultitool.Tests.Core.Modeling.Scene.Daggerfall;
using BethesdaMultitool.Tests.Helpers;

namespace BethesdaMultitool.Tests.Core.Worlds.Daggerfall;

/// <summary>
///     A synthetic Daggerfall install on disk for the world adapter, written from literal byte layouts: the MAPS.BSA parser
///     tests' writer (<see cref="DaggerfallMapsFixture" />), the dungeon scene tests' writers
///     (<see cref="DaggerfallTestBlockBuilder" />, <see cref="DaggerfallSceneTestSupport" />,
///     <see cref="ClassicContainerFixture" />) and the WOODS.WLD and PAK writers here, which restate the layouts
///     <c>DaggerfallWoodsFile</c> and <c>DaggerfallPakFile</c> document; no production writer produces any byte of it.
/// </summary>
/// <remarks>
///     <para>
///         The install root holds <c>ARENA2</c>, as Steam's <c>DF\DAGGER</c> does. MAPS.BSA: region 0 (Alik'r Desert) holds
///         Test Manor (a wealthy home at map pixel (613, 382), 1 x 1 blocks, location id 26052, two buildings, no dungeon)
///         and Test Ruin (a ruin at (598, 387), location id 100, not discovered, whose crypt record "Test Ruin" uses no block
///         slot); region 17 (Daggerfall) holds Test Hold (a keep at (109, 158), 2 x 1 blocks, location id 100, a human
///         stronghold whose record "Test Hold" uses three slots: N0000000.RDB at (0, 0) with the start flag, W0000001.RDB at
///         (1, -1) and the absent N0000099.RDB at (0, 1)) and Test City (a city at (110, 160), 3 x 2 blocks, location id
///         200); every other region is authored empty, as retail writes its 17. Longitude is 128 x + 64 and latitude
///         128 (499 - y) + 64, the centers of the pixels; the map ids carry 0x4C above the world pixel id.
///     </para>
///     <para>
///         BLOCKS.BSA: N0000000.RDB, one list: object 0 a model of ARCH3D 5090 at (100, 0, 100) turned 512, object 1 a
///         TEXTURE.210 record 0 flat at (50, -16, 50), object 2 the start marker (TEXTURE.199 record 10) at (1000, -64, 600),
///         object 3 a light of radius 50 at (300, -100, 300). W0000001.RDB, 4 x 4 lists (FALL.EXE loads 0, 1, 4 and 5): list
///         0 holds object 0, a model of 5090 at (200, 0, 1900) with an action (axis 2, duration 10, magnitude 512), and
///         object 1, a TEXTURE.199 record 10 flat at (700, -32, 700) (not the start block, so an editor flat); list 2 holds
///         object 2, a model at (500, 0, 500) the game never loads. ARCH3D.BSA holds 5090 (a solid-colored square),
///         ART_PAL.COL, TEXTURE.210 (one 2 x 4 record) and TEXTURE.199 (eleven 4 x 4 records).
///     </para>
///     <para>
///         On request, the world rasters: WOODS.WLD with every height 0 but (613, 382) at 200 and (109, 158) at 90;
///         CLIMATE.PAK with every value 223 but (613, 382) at 231; POLITIC.PAK with every value 64 but (613, 382) at 128 and
///         (109, 158) at 145.
///     </para>
/// </remarks>
internal static class DaggerfallWorldTestData
{
    /// <summary>The region of Test Hold.</summary>
    public const int HoldRegion = 17;

    /// <summary>Test Manor's map pixel.</summary>
    public static readonly (int X, int Y) ManorPixel = (613, 382);

    /// <summary>Test Hold's map pixel.</summary>
    public static readonly (int X, int Y) HoldPixel = (109, 158);

    /// <summary>Writes the install (see the type remarks).</summary>
    /// <param name="rasters">Whether to write WOODS.WLD, CLIMATE.PAK and POLITIC.PAK.</param>
    /// <param name="startMarker">
    ///     Whether N0000000.RDB holds its start marker (without it, the light is object 2 and no start marker exists).
    /// </param>
    /// <returns>The install, which the caller disposes.</returns>
    public static Install CreateInstall(bool rasters = false, bool startMarker = true)
    {
        var install = new Install();
        using var fixture = new ClassicContainerFixture();
        install.Write("ARENA2/MAPS.BSA", Maps());
        install.Write("ARENA2/BLOCKS.BSA", File.ReadAllBytes(fixture.WriteNamedBsa(
            ("N0000000.RDB", StartBlock(startMarker), false), ("W0000001.RDB", OtherBlock(), false))));
        install.Write("ARENA2/ARCH3D.BSA", File.ReadAllBytes(fixture.WriteNumberedBsa(
            (5090, DaggerfallSceneTestSupport.SolidMesh()))));
        install.Write("ARENA2/ART_PAL.COL", DaggerfallSceneTestSupport.Palette());
        install.Write("ARENA2/TEXTURE.210", DaggerfallSceneTestSupport.Sprites(0, (2, 4)));
        install.Write("ARENA2/TEXTURE.199",
            DaggerfallSceneTestSupport.Sprites(0, Enumerable.Repeat((4, 4), 11).ToArray()));
        if (rasters)
        {
            install.Write("ARENA2/WOODS.WLD", Woods());
            install.Write("ARENA2/CLIMATE.PAK", Pak(223, (ManorPixel.X, ManorPixel.Y, 231)));
            install.Write("ARENA2/POLITIC.PAK",
                Pak(64, (ManorPixel.X, ManorPixel.Y, 128), (HoldPixel.X, HoldPixel.Y, 145)));
        }

        return install;
    }

    /// <summary>N0000000.RDB (see the type remarks).</summary>
    /// <param name="startMarker">Whether to place the start marker as object 2.</param>
    public static byte[] StartBlock(bool startMarker = true)
    {
        var block = new DaggerfallTestBlockBuilder();
        block.Reference(0, "05090", "DOR");
        block.AddModel(0, (100, 0, 100), (0, 512, 0), 0);
        block.AddFlat(0, (50, -16, 50), 210, 0);
        if (startMarker)
        {
            block.AddFlat(0, (1000, -64, 600), 199, 10);
        }

        block.AddLight(0, (300, -100, 300), 50);
        return block.Build();
    }

    /// <summary>W0000001.RDB (see the type remarks).</summary>
    public static byte[] OtherBlock()
    {
        var block = new DaggerfallTestBlockBuilder(4, 4);
        block.Reference(0, "05090", "LEV");
        block.AddModel(0, (200, 0, 1900), (0, 0, 0), 0, (2, 10, 512));
        block.AddModel(2, (500, 0, 500), (0, 0, 0), 0);
        block.AddFlat(0, (700, -32, 700), 199, 10);
        return block.Build();
    }

    /// <summary>MAPS.BSA (see the type remarks), written by the MAPS.BSA parser tests' own fixture.</summary>
    public static byte[] Maps()
    {
        var regions = new Dictionary<int, IReadOnlyList<DaggerfallMapsFixture.Location>>
        {
            [0] =
            [
                DaggerfallMapsFixture.Make("Test Manor", Longitude(ManorPixel.X), Latitude(ManorPixel.Y), 8, 26052,
                    buildings: [new DaggerfallMapsFixture.Building(0x11, 5, 0), new DaggerfallMapsFixture.Building(0x0F, 2, 0)]),
                DaggerfallMapsFixture.Make("Test Ruin", Longitude(598), Latitude(387), 10, 100, false, 0, dungeon: [])
            ],
            [HoldRegion] =
            [
                DaggerfallMapsFixture.Make("Test Hold", Longitude(HoldPixel.X), Latitude(HoldPixel.Y), 7, 100,
                    dungeonType: 2, width: 2,
                    dungeon:
                    [
                        new DaggerfallMapsFixture.DungeonBlock(0, 0, 0, 0, true),
                        new DaggerfallMapsFixture.DungeonBlock(1, -1, 1, 1, false),
                        new DaggerfallMapsFixture.DungeonBlock(0, 1, 99, 0, false)
                    ]),
                DaggerfallMapsFixture.Make("Test City", Longitude(110), Latitude(160), 0, 200, width: 3, height: 2)
            ]
        };
        return DaggerfallMapsFixture.Archive(regions);
    }

    /// <summary>WOODS.WLD: the 144-byte header, the 500,000-entry offset table (zero) and the heightmap.</summary>
    public static byte[] Woods()
    {
        const int header = 144;
        const int pixels = 1000 * 500;
        var bytes = new byte[header + pixels * 4 + pixels];
        BinaryPrimitives.WriteUInt32LittleEndian(bytes, pixels * 4);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(4), 1000);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(8), 500);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(28), header + pixels * 4);
        var heights = header + pixels * 4;
        bytes[heights + ManorPixel.Y * 1000 + ManorPixel.X] = 200;
        bytes[heights + HoldPixel.Y * 1000 + HoldPixel.X] = 90;
        return bytes;
    }

    /// <summary>
    ///     A PAK overlay: a 500-row table of absolute row offsets, then per row (u16 count, u8 value) runs summing to 1,001,
    ///     every value <paramref name="fill" /> but the given pixels.
    /// </summary>
    public static byte[] Pak(byte fill, params (int X, int Y, byte Value)[] pixels)
    {
        using var stream = new MemoryStream();
        stream.Write(new byte[500 * 4]);
        var offsets = new int[500];
        for (var row = 0; row < 500; row++)
        {
            offsets[row] = (int)stream.Position;
            var x = 0;
            foreach (var pixel in pixels.Where(pixel => pixel.Y == row).OrderBy(static pixel => pixel.X))
            {
                Run(stream, pixel.X - x, fill);
                Run(stream, 1, pixel.Value);
                x = pixel.X + 1;
            }

            Run(stream, 1001 - x, fill);
        }

        var bytes = stream.ToArray();
        for (var row = 0; row < 500; row++)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(row * 4), (uint)offsets[row]);
        }

        return bytes;
    }

    private static void Run(MemoryStream stream, int count, byte value)
    {
        if (count <= 0)
        {
            return;
        }

        Span<byte> run = stackalloc byte[3];
        BinaryPrimitives.WriteUInt16LittleEndian(run, (ushort)count);
        run[2] = value;
        stream.Write(run);
    }

    /// <summary>The MAPTABLE longitude of a map pixel column's center: 128 x + 64.</summary>
    private static int Longitude(int x)
    {
        return x * 128 + 64;
    }

    /// <summary>The MAPTABLE latitude of a map pixel row's center, counted up from the bottom row: 128 (499 - y) + 64.</summary>
    private static int Latitude(int y)
    {
        return (499 - y) * 128 + 64;
    }

    /// <summary>A temporary install root, deleted on disposal.</summary>
    internal sealed class Install : IDisposable
    {
        /// <summary>Creates an empty directory under the temporary folder.</summary>
        public Install()
        {
            Root = Path.Combine(Path.GetTempPath(), "bmt-daggerfall-world-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Root);
        }

        /// <summary>The install root (holding ARENA2).</summary>
        public string Root { get; }

        /// <summary>The data directory.</summary>
        public string Arena2 => Path.Combine(Root, "ARENA2");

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
