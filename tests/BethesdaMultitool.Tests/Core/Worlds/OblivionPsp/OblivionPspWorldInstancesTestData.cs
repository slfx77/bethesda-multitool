using System.Numerics;
using static BethesdaMultitool.Tests.Core.Formats.Travels.OblivionPspFixtures;
using static BethesdaMultitool.Tests.Core.Worlds.OblivionPsp.OblivionPspPlacedObjectsTestData;

namespace BethesdaMultitool.Tests.Core.Worlds.OblivionPsp;

/// <summary>
///     Synthetic Oblivion PSP zones for the split scene and the top view (psp-map-and-picking), written from the public
///     RenderWare 3.7 layouts with the placed-object fixtures' writers (<see cref="OblivionPspPlacedObjectsTestData" />); no
///     production writer involved. Every zone draws the fixtures' textured world (x 0 to 8, z 0 to 4: a ground quad at y 0
///     over x 0 to 4, a raised quad at y 2 over x 4 to 8).
/// </summary>
/// <remarks>
///     <para>
///         <c>Twins</c>: the lit lamp twice (design review S-3): entities 0 <c>CZone</c>, 1 <c>CPlayerSpawner</c> "1", 2 an
///         atomics-only ambient light, 3 an atomics-only white directional light (its "to light" vector (0, 0, -1)), 4
///         <c>CStaticObject</c> "lamp" at <see cref="OblivionPspPlacedObjectsTestData.LampPlacement" /> (its +Y normals
///         turned to world -Z: lit by the light), 5 <c>CStaticObject</c> "turned" at <see cref="TurnedLampPlacement" />
///         (normals left +Y, at right angles to the light: ambient only).
///     </para>
///     <para>
///         <c>Dome</c>: entities 0 <c>CZone</c>, 1 <c>CPlayerSpawner</c> "1", 2 <c>CSceneObject</c> "clouds" (the
///         <see cref="SkyGuid" /> clump, its material naming <see cref="SkyTexture" />) at <see cref="CloudPlacement" />,
///         high above the world, enclosing none of its box; 3 <c>CSceneObject</c> "huge" (the crate) at
///         <see cref="HugePlacement" />, scaled 100 about the world's middle so its sphere holds the whole box; 4
///         <c>CStaticObject</c> "small" (the crate) at the identity.
///     </para>
///     <para>
///         <c>Shelf</c>: entities 0 <c>CZone</c>, 1 <c>CPlayerSpawner</c> "1", 2 <c>CStaticObject</c> "shelf" (the crate at
///         (1, 1, 1): its quad over x 2 to 3, z 1 to 2 at y 1), 3 <c>CContainerBehaviour</c> "stash" (the crate hidden at load
///         at (1, 1, 2.5): x 2 to 3, z 2.5 to 3.5), 4 <c>CSceneObject</c> "clouds" (the sky clump scaled 10 at (-1, 5, -1):
///         x -1 to 9, z -1 to 9 at y 5, covering the world), 5 <c>CStaticObject</c> "flip" (the crate turned upside down
///         at (0, 0.5, 3.5): x 1 to 2, z 2.5 to 3.5 at y 0.5, its front facing down; the crate is CULLNONE, 0xA06 (1, 0)).
///     </para>
/// </remarks>
internal static class OblivionPspWorldInstancesTestData
{
    /// <summary>The sky clump resource (zones Dome and Shelf).</summary>
    public static readonly Guid SkyModelGuid = new("50000000-0000-0000-0000-000000000011");

    /// <summary>The sky clump material's texture name: it contains "sky" (in another case).</summary>
    public const string SkyTexture = "Clouds_SKYlayer";

    /// <summary>The turned lamp's placement: the identity rotation at (6, 1, 2), its normals +Y.</summary>
    public static Matrix4x4 TurnedLampPlacement { get; } = Matrix4x4.CreateTranslation(6, 1, 2);

    /// <summary>The clouds' placement in Dome: the identity rotation at (2, 40, 1), far above the world's top (y 2).</summary>
    public static Matrix4x4 CloudPlacement { get; } = Matrix4x4.CreateTranslation(2, 40, 1);

    /// <summary>
    ///     The huge crate's placement in Dome: scaled 100, so its sphere (the quad's (0.5, 0, 0.5) radius 0.75 under the
    ///     atomic's (1, 0, 0)) is centered at (1.5, 0, 0.5) x 100 + (-146, 1, -48) = (4, 1, 2), radius 75.
    /// </summary>
    public static Matrix4x4 HugePlacement { get; } = new(
        100, 0, 0, 0,
        0, 100, 0, 0,
        0, 0, 100, 0,
        -146, 1, -48, 1);

