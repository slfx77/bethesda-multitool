using System.Text;
using BethesdaMultitool.Core.Modeling;
using BethesdaMultitool.Core.Modeling.Scene.Redguard;
using BethesdaMultitool.Core.Modeling.Xngine;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Tests.Core.Modeling.Scene.Redguard;

/// <summary>
///     A synthetic Redguard install held in memory for the scene reader's acceptance tests: one map, its ROB (two
///     inline meshes, one empty placeholder and one unplaced segment), the placeholder's loose .3DC, a TEXTURE file, a
///     world palette, WORLD.INI and optionally a stored WLD. Every byte comes from the independent test writers
///     (<see cref="RedguardSceneTestData" />, <see cref="XnGineTestMeshBuilder" />, <see cref="Redguard3DcTestStackBuilder" />,
///     <see cref="XnGineTestTextureBuilder" />), never from a production writer.
/// </summary>
/// <remarks>
///     The map (<c>maps/TEST.RGM</c>): MPSO static 0 places WALL at world (10, 20, 30) with the identity matrix and
///     static 1 places WALL again at (40, 0, 50) with the quarter turn (world = (z, y, -x)); MPOB object 0 places DOOR.3D
///     at native (2560, -512, 5120) with a 512-unit yaw, object 1 is a point marker without a mesh, object 2 places ACTOR
///     (an empty ROB segment) at native (256, 0, 256); MPSF flat 0 shows TEXTURE.352 record 1 at world (100, -10, 200);
///     one MPSL light, two MPMK markers and a three-byte RAGR. WALL's plane is keyed TEXTURE.352 record 0, DOOR's the
///     solid palette entry (1, 5).
/// </remarks>
internal sealed class RedguardSceneTestInstall
{
    /// <summary>The map's virtual path.</summary>
    public const string MapPath = "maps/TEST.RGM";

    /// <summary>The ROB's virtual path.</summary>
    public const string RobPath = "3dart/TEST.ROB";

    /// <summary>The placeholder's loose file's virtual path.</summary>
    public const string ActorPath = "3dart/ACTOR.3DC";

    /// <summary>The TEXTURE file's virtual path.</summary>
    public const string TexturePath = "3dart/TEXTURE.352";

    /// <summary>The world palette's virtual path.</summary>
    public const string PalettePath = "3dart/test.COL";

    /// <summary>The terrain's virtual path.</summary>
    public const string TerrainPath = "maps/TEST.WLD";

    /// <summary>The registry's virtual path.</summary>
    public const string RegistryPath = "WORLD.INI";

    /// <summary>The registry that registers TEST.RGM with its palette and no terrain (an indoor world).</summary>
    public const string Registry = "[world]\nworld_map[1]=maps\\TEST.RGM\nworld_palette[1]=3dart\\test.COL\n";

    /// <summary>The registry that registers TEST.RGM with its palette and its terrain (an outdoor world).</summary>
    public const string RegistryWithTerrain = Registry + "world_world[1]=maps\\TEST.WLD\n";

    /// <summary>Every file of the install by virtual path.</summary>
    public Dictionary<string, byte[]> Files { get; } = new(StringComparer.Ordinal);

    /// <summary>The standard install (see the type remarks), registered with its WLD only when <paramref name="terrain" /> is set.</summary>
    /// <param name="terrain">Whether WORLD.INI registers the terrain and the WLD exists.</param>
    /// <returns>The install.</returns>
    public static RedguardSceneTestInstall Standard(bool terrain = false)
    {
        var install = new RedguardSceneTestInstall();
        install.Files[MapPath] = Map();
        install.Files[RobPath] = RedguardSceneTestData.Rob(("WALL", 0, Wall()), ("DOOR", 256, Door()),
            ("ACTOR", 512, []), ("UNUSED", 0, Door()));
        install.Files[ActorPath] = Actor();
        install.Files[TexturePath] = Texture();
        install.Files[PalettePath] = XnGineTestTextureBuilder.ColFile(
            XnGineTestTextureBuilder.Rgb768(static i => ((byte)i, (byte)(255 - i), 7)));
        install.Files[RegistryPath] = Encoding.ASCII.GetBytes(terrain ? RegistryWithTerrain : Registry);
        if (terrain)
        {
            install.Files[TerrainPath] = RedguardSceneTestData.Wld();
        }

        return install;
    }

    /// <summary>The standard map (see the type remarks).</summary>
    /// <returns>The RGM bytes.</returns>
    public static byte[] Map()
    {
        return RedguardSceneTestData.Rgm(
            ("MPSO", RedguardSceneTestData.Statics(
                new RedguardSceneTestData.StaticRow("WALL", (10, 20, 30), RedguardSceneTestData.IdentityMatrix),
                new RedguardSceneTestData.StaticRow("WALL", (40, 0, 50), RedguardSceneTestData.QuarterTurnMatrix))),
            ("MPOB", RedguardSceneTestData.Objects(
                new RedguardSceneTestData.ObjectRow(1, "DOORLOCK", "DOOR.3D", true, (2560, -512, 5120), (0, 512, 0)),
                new RedguardSceneTestData.ObjectRow(2, "ENTRY01", "", false, (512, 0, 512), (0, 0, 0)),
                new RedguardSceneTestData.ObjectRow(257, "TS_ACTOR", "ACTOR.", true, (256, 0, 256), (0, 0, 0)))),
            ("MPSF", RedguardSceneTestData.Flats(((100, -10, 200), 352, 1))),
            ("MPSL", RedguardSceneTestData.Lights((1, (5, -6, 7), 300))),
            ("MPMK", RedguardSceneTestData.Markers(((1, 2, 3), true), ((4, 5, 6), false))),
            ("RAGR", [1, 2, 3]));
    }

