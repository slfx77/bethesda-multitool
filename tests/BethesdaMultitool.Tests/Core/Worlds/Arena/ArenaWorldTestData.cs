using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Modeling.Scene.Arena;
using BethesdaMultitool.Core.Worlds.Arena;
using BethesdaMultitool.Tests.Core.Formats.Arena.Generation;
using BethesdaMultitool.Tests.Core.Modeling.Scene.Arena;

namespace BethesdaMultitool.Tests.Core.Worlds.Arena;

/// <summary>
///     Synthetic Arena data for the world adapter: a temporary data directory holding loose maps, a GLOBAL.BSA, PAL.COL and a
///     CITYDATA.00 (and no executable, so the city generator is unavailable), and in-memory levels for the map, scene and
///     collision builders. Maps, the .INF, images, the palette and the archive come from the scene readers' fixtures
///     (<see cref="ArenaSceneTestData" />), CITYDATA.00 from the generator's (<see cref="ArenaSyntheticExecutable" />).
/// </summary>
internal static class ArenaWorldTestData
{
    /// <summary>START.MIF's start point: native x 192 (column 1), z 320 (row 2), on a 4 x 3 map.</summary>
    public const ushort StartX = 192;

    /// <summary>START.MIF's start point's native z.</summary>
    public const ushort StartZ = 320;

    /// <summary>
    ///     Writes the synthetic install. Loose: START.MIF (4 x 3, one interior level naming TEST.INF, a wall at column 0
    ///     row 0, a start point at native (192, 320)), 12345678.MIF (two levels "Upper" and "Lower", starting level 1),
    ///     MAGE1.MIF (one level, shadowing the archived MAGE1.MIF of two levels), PAL.COL and CITYDATA.00 (province 0 local 9
    ///     "Abcdef", province 8 local 0 "Hub"). GLOBAL.BSA: TEST.INF enciphered, FLOOR.IMG, WALL.IMG, UP.IMG, the archived
    ///     MAGE1.MIF, BSBD01A.MIF (no INFO), ODD.MIF (not a map) and WILD001.RMD (raw, a wall at index 5).
    /// </summary>
    /// <param name="reverseWriteOrder">Writes the files, and lays out the archive, in the reverse order.</param>
    /// <returns>The install, which the caller disposes.</returns>
    public static Install CreateInstall(bool reverseWriteOrder = false)
    {
        var install = new Install();
        var loose = new List<(string Name, byte[] Bytes)>
        {
            ("START.MIF", StartMif()),
            ("12345678.MIF", NumericMif()),
            ("MAGE1.MIF", Mage(levels: 1)),
            ("PAL.COL", ArenaSceneTestData.PalCol()),
            ("CITYDATA.00", ArenaSyntheticExecutable.CreateCityData())
        };
        var archived = new List<(string Name, byte[] Payload)>
        {
            (ArenaSceneTestData.InfName, ArenaSceneTestData.EncipheredInf()),
            ("FLOOR.IMG", ArenaSceneTestData.Wall(1)),
            ("WALL.IMG", ArenaSceneTestData.Wall(70)),
            ("UP.IMG", ArenaSceneTestData.Wall(140)),
            ("MAGE1.MIF", Mage(levels: 2)),
            ("BSBD01A.MIF", Block()),
            ("ODD.MIF", "NOT A MAP AT ALL, JUST BYTES"u8.ToArray()),
            ("WILD001.RMD", ArenaSceneTestData.RawRmd(5))
        };
        if (reverseWriteOrder)
        {
            loose.Reverse();
            archived.Reverse();
        }

        foreach (var (name, bytes) in loose)
        {
            install.Write(name, bytes);
        }

        install.Write(ArenaLevelLibrary.GlobalArchiveName, ArenaSceneTestData.GlobalBsa([.. archived]));
        return install;
    }

    /// <summary>START.MIF (see <see cref="CreateInstall" />).</summary>
    public static byte[] StartMif()
    {
        var map = new ArenaSceneTestData.Map(4, 3);
        map.StartPoints.Add((StartX, StartZ));
        map.AddLevel().SetMap1Voxel(0, 0, 0x0202);
        return map.Build();
    }

