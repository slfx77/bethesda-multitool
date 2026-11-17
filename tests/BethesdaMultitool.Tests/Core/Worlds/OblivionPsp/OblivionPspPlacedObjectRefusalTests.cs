using System.Globalization;
using System.Numerics;
using BethesdaMultitool.Core.Worlds.OblivionPsp;
using Slfx77.Multitool.Core.Localization;
using Xunit;
using static BethesdaMultitool.Tests.Core.Formats.Travels.OblivionPspFixtures;
using static BethesdaMultitool.Tests.Core.Worlds.OblivionPsp.OblivionPspPlacedObjectsTestData;

namespace BethesdaMultitool.Tests.Core.Worlds.OblivionPsp;

/// <summary>
///     The zone path's branches no other test reaches, through the world source only (members the tree had before the
///     clump read was split into a byte read and a placing step): a refused placement's stream and problem text (all
///     three refusals), a read placement's frame-chain problem, the model-unread line of the tally, the fog-volume count,
///     and a sky dome whose geometry carries 0x20, which the sky path draws unlit while a placement of the same clump is
///     lit. A control that must pass before and after that split.
/// </summary>
public sealed class OblivionPspPlacedObjectRefusalTests
{
    private const string Area = @"oblivion\design\work\studioprojects\zones\Test\Broken\";

    private static readonly byte[] ParamSfo = [0x00, 0x50, 0x53, 0x46];

    private static readonly byte[] NotAStream = [1, 2, 3, 4];

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>
    ///     A drawn entity whose RWS holds no CLUMP keeps the RWS's top level and the refusal's words; one whose CLUMP is
    ///     cut (40 bytes of the crate clump, whose root declares more) says the clump reader's reason and keeps no stream;
    ///     one whose RWS is four bytes says the stream reader's reason and keeps no stream; one whose clump holds an atomic
    ///     on a second root frame reads, places the other atomic and says the frame-chain problem; the whole-zone document
    ///     names all four in its one model-unread row by the placement's label, and counts the CFogEffect as a fog volume.
    ///     Catches: a refusal text changed or its stream dropped; the placing step's problem lost; the label or the
    ///     problem lost in the tally; the fog count lost.
    /// </summary>
    [Fact]
    public async Task RefusedModelsAndFogVolumes_AreReported()
    {
        var world = Guid.NewGuid();
        var empty = Guid.NewGuid();
        var cut = Guid.NewGuid();
        var crate = Guid.NewGuid();
        var bad = Guid.NewGuid();
        var split = Guid.NewGuid();
        OblivionPspPlacedObjectsTestData.Frame[] twoRoots =
        [
            new(Matrix4x4.Identity, -1),
            new(Matrix4x4.Identity, -1)
        ];
        var splitClump = Clump(twoRoots, [QuadGeometry(ClumpMaterial(0xFFFFFFFF, "crate"))],
        [
            new OblivionPspPlacedObjectsTestData.Atom(0, 0, [Plugin(0xA06, 1, 0)]),
            new OblivionPspPlacedObjectsTestData.Atom(1, 0, [Plugin(0xA06, 1, 0)])
        ]);
        var zone = Concat(
            Registry(("CZone", 1), ("CStaticObject", 4), ("CFogEffect", 1)),
            Resource(string.Empty, Guid.NewGuid(), "rwID_TEXDICTIONARY", Area + "x.txd",
                Dictionary(OblivionPspWorldTestData.Clut, "rock", "moss", "crate")),
            Resource(string.Empty, world, "rwID_WORLD", Area + @"Build Output\PSP\w.bsp", TexturedWorld()),
            Resource(string.Empty, empty, "rwID_RWS", Area + "empty.rws", Concat(GroupStart("E"), GroupEnd())),
            Resource(string.Empty, cut, "rwID_CLUMP", Area + "cut.dff", CrateClump()[..40]),
            Resource(string.Empty, crate, "rwID_CLUMP", Area + "crate.dff", CrateClump()),
            Resource(string.Empty, bad, "rwID_RWS", Area + "bad.rws", NotAStream),
            Resource(string.Empty, split, "rwID_CLUMP", Area + "split.dff", splitClump),
            Entity("CZone", Guid.NewGuid(), 0, Attach(world), Place(Placement(Vector3.Zero))),
            Entity("CStaticObject", Guid.NewGuid(), 0, Named("empty"), Attach(empty), Place(Placement(Vector3.Zero))),
            Entity("CStaticObject", Guid.NewGuid(), 0, Named("cut"), Attach(cut), Place(Placement(Vector3.Zero))),
            Entity("CFogEffect", Guid.NewGuid(), 0, Named("fog"), Attach(crate), Place(Placement(Vector3.Zero))),
            Entity("CStaticObject", Guid.NewGuid(), 0, Named("bad"), Attach(bad), Place(Placement(Vector3.Zero))),
            Entity("CStaticObject", Guid.NewGuid(), 0, Named("split"), Attach(split), Place(Placement(Vector3.Zero))));
        using var tree = Tree(zone);
        await using var source = OblivionPspWorldSource.Open(tree.Root);
        var catalog = await source.LoadCatalogAsync(Token);
        Assert.True(catalog.TryGetEntry(OblivionPspWorldIds.ZonePrefix + "broken", out var entry));

        var geometry = await source.LoadGeometryAsync(entry, Token);
        var model = await source.LoadModelAsync(entry.Id, Token);

        Assert.NotNull(geometry);
        Assert.NotNull(model);
        var placements = geometry.Objects.Placements;
        Assert.Equal(5, placements.Count);
        Assert.Equal("its RWS holds no CLUMP chunk (0x10), so the game attaches no model", placements[0].Problem);
        Assert.NotNull(placements[0].Stream);
        Assert.Null(placements[0].Clump);
        Assert.Equal("its CLUMP does not read: Expected exactly one complete CLUMP.", placements[1].Problem);
        Assert.Null(placements[1].Stream);
        Assert.Null(placements[1].Clump);
        Assert.Empty(placements[1].Atomics);
        Assert.Null(placements[2].Problem);
        Assert.Equal("its RWS does not read: The RWS payload's top-level chunk at 0 does not fit its 4 bytes.",
            placements[3].Problem);
        Assert.Null(placements[3].Stream);
        Assert.Null(placements[3].Clump);
        Assert.Equal("an atomic's frame chain does not reach the clump's root frame 0; that atomic is not placed",
            placements[4].Problem);
        Assert.NotNull(placements[4].Clump);
        Assert.Single(placements[4].Atomics);
        var strings = SharedStrings.Create(CultureInfo.InvariantCulture);
        var unread = Assert.Single(model.Diagnostics,
            static diagnostic => diagnostic.Code == OblivionPspPlacedObjectModel.ModelUnreadCode);
        Assert.Equal("4 placed model(s) are not drawn: CStaticObject 'empty' 1: its RWS holds no CLUMP chunk (0x10), " +
                     "so the game attaches no model; CStaticObject 'cut' 2: its CLUMP does not read: Expected exactly " +
                     "one complete CLUMP.; CStaticObject 'bad' 4: its RWS does not read: The RWS payload's top-level " +
                     "chunk at 0 does not fit its 4 bytes.; CStaticObject 'split' 5: an atomic's frame chain does not " +
                     "reach the clump's root frame 0; that atomic is not placed", unread.Message.Resolve(strings));
        var fog = Assert.Single(model.Diagnostics,
            static diagnostic => diagnostic.Code == OblivionPspPlacedObjectModel.FogVolumeCode);
        Assert.StartsWith("1 CFogEffect / CFogEffectGround placement(s)", fog.Message.Resolve(strings),
            StringComparison.Ordinal);
    }

