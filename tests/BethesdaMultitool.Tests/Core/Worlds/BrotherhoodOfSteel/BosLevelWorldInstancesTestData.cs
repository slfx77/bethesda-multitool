using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using BethesdaMultitool.Tests.Core.Formats.BrotherhoodOfSteel;
using BethesdaMultitool.Tests.Core.Modeling.Scene.BrotherhoodOfSteel;
using Fixture = BethesdaMultitool.Tests.Core.Modeling.Scene.BrotherhoodOfSteel.BosLevelSceneFixture;
using Objects = BethesdaMultitool.Tests.Core.Modeling.Scene.BrotherhoodOfSteel.BosLevelSceneObjectFixture;
using Posed = BethesdaMultitool.Tests.Core.Modeling.Scene.BrotherhoodOfSteel.BosLevelScenePosedActorFixture;
using Weapons = BethesdaMultitool.Tests.Core.Modeling.Scene.BrotherhoodOfSteel.BosLevelSceneActorWeaponsFixture;

namespace BethesdaMultitool.Tests.Core.Worlds.BrotherhoodOfSteel;

/// <summary>
///     The world adapter's synthetic tree (<see cref="BosLevelWorldTestData" />) with placed objects and a dual-wielding
///     actor in TST (bos-level-instances, design 4.B): every file of that tree, its TST level file and level clump replaced
///     by ones that add the S9 crate records (<see cref="BosLevelSceneObjectFixture" />), a record whose mesh is in no
///     clump and the S9c gunslinger with its weapons (<see cref="BosLevelSceneActorWeaponsFixture" />), built from those
///     fixtures' layouts; no production writer produces any byte of it.
/// </summary>
/// <remarks>
///     <para>
///         <see cref="Placements" />: the world tree's four (0 Player1, 1 charAmbient_Light, 2 the default Player1, 3
///         waypoint), then 4 <see cref="Crate" /> (class 1, the crate mesh and texture, at (400, 200, 10): east of the
///         automap's rectangle, which ends near x 243), 5 <see cref="Invisible" /> (class 1, mesh tag 0: Meshless), 6
///         <see cref="LooseItem" /> (class 3, +0xC0 = 2: ItemTypeNotZero), 7 <see cref="Debris" /> (class 12: a marker class
///         the placed-object pass skips), 8 <see cref="Missing" /> (class 1, a mesh tag no clump holds: it passes the record
///         checks and its mesh is unresolved) and 9 <see cref="Gunslinger" /> (class 0 at (100, 150, 30), inside the
///         automap: slots 0 and 1 spawn the right and left pistols, both drawn, slot 2 the meshless claw).
///     </para>
///     <para>
///         Expected scene (design 3.B.5): the world, the crate (object 4), the gunslinger (actor 9), its pistols (weapon 9
///         slot 0 and slot 1) and the ground, six instances; map markers: the crate and the missing record (objects layer)
///         and the gunslinger (actors layer).
///     </para>
/// </remarks>
internal static class BosLevelWorldInstancesTestData
{
    /// <summary>A world object whose mesh is in no clump.</summary>
    public const string MissingName = "test_missing";

    /// <summary>The crate's placement index.</summary>
    public const int Crate = 4;

    /// <summary>The meshless record's placement index.</summary>
    public const int Invisible = 5;

    /// <summary>The class-3 item with +0xC0 = 2.</summary>
    public const int LooseItem = 6;

    /// <summary>The class-12 record's placement index.</summary>
    public const int Debris = 7;

    /// <summary>The record whose mesh is in no clump.</summary>
    public const int Missing = 8;

    /// <summary>The gunslinger's placement index.</summary>
    public const int Gunslinger = 9;

    /// <summary>The crate's position: east of the automap's rectangle.</summary>
    public const float CrateX = 400f;

    /// <summary>The missing record's mesh tag (no clump holds it).</summary>
    public static uint MissingMeshTag { get; } = BosAssetHash.Compute("test_missing.vif");

    /// <summary>The placements (see the type remarks).</summary>
    public static IReadOnlyList<Fixture.Placement> Placements { get; } =
    [
        .. BosLevelWorldTestData.Placements,
        new(Objects.CrateName, Objects.CrateAngle, CrateX, 200f, 10f, []),
        new(Objects.InvisibleName, 0, 1f, 1f, 1f, []),
        new(Objects.LooseItemName, 0, 11f, 11f, 11f, []),
        new(Objects.DebrisName, 0, 7f, 7f, 7f, []),
        new(MissingName, 0, 50f, 100f, 0f, []),
        new(Weapons.GunslingerName, -0x4000, 100f, 150f, 30f, [])
    ];