    /// <summary>WALL: a 256-unit square in the XZ plane, one plane keyed TEXTURE.352 record 0.</summary>
    /// <returns>The .3D record.</returns>
    public static byte[] Wall()
    {
        var mesh = new XnGineTestMeshBuilder("v2.7", 8) { HeaderPlus20 = 1714, Radius = 362 };
        mesh.AddPoint(0, 0, 0);
        mesh.AddPoint(256, 0, 0);
        mesh.AddPoint(256, 0, 256);
        mesh.AddPoint(0, 0, 256);
        mesh.AddPlane(XnGineTestTextureBuilder.Key(352, 0), [(0, 0, 0), (1, 1024, 0), (2, 1024, 1024), (3, 0, 1024)],
            (0, -256, 0));
        return mesh.Build();
    }

    /// <summary>DOOR: a triangle, its plane keyed the solid palette entry (1, 5).</summary>
    /// <returns>The .3D record.</returns>
    public static byte[] Door()
    {
        var mesh = new XnGineTestMeshBuilder("v2.7", 8) { HeaderPlus20 = 1714, Radius = 300 };
        mesh.AddPoint(0, 0, 0);
        mesh.AddPoint(0, -512, 0);
        mesh.AddPoint(256, 0, 0);
        mesh.AddPlane(XnGineTestTextureBuilder.Key(1, 5), [(0, 0, 0), (1, 0, 1024), (2, 1024, 0)], (0, 0, -256));
        return mesh.Build();
    }

    /// <summary>ACTOR.3DC: a narrow three-point stack with one later frame.</summary>
    /// <returns>The frame stack.</returns>
    public static byte[] Actor()
    {
        var stack = new Redguard3DcTestStackBuilder();
        stack.AddPoint(0, 0, 0);
        stack.AddPoint(256, 0, 0);
        stack.AddPoint(0, 0, 256);
        stack.AddPlane(XnGineTestTextureBuilder.Key(1, 3), [(0, 0, 0), (1, 64, 0), (2, 0, 64)]);
        stack.AddFrame([(0, 0, 0), (0, -64, 0), (0, 0, 0)]);
        return stack.Build();
    }

    /// <summary>TEXTURE.352: record 0 single-frame 4 x 2, record 1 single-frame 2 x 4.</summary>
    /// <returns>The TEXTURE file.</returns>
    public static byte[] Texture()
    {
        return XnGineTestTextureBuilder.TextureFile("Scene Set",
            new XnGineTestTextureBuilder.TextureRecord(4, 2, [[1, 2, 3, 4, 5, 6, 7, 8]]),
            new XnGineTestTextureBuilder.TextureRecord(2, 4, [[9, 10, 11, 12, 13, 14, 15, 16]])).Bytes;
    }

    /// <summary>
    ///     Reads the map through the production reader with Shared's own within-source resolver (every file is in one
    ///     in-memory source) unless <paramref name="resolver" /> is given, then validates the document's structure.
    /// </summary>
    /// <param name="purpose">The read purpose (inspection decodes no pixel).</param>
    /// <param name="codec">The pixel codec, or null for the production codec.</param>
    /// <param name="resolver">The companion resolver, or null for Shared's default.</param>
    /// <param name="options">The app options, or null.</param>
    /// <param name="detail">The native detail.</param>
    /// <param name="terrainLight">The world whose light shades the terrain (a world view's read), or null for none.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The read result.</returns>
    public ModelReadResult Read(ModelReadPurpose purpose = ModelReadPurpose.Inspection, IXnGineTextureCodec? codec = null,
        ModelCompanionResolver? resolver = null, IReadOnlyDictionary<string, string>? options = null,
        ModelNativeDetail detail = ModelNativeDetail.Metadata, RedguardSceneTerrainLight? terrainLight = null,
        CancellationToken cancellationToken = default)
    {
        var source = new InMemoryAssetSource("redguard-scene");
        foreach (var (path, bytes) in Files)
        {
            if (!string.Equals(path, MapPath, StringComparison.Ordinal))
            {
                source.Add(path, bytes);
            }
        }

        var map = Files[MapPath];
        var item = new ModelSourceItem(source, source.Add(MapPath, map));
        using var input = new MemoryStream(map, false);
        var cache = BethesdaModelRegistration.CreateCache();
        try
        {
            var context = new ModelReadContext(item, input, cache, detail, options, resolver, purpose);
            var result = new RedguardSceneModelReader(codec ?? XnGineTextureCodec.Instance, terrainLight).Read(item,
                context, cancellationToken);
            SceneValidation.ValidateStructure(result.Document, cancellationToken);
            return result;
        }
        finally
        {
            cache.DisposeAsync().AsTask().GetAwaiter().GetResult();
        }
    }
}
