using System.Buffers.Binary;
using System.Text;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using BethesdaMultitool.Tests.Core.Formats.BrotherhoodOfSteel;
using BethesdaMultitool.Tests.Core.Modeling.Scene.BrotherhoodOfSteel;
using Fixture = BethesdaMultitool.Tests.Core.Modeling.Scene.BrotherhoodOfSteel.BosLevelSceneFixture;

namespace BethesdaMultitool.Tests.Core.Worlds.BrotherhoodOfSteel;

/// <summary>
///     A synthetic Brotherhood of Steel PS2 tree for the world adapter, on disk as a loose tree or as an ISO 9660 image, built
///     from the S1, S4 and S7 fixtures (<see cref="BosLevelFixture" />, <see cref="BosLevelSceneFixture" />,
///     <see cref="BosLevelSceneGroundFixture" />, <see cref="BosClumpFixture" />) and the string-database writer here; no
///     production writer produces any byte of it.
/// </summary>
/// <remarks>
///     <para>
///         Files: <c>SYSTEM.CNF</c>; <c>DATA/ALL.DDF</c>, a master table with two level records (no level directory holds
///         it); <c>DATA/C1/TST</c>, the S4 level with the S7 ground (<see cref="BosLevelSceneGroundFixture.World" />: at
///         (106, 41) the floor search stands on record 1's 25 and the point query on record 0's 13) and an automap
///         (<see cref="World" />), <see cref="Placements" /> and <c>TST.SDB</c> naming the level
///         record <c>TEST_1a</c> (beside a display string filed under another key); <c>DATA/C3/NOW</c>, a level whose
///         record names a world its clump does not hold, as the Xbox disc's LAB_2b, its database naming it
///         <see cref="NoWorldLongName" />; <c>DATA/T/BAD/BAD.DDF</c>, a file in a level directory holding no level record.
///     </para>
///     <para>
///         <see cref="Placements" />: 0 <c>Player1</c> at (10, 20, 30), angle 1024, <c>team=1</c> (the first Player1, no
///         default); 1 <c>charAmbient_Light</c> (a color, not a position); 2 <c>Player1</c> at (106, 41, 3), angle 16384,
///         <c>from=OTHER_1</c>, <c>default=1</c> (the default start); 3 <c>waypoint</c> at (206, 55, 16).
///     </para>
///     <para>
///         Automap (<see cref="AutomapIndices" />, <see cref="AutomapClut" />): a direct PS2 automap of
///         <see cref="AutomapWidth" /> x <see cref="AutomapHeight" /> texels (<see cref="BosAutomapFixture.Direct" />),
///         appended to the world 16-byte aligned with header <c>+0x6C</c> pointing at it. Stored row v holds index
///         1 + v mod 14 in its first 30 columns and index 0 (transparent) in the last 10, so the north edge (stored row 29)
///         shows index 2 and the south edge (row 0) index 1. The elements' union with the origin centers it at
///         (77.1, 160.2): the default start (106, 41) falls on column 23, stored row 0 (index 1, drawn), the first Player1
///         (10, 20) on column 11, row -2 (outside).
///     </para>
/// </remarks>
internal static class BosLevelWorldTestData
{
    /// <summary>The level with a scene.</summary>
    public const string LevelId = "bos/level/data/c1/tst";

    /// <summary>The level whose clump holds no world.</summary>
    public const string NoWorldId = "bos/level/data/c3/now";

    /// <summary>The level directory whose file holds no level record.</summary>
    public const string NotALevelId = "bos/level/data/t/bad";

    /// <summary>The no-world level's long name.</summary>
    public const string NoWorldLongName = "NOWORLD_1";

    /// <summary>The TST automap's width in texels.</summary>
    public const int AutomapWidth = 40;

    /// <summary>The TST automap's height in texels.</summary>
    public const int AutomapHeight = 30;