    /// <summary>The tree as path to bytes: the world tree with TST's level file and level clump replaced.</summary>
    /// <returns>The files.</returns>
    public static Dictionary<string, byte[]> Files()
    {
        var files = BosLevelWorldTestData.Files();
        files[Fixture.DataFilePath] = DataFile();
        files[Fixture.LevelClumpPath] = BosClumpFixture.Build(256,
        [
            new BosClumpFixture.Entry(BosLevelFixture.WorldTag, BosLevelWorldTestData.World()),
            new BosClumpFixture.Entry(BosLevelFixture.PlacementTag, Fixture.PlacementList(Placements)),
            new BosClumpFixture.Entry(BosLevelFixture.ScriptTag, [9, 10, 11, 12]),
            new BosClumpFixture.Entry(BosLevelFixture.VoiceTag, [13, 14]),
            new BosClumpFixture.Entry(BosLevelFixture.WaterTag, Fixture.WaterTexture()),
            new BosClumpFixture.Entry(Objects.CrateMeshTag, Objects.CrateMesh()),
            new BosClumpFixture.Entry(Objects.CrateTextureTag, Fixture.WaterTexture()),
            new BosClumpFixture.Entry(Weapons.GunslingerMeshTag, Weapons.GunslingerMesh()),
            new BosClumpFixture.Entry(Posed.SoldierTextureTag, Fixture.WaterTexture()),
            new BosClumpFixture.Entry(Weapons.RightMeshTag, Posed.WeaponMesh(0)),
            new BosClumpFixture.Entry(Weapons.LeftMeshTag, Posed.WeaponMesh(1)),
            new BosClumpFixture.Entry(Posed.WalkTag, BosAnimationFixture.Build(BosAnimationFixture.Walk)),
            new BosClumpFixture.Entry(Posed.IdleTag, BosAnimationFixture.Build(BosAnimationFixture.Idle))
        ], "c1/" + Fixture.Code + "/" + Fixture.Code + ".clp");
        return files;
    }

    /// <summary>Writes the tree as a loose directory.</summary>
    /// <returns>The install, which the caller disposes.</returns>
    public static BosLevelWorldTestData.Install CreateTree()
    {
        var install = new BosLevelWorldTestData.Install();
        foreach (var (path, bytes) in Files())
        {
            install.Write(path, bytes);
        }

        return install;
    }

    /// <summary>
    ///     The level file: the level record, the S4 class-0 record, the crate, meshless, loose-item, debris and missing
    ///     records, then the gunslinger and its three weapons (the S9c layouts).
    /// </summary>
    /// <returns>The <c>.DDF</c> bytes.</returns>
    public static byte[] DataFile()
    {
        return BosLevelFixture.DataFile(
            BosLevelFixture.Record(BosLevelFixture.LevelRecord(Fixture.LevelKey, [])),
            BosLevelFixture.Record(BosLevelFixture.Plain(0, Fixture.ActorKey, 24)),
            Objects.ObjectRecord(1, Objects.CrateName, 0f, Objects.CrateMeshTag, Objects.CrateTextureTag),
            Objects.ObjectRecord(1, Objects.InvisibleName, 0f, 0, 0),
            Objects.ObjectRecord(3, Objects.LooseItemName, 0f, Objects.CrateMeshTag, Objects.CrateTextureTag, 2),
            Objects.ObjectRecord(12, Objects.DebrisName, 0f, Objects.CrateMeshTag, Objects.CrateTextureTag),
            Objects.ObjectRecord(1, MissingName, 0f, MissingMeshTag, 0),
            BosLevelFixture.Record(BosActorRecordFixture.Build(BosNameHash.Compute(Weapons.GunslingerName),
            [
                new BosActorRecordFixture.Set(0, new Dictionary<int, uint> { [0] = Posed.WalkTag }),
                new BosActorRecordFixture.Set(3, new Dictionary<int, uint> { [0] = Posed.IdleTag })
            ], Weapons.GunslingerMeshTag, Posed.SoldierTextureTag,
            [Weapons.RightKey, Weapons.LeftKey, Weapons.ClawKey])),
            BosLevelFixture.Record(BosActorRecordFixture.Weapon(Weapons.RightKey, Weapons.RightMeshTag, 0, 0)),
            BosLevelFixture.Record(BosActorRecordFixture.Weapon(Weapons.LeftKey, Weapons.LeftMeshTag, 0, 3)),
            BosLevelFixture.Record(BosActorRecordFixture.Weapon(Weapons.ClawKey, 0, 0, 7)));
    }
}