    /// <summary>
    ///     The lamp clump (geometry 0x20) in a zone with an atomics-only ambient and directional light: placed by a
    ///     CStaticObject it is lit (the zone's atomic lights reach it); attached by a CSkyDome it is unlit, as the sky path
    ///     draws a dome. Catches: the zone's lights handed to a sky dome's atomics; no lights handed to a placement's.
    /// </summary>
    [Fact]
    public async Task LitSkyDome_IsDrawnUnlit()
    {
        var world = Guid.NewGuid();
        var lamp = Guid.NewGuid();
        byte[] ambient = [LampAmbient, LampAmbient, LampAmbient, 255];
        byte[] white = [255, 255, 255, 255];
        var zone = Concat(
            Registry(("CZone", 1), ("CColorLight", 2), ("CStaticObject", 1), ("CSkyDome", 1)),
            Resource(string.Empty, Guid.NewGuid(), "rwID_TEXDICTIONARY", Area + "x.txd",
                Dictionary(OblivionPspWorldTestData.Clut, "rock", "moss", "crate")),
            Resource(string.Empty, world, "rwID_WORLD", Area + @"Build Output\PSP\w.bsp", TexturedWorld()),
            Resource(string.Empty, lamp, "rwID_CLUMP", Area + "lamp.dff", LampClump()),
            Entity("CZone", Guid.NewGuid(), 0, Attach(world), Place(Placement(Vector3.Zero))),
            OblivionPspWorldMaterialsTestData.Light(new Vector3(0, 10, 0), ambient, (0u, U32(2)), (3u, U32(1))),
            OblivionPspWorldMaterialsTestData.Light(new Vector3(0, 10, 0), white, (0u, U32(1)), (3u, U32(1))),
            Entity("CStaticObject", Guid.NewGuid(), 0, Named("lamp"), Attach(lamp), Place(Placement(Vector3.Zero))),
            Entity("CSkyDome", Guid.NewGuid(), 0, Attach(lamp), Place(Placement(Vector3.Zero))));
        using var tree = Tree(zone);
        await using var source = OblivionPspWorldSource.Open(tree.Root);
        var catalog = await source.LoadCatalogAsync(Token);
        Assert.True(catalog.TryGetEntry(OblivionPspWorldIds.ZonePrefix + "broken", out var entry));

        var geometry = await source.LoadGeometryAsync(entry, Token);

        Assert.NotNull(geometry);
        var placed = Assert.Single(Assert.Single(geometry.Objects.Placements).Atomics);
        var dome = Assert.Single(Assert.Single(geometry.Objects.SkyDomes).Atomics);
        Assert.True(placed.Lighting.IsLit);
        Assert.False(dome.Lighting.IsLit);
    }

    /// <summary>Writes a tree holding a pack of the one zone "Broken" (the caller disposes it).</summary>
    private static OblivionPspWorldTestData.Install Tree(byte[] zone)
    {
        var tree = new OblivionPspWorldTestData.Install();
        tree.Write("PSP_GAME/PARAM.SFO", ParamSfo);
        tree.Write("PSP_GAME/USRDIR/GR.ARC", Pack(("Broken", zone)));
        return tree;
    }
}
