using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using BethesdaMultitool.Tests.Core.Formats.BrotherhoodOfSteel;
using static BethesdaMultitool.Tests.Core.Formats.BrotherhoodOfSteel.BosWorldTextureFixture;
using Fixture = BethesdaMultitool.Tests.Core.Modeling.Scene.BrotherhoodOfSteel.BosLevelSceneFixture;

namespace BethesdaMultitool.Tests.Core.Modeling.Scene.BrotherhoodOfSteel;

/// <summary>
///     The S4 synthetic PS2 level (<see cref="BosLevelSceneFixture" />) with posed actors and held weapons for slice S9c:
///     its world, pack, water texture and first four placements unchanged, and five actor placements, three actor records,
///     two weapon records, the S9b skinned mesh with a hardpoint table, two weapon meshes and three animations added from
///     the reports' layouts, never read back from the code under test.
/// </summary>
/// <remarks>
///     <para>
///         Records (<see cref="BosActorRecordFixture" />, one set each, stance 0, 816 bytes): <see cref="SoldierName" />
///         (slot 0 <see cref="WalkTag" />, slot 55 <see cref="IdleTag" />, weapon hash 0 = <see cref="RifleName" />),
///         <see cref="LostName" /> (slot 0 a tag in no clump, weapon the rifle), <see cref="SmallName" /> (slot 0
///         <see cref="SmallTag" />, no weapon); <see cref="RifleName" /> (class 2, stance 0, the rifle mesh, no texture) and
///         <see cref="PistolName" /> (class 2, stance 5, the pistol mesh).
///     </para>
///     <para>
///         Meshes: the soldier is the S9b skinned mesh (pool vertices stored (0, 0, 0), (32, 0, 0), (0, -48, 640),
///         (32, -48, 640); bone slots 0, 0, 1 + 2 at 128 + 127, 2) with a hardpoint table of two entries: 0 = bone 1,
///         X (0, 1, 0), Y (-1, 0, 0), Z (0, 0, 1), T (2, 3, 4); 1 = all zero. The rifle is one triangle stored (0, 0, 0),
///         (32, 0, 0), (0, 48, 16) on slot 0 with <c>+0x13</c> = 0; the pistol the same with <c>+0x13</c> = 1.
///     </para>
///     <para>
///         Animations (<see cref="BosAnimationFixture" />): "Walk" (frame 0: bone 0 [I | (1, 0, 2)], bone 1 a quarter turn
///         about z to (3, 2, 2) after its offset, bone 2 [I | (1, 0, 1)]), "Idle" (every bone [I | (0, 0, 4)]) and "Small"
///         (one bone, fewer than the soldier's three).
///     </para>
///     <para>
///         Placements 4 to 8: the soldier at angle 0x1800 at (300, 400, 20) (posed by Walk, the rifle drawn); the soldier
///         with "idle=3" at angle -0x4000 at (-60, 10, 0) (posed by Idle, slot 55; its rifle on Idle's bone 1); the lost
///         soldier at angle -0x4000 at (100, -50, 0) (no channel: bind pose, the rifle on identity bones); the soldier with
///         "weapon=test_pistol" at angle 0 at (1, 2, 3) (stance 5 has no set: bind pose; the pistol names the empty entry);
///         the small soldier at angle 0 at (4, 5, 6) (Small has one bone: bind pose).
///     </para>
/// </remarks>
internal static class BosLevelScenePosedActorFixture
{
    /// <summary>The posed soldier.</summary>
    public const string SoldierName = "test_soldier";

    /// <summary>A soldier whose rest slot names a tag in no clump.</summary>
    public const string LostName = "test_soldier_lost";

    /// <summary>A soldier whose rest animation has fewer bones than its mesh uses.</summary>
    public const string SmallName = "test_soldier_small";

    /// <summary>The rifle (stance 0).</summary>
    public const string RifleName = "test_rifle";

    /// <summary>The pistol (stance 5).</summary>
    public const string PistolName = "test_pistol";

    /// <summary>The soldier posed by Walk.</summary>
    public const int Walker = 4;

    /// <summary>The soldier with idle=3, posed by Idle.</summary>
    public const int Idler = 5;

    /// <summary>The lost soldier (no channel).</summary>
    public const int Lost = 6;

    /// <summary>The soldier holding the pistol (stance 5, no set).</summary>
    public const int Pistoleer = 7;

    /// <summary>The small soldier (a bone past the animation's).</summary>
    public const int Small = 8;

    /// <summary>The walker's stored angle: 0x1800, drawn at 0x5800.</summary>
    public const short WalkerAngle = 0x1800;

    /// <summary>The soldier mesh's tag.</summary>
    public static uint SoldierMeshTag { get; } = BosAssetHash.Compute("test_soldier.vif");

    /// <summary>The soldier texture's tag (the S4 water texture's 16 x 16 shape).</summary>
    public static uint SoldierTextureTag { get; } = BosAssetHash.Compute("test_soldier.tex");

    /// <summary>The rifle mesh's tag.</summary>
    public static uint RifleMeshTag { get; } = BosAssetHash.Compute("test_rifle.vif");