    /// <summary>The Shelf clouds' placement: scaled 10 at (-1, 5, -1).</summary>
    public static Matrix4x4 ShelfCloudPlacement { get; } = new(
        10, 0, 0, 0,
        0, 10, 0, 0,
        0, 0, 10, 0,
        -1, 5, -1, 1);

    /// <summary>The flipped crate's placement: a half turn about X (right +X, up -Y, at -Z) at (0, 0.5, 3.5).</summary>
    public static Matrix4x4 FlipPlacement { get; } = new(
        1, 0, 0, 0,
        0, -1, 0, 0,
        0, 0, -1, 0,
        0, 0.5f, 3.5f, 1);

    /// <summary>The sky clump: one quad on frame 1 under an identity root, in place (0xA06 (0, 0)), material <see cref="SkyTexture" />.</summary>
    public static byte[] SkyModelClump()
    {
        Frame[] frames = [new(Matrix4x4.Identity, -1), new(Matrix4x4.Identity, 0)];
        var geometry = QuadGeometry(ClumpMaterial(0xFFFFFFFF, SkyTexture));
        return Clump(frames, [geometry], [new Atom(1, 0, [Plugin(0xA06, 0, 0)])]);
    }

    /// <summary>Writes the install of the zones Twins, Dome and Shelf.</summary>
    /// <returns>The install, which the caller disposes.</returns>
    public static OblivionPspWorldTestData.Install CreateInstall()
    {
        var install = new OblivionPspWorldTestData.Install();
        install.Write("PSP_GAME/PARAM.SFO", [0x00, 0x50, 0x53, 0x46]);
        WritePack(install, shelfDictionaryColor: OblivionPspWorldTestData.Clut);
        return install;
    }

    /// <summary>
    ///     Rewrites the install's pack, the Shelf zone's dictionary in another color (so its entry's bytes change after a
    ///     catalog read them).
    /// </summary>
    /// <param name="install">The install.</param>
    /// <param name="shelfDictionaryColor">The Shelf dictionary's CLUT color.</param>
    public static void WritePack(OblivionPspWorldTestData.Install install, uint shelfDictionaryColor)
    {
        ArgumentNullException.ThrowIfNull(install);
        install.Write("PSP_GAME/USRDIR/GR.ARC",
            Pack(("Twins", Twins()), ("Dome", Dome()), ("Shelf", Shelf(shelfDictionaryColor))));
    }

    private static byte[] Twins()
    {
        const string area = @"oblivion\design\work\studioprojects\zones\Test\Twins\";
        var world = new Guid("50000000-0000-0000-0000-0000000000F4");
        byte[] ambient = [LampAmbient, LampAmbient, LampAmbient, 255];
        byte[] white = [255, 255, 255, 255];
        (string Class, byte[] Entity)[] entities =
        [
            ("CZone", Entity("CZone", Guid.NewGuid(), 0, Attach(world), Place(Placement(Vector3.Zero)))),
            ("CPlayerSpawner", Entity("CPlayerSpawner", Guid.NewGuid(), 0, Named("1"),
                Place(Placement(new Vector3(2, 0, 2))))),
            ("CColorLight", OblivionPspWorldMaterialsTestData.Light(new Vector3(0, 10, 0), ambient, (0u, U32(2)),
                (3u, U32(1)))),
            ("CColorLight", OblivionPspWorldMaterialsTestData.Light(new Vector3(0, 10, 0), white, (0u, U32(1)),
                (3u, U32(1)))),
            ("CStaticObject", Entity("CStaticObject", Guid.NewGuid(), 0, Named("lamp"), Attach(LampGuid),
                PlaceHidden(LampPlacement, 0))),
            ("CStaticObject", Entity("CStaticObject", Guid.NewGuid(), 0, Named("turned"), Attach(LampGuid),
                PlaceHidden(TurnedLampPlacement, 0)))
        ];
        return Zone(area, world, entities, Dictionary(OblivionPspWorldTestData.Clut, "crate"),
            Resource(string.Empty, LampGuid, "rwID_CLUMP", area + "lamp.dff", LampClump()));
    }

