using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using BethesdaMultitool.Tests.Core.Formats.BrotherhoodOfSteel;
using static BethesdaMultitool.Tests.Core.Formats.BrotherhoodOfSteel.BosWorldTextureFixture;
using Fixture = BethesdaMultitool.Tests.Core.Modeling.Scene.BrotherhoodOfSteel.BosLevelSceneFixture;
using Posed = BethesdaMultitool.Tests.Core.Modeling.Scene.BrotherhoodOfSteel.BosLevelScenePosedActorFixture;

namespace BethesdaMultitool.Tests.Core.Modeling.Scene.BrotherhoodOfSteel;

/// <summary>
///     The S4 synthetic PS2 level (<see cref="BosLevelSceneFixture" />) with a dual-wielding actor for
///     bmt.bos.level.actor-weapon/3 (TestOutput/bos-weapons-re-20261014 W1 to W4 and its independent verification): its
///     world, pack, water texture and first four placements unchanged, and one actor record naming three weapons in its
///     slots, three weapon records, a wearer mesh with two hardpoints, two weapon meshes and the S9c fixture's Walk and
///     Idle animations added from the reports' layouts, never read back from the code under test.
/// </summary>
/// <remarks>
///     <para>
///         Records: <see cref="GunslingerName" /> (class 0, 1,096 bytes: set 0 of stance 0 rests on Walk, set 1 of stance
///         3 on Idle, both in slot 0; the weapon hashes at <c>+0x164</c> name the right pistol, the left pistol and the
///         claw; the wearer mesh and the S9c soldier's texture), <see cref="RightName" /> (class 2, stance 0, the right
///         pistol's mesh, no texture), <see cref="LeftName" /> (class 2, stance 3, the left pistol's mesh) and
///         <see cref="ClawName" /> (class 2, stance 7, mesh tag 0). No record is named <see cref="NothingName" />.
///     </para>
///     <para>
///         Meshes: the wearer is the S9b skinned mesh with two hardpoint entries,
///         0 = <see cref="BosMeshHardpointFixture.Turned" /> (bone 1, X (0, 1, 0), Y (-1, 0, 0), Z (0, 0, 1), T (2, 3, 4))
///         and 1 = <see cref="LeftHand" /> (bone 2,
///         X (0, -1, 0), Y (1, 0, 0), Z (0, 0, 1), T (-2, -3, 4)); each pistol is the S9c weapon triangle, stored (0, 0, 0),
///         (32, 0, 0), (0, 48, 16), the right one with <c>+0x13</c> = 0, the left one with <c>+0x13</c> = 1.
///     </para>
///     <para>
///         Placements 4 and 5, both of the gunslinger and unturned (angle -0x4000): <see cref="Gunslinger" /> at
///         (10, 20, 30) with no property (slots 0, 1 and 2 spawn the right pistol, the left pistol and the claw; stance 0,
///         set 0, Walk) and <see cref="Lefty" /> at (-40, 50, 0) with "weapon=test_nothing" (slot 0 spawns nothing, slots
///         1 and 2 spawn the left pistol and the claw from the record; stance 3, set 1, Idle).
///     </para>
/// </remarks>
internal static class BosLevelSceneActorWeaponsFixture
{
    /// <summary>The dual-wielding actor.</summary>
    public const string GunslingerName = "test_gunslinger";

    /// <summary>The right-hand pistol (stance 0, hardpoint 0).</summary>
    public const string RightName = "test_pistol_r";

    /// <summary>The left-hand pistol (stance 3, hardpoint 1).</summary>
    public const string LeftName = "test_pistol_l";

    /// <summary>A weapon record with no mesh (stance 7).</summary>
    public const string ClawName = "test_claw";

    /// <summary>A <c>weapon=</c> value that names no record.</summary>
    public const string NothingName = "test_nothing";

    /// <summary>The gunslinger with no property, posed by Walk.</summary>
    public const int Gunslinger = 4;

    /// <summary>The gunslinger whose slot 0 property names nothing, posed by Idle.</summary>
    public const int Lefty = 5;

    /// <summary>The wearer mesh's tag.</summary>
    public static uint GunslingerMeshTag { get; } = BosAssetHash.Compute("test_gunslinger.vif");

    /// <summary>The right pistol's mesh tag.</summary>
    public static uint RightMeshTag { get; } = BosAssetHash.Compute("test_pistol_r.vif");

    /// <summary>The left pistol's mesh tag.</summary>
    public static uint LeftMeshTag { get; } = BosAssetHash.Compute("test_pistol_l.vif");

    /// <summary>The right pistol record's key.</summary>
    public static uint RightKey { get; } = BosActorRecordFixture.Key(RightName);

    /// <summary>The left pistol record's key.</summary>
    public static uint LeftKey { get; } = BosActorRecordFixture.Key(LeftName);