    /// <summary>12345678.MIF: two interior levels of 3 x 3, "Upper" and "Lower", entered on level 1.</summary>
    public static byte[] NumericMif()
    {
        var map = new ArenaSceneTestData.Map(3, 3) { StartingLevel = 1 };
        map.AddLevel().Name = "Upper";
        map.AddLevel().Name = "Lower";
        return map.Build();
    }

    /// <summary>A 2 x 2 interior map of one or two levels.</summary>
    public static byte[] Mage(int levels)
    {
        var map = new ArenaSceneTestData.Map(2, 2);
        for (var index = 0; index < levels; index++)
        {
            map.AddLevel().SetMap1Voxel(0, 0, 0x0202);
        }

        return map.Build();
    }

    /// <summary>BSBD01A.MIF: a 2 x 2 city block, no INFO chunk.</summary>
    public static byte[] Block()
    {
        var map = new ArenaSceneTestData.Map(2, 2);
        map.AddLevel(info: null).SetMap1Voxel(1, 1, 0x0202);
        return map.Build();
    }

    /// <summary>The voxel-texture index of the fixture .INF: FLOOR slot 0, WALL slot 1, *LEVELUP UP slot 2.</summary>
    public static (ArenaInfFile Inf, ArenaInfVoxelTextures Textures) TestInf()
    {
        var inf = ArenaInfFile.ParseText(ArenaSceneTestData.InfText, ArenaSceneTestData.InfName);
        return (inf, ArenaInfVoxelTextures.FromInf(inf));
    }

    /// <summary>An in-memory level for the builders, with no map behind it unless one is given.</summary>
    /// <param name="planes">The planes.</param>
    /// <param name="kind">The world kind.</param>
    /// <param name="document">The document, or a map level of TEST.MIF.</param>
    /// <param name="mifLevel">The parsed map level for locks, triggers and targets, or null.</param>
    /// <param name="starts">The start points, or none.</param>
    /// <param name="withInf">Whether the level resolves the fixture .INF (else none, as for a missing one).</param>
    /// <returns>The level.</returns>
    public static ArenaWorldLevel Level(ArenaLevelPlanes planes, ArenaMapKind kind = ArenaMapKind.Interior,
        ArenaWorldDocument? document = null, ArenaMifLevel? mifLevel = null,
        IReadOnlyList<ArenaMifStartPoint>? starts = null, bool withInf = true)
    {
        var (inf, textures) = TestInf();
        return new ArenaWorldLevel(document ?? ArenaWorldDocument.ForMifLevel("TEST.MIF", 0, "TEST"), planes, kind,
            ArenaSceneTestData.InfName, withInf ? inf : null, withInf ? textures : null,
            withInf ? null : "the install has no TEST.INF", mifLevel, starts ?? Array.Empty<ArenaMifStartPoint>(),
            Array.Empty<ArenaWorldCityDoor>());
    }

    /// <summary>Planes of a width and depth with every plane present and zero.</summary>
    public static ArenaLevelPlanes Planes(int width, int depth)
    {
        return new ArenaLevelPlanes(width, depth, new ushort[width * depth], new ushort[width * depth],
            new ushort[width * depth]);
    }

    /// <summary>Sets one word of a row-major plane.</summary>
    public static void Set(ushort[] plane, int width, int column, int row, ushort value)
    {
        plane[column + row * width] = value;
    }

    /// <summary>A temporary Arena data directory, deleted on disposal.</summary>
    internal sealed class Install : IDisposable
    {
        /// <summary>Creates an empty directory under the temporary folder.</summary>
        public Install()
        {
            Root = Path.Combine(Path.GetTempPath(), "bmt-arena-world-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Root);
        }

        /// <summary>The directory.</summary>
        public string Root { get; }

        /// <summary>Writes one file.</summary>
        public void Write(string name, byte[] bytes)
        {
            File.WriteAllBytes(Path.Combine(Root, name), bytes);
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