    /// <summary>The pistol mesh's tag.</summary>
    public static uint PistolMeshTag { get; } = BosAssetHash.Compute("test_pistol.vif");

    /// <summary>Walk's tag.</summary>
    public static uint WalkTag { get; } = BosAssetHash.Compute("test_walk.anm");

    /// <summary>Idle's tag.</summary>
    public static uint IdleTag { get; } = BosAssetHash.Compute("test_idle.anm");

    /// <summary>Small's tag.</summary>
    public static uint SmallTag { get; } = BosAssetHash.Compute("test_small.anm");

    /// <summary>A tag no clump holds.</summary>
    public static uint LostTag { get; } = BosAssetHash.Compute("test_lost.anm");

    /// <summary>The placements: the S4 fixture's four, then the actors (see the type remarks).</summary>
    public static IReadOnlyList<Fixture.Placement> Placements { get; } =
    [
        .. Fixture.Placements,
        new(SoldierName, WalkerAngle, 300f, 400f, 20f, []),
        new(SoldierName, -0x4000, -60f, 10f, 0f, ["idle=3"]),
        new(LostName, -0x4000, 100f, -50f, 0f, []),
        new(SoldierName, 0, 1f, 2f, 3f, ["weapon=test_pistol"]),
        new(SmallName, 0, 4f, 5f, 6f, [])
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
                new BosClumpFixture.Entry(SoldierMeshTag, SoldierMesh()),
                new BosClumpFixture.Entry(SoldierTextureTag, Fixture.WaterTexture()),
                new BosClumpFixture.Entry(RifleMeshTag, WeaponMesh(0)),
                new BosClumpFixture.Entry(PistolMeshTag, WeaponMesh(1)),
                new BosClumpFixture.Entry(WalkTag, BosAnimationFixture.Build(BosAnimationFixture.Walk)),
                new BosClumpFixture.Entry(IdleTag, BosAnimationFixture.Build(BosAnimationFixture.Idle)),
                new BosClumpFixture.Entry(SmallTag, BosAnimationFixture.Build(BosAnimationFixture.Small))
            ], "c1/" + Fixture.Code + "/" + Fixture.Code + ".clp"),
            [Fixture.TextureClumpPath] = BosClumpFixture.Build(4096,
            [
                new BosClumpFixture.Entry(BosAssetHash.Compute("test_1a.hsh"), [1, 0, 0, 0]),
                new BosClumpFixture.Entry(BosAssetHash.Compute("test_1a.tex"), pack),
                new BosClumpFixture.Entry(BosAssetHash.Compute("test_1a.vat"), new byte[16])
            ], "test_1a.vat\0ets/levels/TEST_1a/TEST_1a.vat")
        };
    }

    /// <summary>The level file: the level record, the S4 class-0 record, then the actor and weapon records.</summary>
    public static byte[] DataFile()
    {
        var rifle = BosActorRecordFixture.Key(RifleName);
        return BosLevelFixture.DataFile(
            BosLevelFixture.Record(BosLevelFixture.LevelRecord(Fixture.LevelKey, [])),
            BosLevelFixture.Record(BosLevelFixture.Plain(0, Fixture.ActorKey, 24)),
            Actor(SoldierName, new Dictionary<int, uint> { [0] = WalkTag, [55] = IdleTag }, [rifle]),
            Actor(LostName, new Dictionary<int, uint> { [0] = LostTag }, [rifle]),
            Actor(SmallName, new Dictionary<int, uint> { [0] = SmallTag }, []),
            BosLevelFixture.Record(BosActorRecordFixture.Weapon(rifle, RifleMeshTag, 0, 0)),
            BosLevelFixture.Record(BosActorRecordFixture.Weapon(BosActorRecordFixture.Key(PistolName), PistolMeshTag, 0,
                5)));
    }

    /// <summary>The soldier mesh: the S9b skinned mesh with the two-entry hardpoint table (see the type remarks).</summary>
    public static byte[] SoldierMesh()
    {
        return BosMeshHardpointFixture.WithHardpoints(BosLevelSceneActorFixture.SkinnedMesh(),
            [BosMeshHardpointFixture.Turned, BosMeshHardpointFixture.Empty]);
    }

    /// <summary>A weapon mesh: one triangle on bone slot 0, hanging from hardpoint <paramref name="hardpoint" />.</summary>
    public static byte[] WeaponMesh(byte hardpoint)
    {
        var builder = new BosVifPacketBuilder();
        BosPs2MeshFixture.ObjectBatch(builder, BosPs2MeshFixture.Triangle(0), BosPs2MeshFixture.OpenRun(0));
        return BosMeshHardpointFixture.WithHardpointIndex(BosPs2MeshFixture.Section([builder.Build()]), hardpoint);
    }

    private static (uint Key, byte[] Payload) Actor(string name, Dictionary<int, uint> slots, uint[] weapons)
    {
        return BosLevelFixture.Record(BosActorRecordFixture.Build(BosNameHash.Compute(name),
            [new BosActorRecordFixture.Set(0, slots)], SoldierMeshTag, SoldierTextureTag, weapons));
    }
}