    private static byte[] Dome()
    {
        const string area = @"oblivion\design\work\studioprojects\zones\Test\Dome\";
        var world = new Guid("50000000-0000-0000-0000-0000000000F5");
        (string Class, byte[] Entity)[] entities =
        [
            ("CZone", Entity("CZone", Guid.NewGuid(), 0, Attach(world), Place(Placement(Vector3.Zero)))),
            ("CPlayerSpawner", Entity("CPlayerSpawner", Guid.NewGuid(), 0, Named("1"),
                Place(Placement(new Vector3(2, 0, 2))))),
            ("CSceneObject", Entity("CSceneObject", Guid.NewGuid(), 0, Named("clouds"), Attach(SkyModelGuid),
                PlaceHidden(CloudPlacement, 0), Section("CSceneObject", (0u, U32(1))))),
            ("CSceneObject", Entity("CSceneObject", Guid.NewGuid(), 0, Named("huge"), Attach(CrateGuid),
                PlaceHidden(HugePlacement, 0), Section("CSceneObject", (0u, U32(1))))),
            ("CStaticObject", Entity("CStaticObject", Guid.NewGuid(), 0, Named("small"), Attach(CrateGuid),
                PlaceHidden(Matrix4x4.Identity, 0)))
        ];
        return Zone(area, world, entities, Dictionary(OblivionPspWorldTestData.Clut, "crate"),
            Resource(string.Empty, CrateGuid, "rwID_CLUMP", area + "crate.dff", CrateClump()),
            Resource(string.Empty, SkyModelGuid, "rwID_CLUMP", area + "clouds.dff", SkyModelClump()));
    }

    private static byte[] Shelf(uint dictionaryColor)
    {
        const string area = @"oblivion\design\work\studioprojects\zones\Test\Shelf\";
        var world = new Guid("50000000-0000-0000-0000-0000000000F6");
        (string Class, byte[] Entity)[] entities =
        [
            ("CZone", Entity("CZone", Guid.NewGuid(), 0, Attach(world), Place(Placement(Vector3.Zero)))),
            ("CPlayerSpawner", Entity("CPlayerSpawner", Guid.NewGuid(), 0, Named("1"),
                Place(Placement(new Vector3(2, 0, 2))))),
            ("CStaticObject", Entity("CStaticObject", Guid.NewGuid(), 0, Named("shelf"), Attach(CrateGuid),
                PlaceHidden(Matrix4x4.CreateTranslation(1, 1, 1), 0))),
            ("CContainerBehaviour", Entity("CContainerBehaviour", Guid.NewGuid(), 0, Named("stash"),
                Attach(CrateGuid), PlaceHidden(Matrix4x4.CreateTranslation(1, 1, 2.5f), uint.MaxValue))),
            ("CSceneObject", Entity("CSceneObject", Guid.NewGuid(), 0, Named("clouds"), Attach(SkyModelGuid),
                PlaceHidden(ShelfCloudPlacement, 0), Section("CSceneObject", (0u, U32(1))))),
            ("CStaticObject", Entity("CStaticObject", Guid.NewGuid(), 0, Named("flip"), Attach(CrateGuid),
                PlaceHidden(FlipPlacement, 0)))
        ];
        return Zone(area, world, entities, Dictionary(dictionaryColor, "rock", "moss", "crate", "clouds_skylayer"),
            Resource(string.Empty, CrateGuid, "rwID_CLUMP", area + "crate.dff", CrateClump()),
            Resource(string.Empty, SkyModelGuid, "rwID_CLUMP", area + "clouds.dff", SkyModelClump()));
    }

    /// <summary>A zone entry: its class registry, its dictionary, the textured world, the model resources, the entities.</summary>
    private static byte[] Zone(string area, Guid world, (string Class, byte[] Entity)[] entities, byte[] dictionary,
        params byte[][] models)
    {
        var registry = entities.GroupBy(static entity => entity.Class)
            .Select(static group => (group.Key, group.Count())).ToArray();
        var parts = new List<byte[]>
        {
            Registry(registry),
            Resource(string.Empty, Guid.NewGuid(), "rwID_TEXDICTIONARY", area + "x.txd", dictionary),
            Resource(string.Empty, world, "rwID_WORLD", area + @"Build Output\PSP\w.bsp", TexturedWorld())
        };
        parts.AddRange(models);
        parts.AddRange(entities.Select(static entity => entity.Entity));
        return Concat(parts.ToArray());
    }
}