    /// <summary>The claw record's key.</summary>
    public static uint ClawKey { get; } = BosActorRecordFixture.Key(ClawName);

    /// <summary>The left hand's entry: bone 2, X (0, -1, 0), Y (1, 0, 0), Z (0, 0, 1), T (-2, -3, 4).</summary>
    public static byte[] LeftHand { get; } =
        BosMeshHardpointFixture.Entry(2, (0, -1, 0), (1, 0, 0), (0, 0, 1), (-2, -3, 4));

    /// <summary>The placements: the S4 fixture's four, then the gunslinger twice (see the type remarks).</summary>
    public static IReadOnlyList<Fixture.Placement> Placements { get; } =
    [
        .. Fixture.Placements,
        new(GunslingerName, -0x4000, 10f, 20f, 30f, []),
        new(GunslingerName, -0x4000, -40f, 50f, 0f, ["weapon=" + NothingName])
    ];

    /// <summary>The level as path to bytes (see the type remarks).</summary>
    public static Dictionary<string, byte[]> Files()
    {
        var (pack, cells) = Pack(Fixture.Chunk());
        return new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase)
        {
            [Fixture.DataFilePath] = DataFile(),
            [Fixture.LevelClumpPath] = BosClumpFixture.Build(256,
            [
                new BosClumpFixture.Entry(BosLevelFixture.WorldTag, Fixture.World(cells)),
                new BosClumpFixture.Entry(BosLevelFixture.PlacementTag, Fixture.PlacementList(Placements)),
                new BosClumpFixture.Entry(BosLevelFixture.ScriptTag, [9, 10, 11, 12]),
                new BosClumpFixture.Entry(BosLevelFixture.VoiceTag, [13, 14]),
                new BosClumpFixture.Entry(BosLevelFixture.WaterTag, Fixture.WaterTexture()),
                new BosClumpFixture.Entry(GunslingerMeshTag, GunslingerMesh()),
                new BosClumpFixture.Entry(Posed.SoldierTextureTag, Fixture.WaterTexture()),
                new BosClumpFixture.Entry(RightMeshTag, Posed.WeaponMesh(0)),
                new BosClumpFixture.Entry(LeftMeshTag, Posed.WeaponMesh(1)),
                new BosClumpFixture.Entry(Posed.WalkTag, BosAnimationFixture.Build(BosAnimationFixture.Walk)),
                new BosClumpFixture.Entry(Posed.IdleTag, BosAnimationFixture.Build(BosAnimationFixture.Idle))
            ], "c1/" + Fixture.Code + "/" + Fixture.Code + ".clp"),
            [Fixture.TextureClumpPath] = BosClumpFixture.Build(4096,
            [
                new BosClumpFixture.Entry(BosAssetHash.Compute("test_1a.hsh"), [1, 0, 0, 0]),
                new BosClumpFixture.Entry(BosAssetHash.Compute("test_1a.tex"), pack),
                new BosClumpFixture.Entry(BosAssetHash.Compute("test_1a.vat"), new byte[16])
            ], "test_1a.vat\0ets/levels/TEST_1a/TEST_1a.vat")
        };
    }

    /// <summary>The level file: the level record, the S4 class-0 record, the gunslinger and its three weapons.</summary>
    public static byte[] DataFile()
    {
        return BosLevelFixture.DataFile(
            BosLevelFixture.Record(BosLevelFixture.LevelRecord(Fixture.LevelKey, [])),
            BosLevelFixture.Record(BosLevelFixture.Plain(0, Fixture.ActorKey, 24)),
            BosLevelFixture.Record(BosActorRecordFixture.Build(BosNameHash.Compute(GunslingerName),
            [
                new BosActorRecordFixture.Set(0, new Dictionary<int, uint> { [0] = Posed.WalkTag }),
                new BosActorRecordFixture.Set(3, new Dictionary<int, uint> { [0] = Posed.IdleTag })
            ], GunslingerMeshTag, Posed.SoldierTextureTag, [RightKey, LeftKey, ClawKey])),
            BosLevelFixture.Record(BosActorRecordFixture.Weapon(RightKey, RightMeshTag, 0, 0)),
            BosLevelFixture.Record(BosActorRecordFixture.Weapon(LeftKey, LeftMeshTag, 0, 3)),
            BosLevelFixture.Record(BosActorRecordFixture.Weapon(ClawKey, 0, 0, 7)));
    }

    /// <summary>The wearer mesh: the S9b skinned mesh with the right-hand and left-hand entries.</summary>
    public static byte[] GunslingerMesh()
    {
        return BosMeshHardpointFixture.WithHardpoints(BosLevelSceneActorFixture.SkinnedMesh(),
            [BosMeshHardpointFixture.Turned, LeftHand]);
    }
}
