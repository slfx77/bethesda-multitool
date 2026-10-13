using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using BethesdaMultitool.Tests.Core.Formats.BrotherhoodOfSteel;
using static BethesdaMultitool.Tests.Core.Formats.BrotherhoodOfSteel.BosGroundFixture;
using static BethesdaMultitool.Tests.Core.Formats.BrotherhoodOfSteel.BosWorldTextureFixture;
using Fixture = BethesdaMultitool.Tests.Core.Modeling.Scene.BrotherhoodOfSteel.BosLevelSceneFixture;

namespace BethesdaMultitool.Tests.Core.Modeling.Scene.BrotherhoodOfSteel;

/// <summary>
///     The S4 synthetic PS2 level (<see cref="BosLevelSceneFixture" />) with ground tables for slice S7: its world
///     with <see cref="BosGroundFixture" /> tables appended, and three placements over the ground after its four; every
///     other file as S4 builds it.
/// </summary>
/// <remarks>
///     <para>
///         Grid: origin (0, 0), 2 columns x 1 row of 160-unit cells; cell 0 lists records 0, 1, 4, 3, cell 1 record 2.
///         Patches: <see cref="TerracedPatch" /> at (0, 0), 3 x 2: row 0 heights 0, 8 and 16 with the obstruction bit,
///         row 1 heights 0, 8, 16, so four terraced rectangles (heights 0 and 8 two rows tall, the obstruction sample and
///         the walkable one below it); <see cref="FlatPatch" />, 1 x 1, height 20; <see cref="EmptyPatch" />, 0 x 0.
///     </para>
///     <para>
///         Records: 0 places the terraced patch at (100, 40), base 5, rectangle (100, 40)-(112, 48), unit frame; 1 the
///         flat patch at (100, 40), base 5, rectangle (100, 40)-(103, 43), one unit short of its footprint, overlapping
///         record 0's first cell (the query answers its 25 over record 0's 5); 2 the terraced patch MIRRORED (flag bit 0)
///         at (200, 60), base 0, rectangle (200, 52)-(212, 60); 3 the empty patch; 4 the flat patch disabled (flag bit 1),
///         base 500.
///     </para>
///     <para>
///         Placements 4 to 6: <c>waypoint</c> at (101, 41, 25) on record 1 over record 0, <c>routepoint</c> at (110, 41,
///         21) on record 0's obstruction sample, <c>waypoint</c> at (206, 55, 16) on record 2's height 8 (8 above it).
///     </para>
/// </remarks>
internal static class BosLevelSceneGroundFixture
{
    /// <summary>The index of the terraced patch.</summary>
    public const int TerracedPatch = 0;

    /// <summary>The index of the flat patch.</summary>
    public const int FlatPatch = 1;

    /// <summary>The index of the empty patch.</summary>
    public const int EmptyPatch = 2;

    /// <summary>The placements: the S4 fixture's four, then three over the ground.</summary>
    public static IReadOnlyList<Fixture.Placement> Placements { get; } =
    [
        .. Fixture.Placements,
        new("waypoint", 0, 101f, 41f, 25f, []),
        new("routepoint", 0, 110f, 41f, 21f, []),
        new("waypoint", 0, 206f, 55f, 16f, [])
    ];

    /// <summary>The ground tables (see the type remarks).</summary>
    public static Ground Tables { get; } = new(0, 0, 2, 1,
    [
        new Patch(0, 0, 3, 2,
            [Sample(0), Sample(8), Sample(16, BosGroundQuery.ObstructionBit), Sample(0), Sample(8), Sample(16)]),
        new Patch(0, 0, 1, 1, [Sample(20)]),
        new Patch(0, 0, 0, 0, [])
    ],
    [
        new Record(100, 40, 112, 48, TerracedPatch, 0, 100, 40, 5),
        new Record(100, 40, 103, 43, FlatPatch, 0, 100, 40, 5),
        new Record(200, 52, 212, 60, TerracedPatch, BosGroundRecord.MirroredFlag, 200, 60, 0),
        new Record(0, 0, 10, 10, EmptyPatch, 0, 0, 0, 0),
        new Record(100, 40, 112, 48, FlatPatch, BosGroundRecord.DisabledFlag, 100, 40, 500)
    ],
    [
        [0, 1, 4, 3],
        [2]
    ]);

    /// <summary>The world section with the ground tables, and where each patch landed.</summary>
    /// <returns>The appended world.</returns>
    public static Appended World()
    {
        var (_, cells) = Pack(Fixture.Chunk());
        return Append(Fixture.World(cells), Tables);
    }

    /// <summary>The world parsed as the PS2 world it is.</summary>
    /// <returns>The world.</returns>
    public static BosWorldFile ParsedWorld()
    {
        return BosWorldFile.Parse(World().Section, BosPlatform.Ps2, "ground fixture");
    }

    /// <summary>The level as path to bytes (see the type summary).</summary>
    /// <returns>The files.</returns>
    public static Dictionary<string, byte[]> Files()
    {
        var (pack, _) = Pack(Fixture.Chunk());
        return new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase)
        {
            [Fixture.DataFilePath] = Fixture.DataFile(),
            [Fixture.LevelClumpPath] = BosClumpFixture.Build(256,
            [
                new BosClumpFixture.Entry(BosLevelFixture.WorldTag, World().Section),
                new BosClumpFixture.Entry(BosLevelFixture.PlacementTag, Fixture.PlacementList(Placements)),
                new BosClumpFixture.Entry(BosLevelFixture.ScriptTag, [9, 10, 11, 12]),
                new BosClumpFixture.Entry(BosLevelFixture.VoiceTag, [13, 14]),
                new BosClumpFixture.Entry(BosLevelFixture.WaterTag, Fixture.WaterTexture())
            ], "c1/" + Fixture.Code + "/" + Fixture.Code + ".clp"),
            [Fixture.TextureClumpPath] = BosClumpFixture.Build(4096,
            [
                new BosClumpFixture.Entry(BosAssetHash.Compute("test_1a.hsh"), [1, 0, 0, 0]),
                new BosClumpFixture.Entry(BosAssetHash.Compute("test_1a.tex"), pack),
                new BosClumpFixture.Entry(BosAssetHash.Compute("test_1a.vat"), new byte[16])
            ], "test_1a.vat\0ets/levels/TEST_1a/TEST_1a.vat")
        };
    }
}