    /// <summary>The level's placement list (see the type remarks).</summary>
    public static IReadOnlyList<Fixture.Placement> Placements { get; } =
    [
        new("Player1", 1024, 10f, 20f, 30f, ["team=1"]),
        new("charAmbient_Light", 0, 0.5f, 0.25f, 0.125f, []),
        new("Player1", 16384, 106f, 41f, 3f, ["from=OTHER_1", "default=1"]),
        new("waypoint", 0, 206f, 55f, 16f, [])
    ];

    /// <summary>The tree (see the type remarks), path to bytes.</summary>
    /// <returns>The files.</returns>
    public static Dictionary<string, byte[]> Files()
    {
        var (pack, _) = BosWorldTextureFixture.Pack(Fixture.Chunk());
        var noWorldKey = BosNameHash.Compute(NoWorldLongName);
        return new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase)
        {
            ["SYSTEM.CNF"] = Encoding.ASCII.GetBytes("BOOT2 = cdrom0:\\SLUS_205.39;1\n"),
            ["DATA/ALL.DDF"] = Fixture.DataFile(2),
            [Fixture.DataFilePath] = Fixture.DataFile(),
            ["DATA/C1/TST/TST.SDB"] = StringDatabase(
                (BosNameHash.Compute("someone_else"), "A display string"), (Fixture.LevelKey, Fixture.LongName)),
            [Fixture.LevelClumpPath] = BosClumpFixture.Build(256,
            [
                new BosClumpFixture.Entry(BosLevelFixture.WorldTag, World()),
                new BosClumpFixture.Entry(BosLevelFixture.PlacementTag, Fixture.PlacementList(Placements)),
                new BosClumpFixture.Entry(BosLevelFixture.ScriptTag, [9, 10, 11, 12]),
                new BosClumpFixture.Entry(BosLevelFixture.VoiceTag, [13, 14]),
                new BosClumpFixture.Entry(BosLevelFixture.WaterTag, Fixture.WaterTexture())
            ], "c1/TST/TST.clp"),
            [Fixture.TextureClumpPath] = BosClumpFixture.Build(4096,
            [
                new BosClumpFixture.Entry(BosAssetHash.Compute("test_1a.hsh"), [1, 0, 0, 0]),
                new BosClumpFixture.Entry(BosAssetHash.Compute("test_1a.tex"), pack),
                new BosClumpFixture.Entry(BosAssetHash.Compute("test_1a.vat"), new byte[16])
            ], "test_1a.vat\0ets/levels/TEST_1a/TEST_1a.vat"),
            ["DATA/C3/NOW/NOW.DDF"] = BosLevelFixture.DataFile(
                BosLevelFixture.Record(BosLevelFixture.LevelRecord(noWorldKey, []))),
            ["DATA/C3/NOW/NOW.SDB"] = StringDatabase((noWorldKey, NoWorldLongName)),
            ["DATA/C3/NOW/NOW.CLP"] = BosClumpFixture.Build(256,
            [
                new BosClumpFixture.Entry(BosLevelFixture.PlacementTag, Fixture.PlacementList(Placements)),
                new BosClumpFixture.Entry(BosLevelFixture.WaterTag, Fixture.WaterTexture())
            ], "c3/NOW/NOW.clp"),
            ["DATA/T/BAD/BAD.DDF"] = BosLevelFixture.DataFile(
                BosLevelFixture.Record(BosLevelFixture.Plain(3, BosNameHash.Compute("bad_item"), 24)))
        };
    }

    /// <summary>
    ///     TST's world section: the S7 ground fixture's (<see cref="BosLevelSceneGroundFixture.World" />) with the automap
    ///     appended at the next 16-byte boundary and header <c>+0x6C</c> pointing at it (see the type remarks).
    /// </summary>
    /// <returns>The section bytes.</returns>
    public static byte[] World()
    {
        var section = BosLevelSceneGroundFixture.World().Section;
        var automap = BosAutomapFixture.Direct(AutomapWidth, AutomapHeight, AutomapIndices(), AutomapClut());
        var at = (section.Length + 15) / 16 * 16;
        var world = new byte[at + automap.Length];
        section.CopyTo(world, 0);
        automap.CopyTo(world, at);
        BinaryPrimitives.WriteInt32LittleEndian(world.AsSpan(0x6C), at);
        return world;
    }

    /// <summary>The automap's indices, stored row 0 first: 1 + v mod 14 in columns 0 to 29, 0 in 30 to 39.</summary>
    /// <returns>The row-major indices.</returns>
    public static byte[] AutomapIndices()
    {
        var indices = new byte[AutomapWidth * AutomapHeight];
        for (var v = 0; v < AutomapHeight; v++)
        {
            for (var u = 0; u < 30; u++)
            {
                indices[v * AutomapWidth + u] = (byte)(1 + v % 14);
            }
        }

        return indices;
    }

    /// <summary>
    ///     The automap's CLUT: entry i is (10 i, 200 - 10 i, 7 i) with GS alpha 0 for entry 0, 1 for entry 15 (never
    ///     drawn) and 0x40 for the rest.
    /// </summary>
    /// <returns>The 16 entries, <c>R | G &lt;&lt; 8 | B &lt;&lt; 16 | A &lt;&lt; 24</c>.</returns>
    public static uint[] AutomapClut()
    {
        var clut = new uint[16];
        for (var i = 0; i < 16; i++)
        {
            var alpha = i switch
            {
                0 => 0,
                15 => 1,
                _ => 0x40
            };
            clut[i] = (uint)((10 * i) | ((200 - 10 * i) << 8) | ((7 * i) << 16) | (alpha << 24));
        }

        return clut;
    }

    /// <summary>Writes the tree as a loose directory.</summary>
    /// <returns>The install, which the caller disposes.</returns>
    public static Install CreateTree()
    {
        var install = new Install();
        foreach (var (path, bytes) in Files())
        {
            install.Write(path, bytes);
        }

        return install;
    }

    /// <summary>Writes the tree as an ISO 9660 image, <c>disc.iso</c>, in an otherwise empty directory.</summary>
    /// <returns>The install, whose <see cref="Install.Image" /> is the image; the caller disposes it.</returns>
    public static Install CreateDisc()
    {
        var install = new Install();
        install.Write("disc.iso", BosLevelSceneDiscFixture.Build(Files()));
        return install;
    }

    /// <summary>
    ///     A string database (BosStringDatabase's layout): magic 1499, the table offset, the count, the UTF-16LE strings from
    ///     +12 each with a NUL, then one 8-byte slot (hash, offset) per string and one empty slot.
    /// </summary>
    /// <param name="entries">The keys and strings.</param>
    /// <returns>The bytes.</returns>
    public static byte[] StringDatabase(params (uint Hash, string Value)[] entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        var body = new List<byte>(new byte[BosStringDatabase.HeaderLength]);
        var offsets = new int[entries.Length];
        for (var i = 0; i < entries.Length; i++)
        {
            offsets[i] = body.Count;
            body.AddRange(Encoding.Unicode.GetBytes(entries[i].Value));
            body.Add(0);
            body.Add(0);
        }

        var table = body.Count;
        var slots = new byte[(entries.Length + 1) * BosStringDatabase.SlotLength];
        for (var i = 0; i < entries.Length; i++)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(slots.AsSpan(i * BosStringDatabase.SlotLength), entries[i].Hash);
            BinaryPrimitives.WriteUInt32LittleEndian(slots.AsSpan(i * BosStringDatabase.SlotLength + 4),
                (uint)offsets[i]);
        }

        body.AddRange(slots);
        var bytes = body.ToArray();
        BinaryPrimitives.WriteUInt32LittleEndian(bytes, BosStringDatabase.Magic);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(4), (uint)table);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(8), (uint)entries.Length);
        return bytes;
    }

    /// <summary>A temporary directory holding a tree or an image, deleted on disposal.</summary>
    internal sealed class Install : IDisposable
    {
        /// <summary>Creates an empty directory under the temporary folder.</summary>
        public Install()
        {
            Root = Path.Combine(Path.GetTempPath(), "bmt-bos-world-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Root);
        }

        /// <summary>The directory.</summary>
        public string Root { get; }

        /// <summary>The ISO image written by <see cref="CreateDisc" />.</summary>
        public string Image => Path.Combine(Root, "disc.iso");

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
