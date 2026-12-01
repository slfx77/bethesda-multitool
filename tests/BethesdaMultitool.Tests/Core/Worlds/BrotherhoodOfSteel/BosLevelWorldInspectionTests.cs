using System.Globalization;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using BethesdaMultitool.Core.Worlds.BrotherhoodOfSteel;
using Slfx77.Multitool.Core.Worlds;
using Xunit;
using static BethesdaMultitool.Tests.Core.Worlds.BrotherhoodOfSteel.BosLevelWorldTestData;
using Instances = BethesdaMultitool.Tests.Core.Worlds.BrotherhoodOfSteel.BosLevelWorldInstancesTestData;
using Objects = BethesdaMultitool.Tests.Core.Modeling.Scene.BrotherhoodOfSteel.BosLevelSceneObjectFixture;
using Weapons = BethesdaMultitool.Tests.Core.Modeling.Scene.BrotherhoodOfSteel.BosLevelSceneActorWeaponsFixture;

namespace BethesdaMultitool.Tests.Core.Worlds.BrotherhoodOfSteel;

/// <summary>
///     The per-object Inspection of a Brotherhood of Steel level (bos-level-instances, design 3.B.7 and 4.B.5) over the
///     synthetic tree with placed objects and an armed actor (<see cref="BosLevelWorldInstancesTestData" />): a 3D click
///     on an object, an actor, a held weapon or the ground, and an object or actor marker before and after the level's
///     scene is loaded. Each case carries the near miss it rules out.
/// </summary>
public sealed class BosLevelWorldInspectionTests
{
    /// <summary>
    ///     ⚑ Each instance answers from the scene's element table: the crate (its class, record, placement, stored position,
    ///     mesh and texture, alpha, lighting), the gunslinger (its rest pose at frame 0 of Walk and every weapon it spawns:
    ///     the two drawn pistols with their hardpoints and element identities, the meshless claw with its reason), its
    ///     right pistol (naming its wearer) and the ground; the world keeps the level's description. ⛔ Near misses: the
    ///     meshless placement 5, a start marker's identity and an identity of no family describe nothing.
    /// </summary>
    [Fact]
    public async Task SceneElements_AreDescribedFromTheElementTable()
    {
        using var install = Instances.CreateTree();
        await using var source = BosLevelWorldSource.Open(install.Root, 2);
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);
        Assert.True(catalog.TryGetEntry(LevelId, out var entry));
        var scene = await source.LoadSceneAsync(entry, token);
        Assert.NotNull(scene);
        var culture = CultureInfo.InvariantCulture;

        var crate = Describe(entry, scene, BosLevelWorldIds.ObjectElement(Instances.Crate));
        Assert.Equal(Objects.CrateName, crate.Title);
        Assert.Equal("Placed object", crate.Rows["Category"]);
        Assert.Equal("1 (World object)", crate.Rows["Class"]);
        Assert.Equal("4", crate.Rows["Placement"]);
        Assert.Equal("400, 200, 10", crate.Rows["Position (x, y, z)"]);
        Assert.StartsWith(string.Create(culture, $"0x{Objects.CrateMeshTag:X8} in "), crate.Rows["Mesh"],
            StringComparison.Ordinal);
        Assert.StartsWith(string.Create(culture, $"0x{Objects.CrateTextureTag:X8} in "), crate.Rows["Texture"],
            StringComparison.Ordinal);
        Assert.Equal(BosLevelWorldInspection.ObjectLighting, crate.Rows["Lit"]);
        var crateDepth = crate.Rows["Depth write"];
        Assert.EndsWith("the game writes it (+0x08 bit 4 clear)", crateDepth, StringComparison.Ordinal);
        var crateBlends = crate.Rows["Alpha"].EndsWith("drawn Blend", StringComparison.Ordinal) ||
                          crate.Rows["Alpha"].EndsWith("drawn Additive", StringComparison.Ordinal);
        Assert.StartsWith(crateBlends ? "not written: " : "written: ", crateDepth, StringComparison.Ordinal);
        Assert.Equal("0x0200000000000004", crate.Rows["Element ID"]);
        Assert.DoesNotContain("Pose", crate.Rows.Keys);

        var actor = Describe(entry, scene, BosLevelWorldIds.ActorElement(Instances.Gunslinger));
        Assert.Equal(Weapons.GunslingerName, actor.Title);
        Assert.Equal("Actor", actor.Rows["Category"]);
        Assert.Equal("0 (Actor)", actor.Rows["Class"]);
        Assert.StartsWith("frame 0 of its rest animation", actor.Rows["Pose"], StringComparison.Ordinal);
        var weapons = actor.Rows["Weapons"];
        Assert.Contains(string.Create(culture,
                $"slot 0 record 0x{Weapons.RightKey:X8}: drawn, hardpoint 0, bone 1, element 0x0400000000000009"),
            weapons, StringComparison.Ordinal);
        Assert.Contains(string.Create(culture,
                $"slot 1 record 0x{Weapons.LeftKey:X8}: drawn, hardpoint 1, bone 2, element 0x0400000000010009"),
            weapons, StringComparison.Ordinal);
        Assert.Contains(string.Create(culture, $"slot 2 record 0x{Weapons.ClawKey:X8}: not drawn (Meshless): "),
            weapons, StringComparison.Ordinal);

        var pistol = Describe(entry, scene, BosLevelWorldIds.WeaponElement(Instances.Gunslinger, 0));
        Assert.Equal("Held weapon", pistol.Rows["Category"]);
        Assert.Equal(string.Create(culture, $"{Weapons.GunslingerName}: weapon 0x{Weapons.RightKey:X8}"), pistol.Title);
        Assert.Equal("test_gunslinger (placement 9, element 0x0300000000000009)", pistol.Rows["Wearer"]);
        Assert.Equal("0, the stance weapon (the first spawned)", pistol.Rows["Slot"]);
        Assert.Equal("hardpoint 0, bone 1", pistol.Rows["Hardpoint"]);

        var ground = Describe(entry, scene, BosLevelWorldIds.GroundElement);
        Assert.Equal("Ground (collision terraces)", ground.Rows["Category"]);
        Assert.Equal("0x4000000000000001", ground.Rows["Element ID"]);

        var world = BosLevelWorldInspection.DescribeSceneElement(entry, scene, BosLevelWorldIds.GeometryElement);
        Assert.NotNull(world);
        Assert.Equal("TEST_1a (TST)", world.DisplayName);
        Assert.Null(BosLevelWorldInspection.DescribeSceneElement(entry, scene,
            BosLevelWorldIds.ObjectElement(Instances.Invisible)));
        Assert.Null(BosLevelWorldInspection.DescribeSceneElement(entry, scene, BosLevelWorldMapBuilder.StartElement(2)));
        Assert.Null(BosLevelWorldInspection.DescribeSceneElement(entry, scene, 0x0700_0000_0000_0004UL));
    }

    /// <summary>
    ///     ⚑ An object or actor marker says whether its 3D instance is drawn (review D-13): before the level's scene loads
    ///     the record checks alone decide, so the crate, the missing-mesh record and the gunslinger all read the conditional
    ///     <see cref="BosLevelWorldInspection.DrawnIfItsMeshDraws" />; once the scene (the same source) has read the level's
    ///     parts, the crate and the gunslinger read "yes" and the missing-mesh record "no" with the placed-object pass's
    ///     reason. ⛔ Near miss: a bare "yes" from the record checks, which the missing-mesh record passes although no clump
    ///     holds its mesh.
    /// </summary>
    [Fact]
    public async Task Markers_SayWhetherTheyAreDrawn_BeforeAndAfterTheScene()
    {
        using var install = Instances.CreateTree();
        await using var source = BosLevelWorldDocumentSource.Open(install.Root, 2);
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);
        Assert.True(catalog.TryGetEntry(LevelId, out var entry));
        var map = await source.LoadMapAsync(entry, token);
        Assert.NotNull(map);
        var elements = map.ResolveElements();
        Assert.NotNull(elements);

        var crate = MarkerRows(map, elements, BosLevelWorldIds.ObjectElement(Instances.Crate));
        var missing = MarkerRows(map, elements, BosLevelWorldIds.ObjectElement(Instances.Missing));
        var actor = MarkerRows(map, elements, BosLevelWorldIds.ActorElement(Instances.Gunslinger));

        Assert.Equal("World objects (class 1)", crate["Category"]);
        Assert.Equal("4", crate["Placement"]);
        Assert.Equal("1 (World object)", crate["Class"]);
        Assert.Equal("400, 200, 10", crate["Position (x, y, z)"]);
        Assert.Equal("0x0200000000000004", crate["Element ID"]);
        Assert.Equal(BosLevelWorldInspection.DrawnIfItsMeshDraws, crate["Drawn in 3D"]);
        Assert.Equal(BosLevelWorldInspection.DrawnIfItsMeshDraws, missing["Drawn in 3D"]);
        Assert.Equal("Actors (class 0)", actor["Category"]);
        Assert.Equal(BosLevelWorldInspection.DrawnIfItsMeshDraws, actor["Drawn in 3D"]);

        var scene = await source.LoadSceneAsync(entry, token);
        Assert.NotNull(scene);

        Assert.Equal("yes", MarkerRows(map, elements, BosLevelWorldIds.ObjectElement(Instances.Crate))["Drawn in 3D"]);
        Assert.Equal("yes",
            MarkerRows(map, elements, BosLevelWorldIds.ActorElement(Instances.Gunslinger))["Drawn in 3D"]);
        var after = MarkerRows(map, elements, BosLevelWorldIds.ObjectElement(Instances.Missing))["Drawn in 3D"];
        Assert.StartsWith("no (MeshUnresolved): ", after, StringComparison.Ordinal);
        Assert.Contains(Instances.MissingMeshTag.ToString("X8", CultureInfo.InvariantCulture), after,
            StringComparison.Ordinal);
    }

    /// <summary>
    ///     ⚑ The "Depth write" row states what the viewer draws from the document's alpha mode (Shared writes depth for Opaque
    ///     and Mask, none for Blend and Additive) and what the game does from the record's +0x08 bit 4, and says when they
    ///     differ. ⛔ Near misses: a bit-4 record drawn Opaque is drawn WITH a depth write, which a row read off bit 4 alone
    ///     denies, and the same record drawn Additive without one; a depth-writing record drawn Additive (the Glowing
    ///     Radscorpion case) is drawn without one, which a row read off bit 4 alone would call "written".
    /// </summary>
    [Fact]
    public void DepthWrite_TakesTheDrawnHalfFromTheAlphaMode_AndTheGamesFromBit4()
    {
        const ulong noDepthWrite = 0x10;
        Assert.Equal("written: the Opaque material writes depth; the game writes none (+0x08 bit 4 set); they differ, " +
                     "and a material cannot carry the game's depth write",
            BosLevelWorldElementTable.DepthWriteText(noDepthWrite, BosObjectAlphaMode.Opaque));
        Assert.Equal("not written: the Additive material draws with no depth write; the game writes none (+0x08 bit 4 set)",
            BosLevelWorldElementTable.DepthWriteText(noDepthWrite, BosObjectAlphaMode.Additive));
        Assert.Equal("not written: the Additive material draws with no depth write; the game writes it (+0x08 bit 4 " +
                     "clear); they differ, and a material cannot carry the game's depth write",
            BosLevelWorldElementTable.DepthWriteText(0, BosObjectAlphaMode.Additive));
        Assert.StartsWith("not written: ", BosLevelWorldElementTable.DepthWriteText(0, BosObjectAlphaMode.Blend),
            StringComparison.Ordinal);
        Assert.Equal("written: the Mask material writes depth; the game writes it (+0x08 bit 4 clear)",
            BosLevelWorldElementTable.DepthWriteText(0, BosObjectAlphaMode.Mask));
        Assert.NotEqual(BosLevelWorldElementTable.DepthWriteText(noDepthWrite, BosObjectAlphaMode.Opaque),
            BosLevelWorldElementTable.DepthWriteText(noDepthWrite, BosObjectAlphaMode.Additive));
    }

    /// <summary>
    ///     ⚑ On the Xbox the game's half comes from the mesh's render flags (default.xbe 0x00077EA0, BOS-XBOX-LIGHT): a 0x88
    ///     mesh draws with DEPTH_MASK 0 whatever the record's +0x08 bit 4 says, so an Additive document of a bit-4-clear
    ///     record is drawn as the game draws it; a mesh without 0x88 keeps the depth write (Assumed) and bit 4 is stated as
    ///     not read; a document without a texture binding says its render flags are not carried. The PS2 row is unchanged.
    ///     ⛔ Near misses: the PS2 reading of the same cases, which says the Additive document of a bit-4-clear record
    ///     differs from the game (false on the Xbox for the 72 retail additive placements whose record lacks bit 4: 2,232
    ///     less 2,160, BOS-XBOX-LIGHT m03) and that a bit-4 record drawn Mask is drawn by the game without a depth write.
    /// </summary>
    [Fact]
    public void DepthWrite_OnTheXbox_TakesTheGamesHalfFromTheRenderFlags()
    {
        const ulong noDepthWrite = 0x10;
        var additive = BosLevelWorldElementTable.DepthWriteText(BosPlatform.Xbox, 0x08, 0, BosObjectAlphaMode.Additive);
        var card = BosLevelWorldElementTable.DepthWriteText(BosPlatform.Xbox, 0x00, noDepthWrite, BosObjectAlphaMode.Mask);
        Assert.Equal("not written: the Additive material draws with no depth write; the game writes none (render flags " +
                     "0x08 & 0x88: DEPTH_MASK 0, whatever +0x08 bit 4 says)", additive);
        Assert.Equal("written: the Mask material writes depth; the game writes it (Assumed: render flags 0x00 without " +
                     "0x88 leave the depth write on; +0x08 bit 4 set, not read on the Xbox)", card);
        Assert.Equal("written: the Opaque material writes depth; the game's follows the mesh's render flags (& 0x88: " +
                     "DEPTH_MASK 0), not carried for a document without a texture binding; +0x08 bit 4 clear, not read " +
                     "on the Xbox",
            BosLevelWorldElementTable.DepthWriteText(BosPlatform.Xbox, null, 0, BosObjectAlphaMode.Opaque));
        Assert.Equal("written: the Opaque material writes depth; the game writes none (+0x08 bit 4 set); they differ, " +
                     "and a material cannot carry the game's depth write",
            BosLevelWorldElementTable.DepthWriteText(BosPlatform.Ps2, null, noDepthWrite, BosObjectAlphaMode.Opaque));

        // ⛔ Near misses: the PS2 reading of the same two Xbox cases.
        Assert.NotEqual(additive,
            BosLevelWorldElementTable.DepthWriteText(BosPlatform.Ps2, 0x08, 0, BosObjectAlphaMode.Additive));
        Assert.EndsWith("they differ, and a material cannot carry the game's depth write",
            BosLevelWorldElementTable.DepthWriteText(BosPlatform.Ps2, 0x08, 0, BosObjectAlphaMode.Additive),
            StringComparison.Ordinal);
        Assert.Contains("the game writes none (+0x08 bit 4 set)",
            BosLevelWorldElementTable.DepthWriteText(BosPlatform.Ps2, 0x00, noDepthWrite, BosObjectAlphaMode.Mask),
            StringComparison.Ordinal);
        Assert.DoesNotContain("they differ", card, StringComparison.Ordinal);
    }

    /// <summary>
    ///     The scene element identities round-trip (design 3.B.3): object, actor and weapon families with the placement index
    ///     (and the slot), the world and the ground; a start marker's family and an unknown one do not decode.
    /// </summary>
    [Fact]
    public void ElementIds_RoundTrip()
    {
        Assert.True(BosLevelWorldIds.TryDecode(BosLevelWorldIds.ObjectElement(191), out var kind, out var index,
            out var slot));
        Assert.Equal((BosLevelWorldElementKind.Object, 191, -1), (kind, index, slot));
        Assert.True(BosLevelWorldIds.TryDecode(BosLevelWorldIds.ActorElement(32767), out kind, out index, out slot));
        Assert.Equal((BosLevelWorldElementKind.Actor, 32767, -1), (kind, index, slot));
        Assert.True(BosLevelWorldIds.TryDecode(BosLevelWorldIds.WeaponElement(12, 2), out kind, out index, out slot));
        Assert.Equal((BosLevelWorldElementKind.Weapon, 12, 2), (kind, index, slot));
        Assert.Equal(0x0400_0000_0002_000CUL, BosLevelWorldIds.WeaponElement(12, 2));
        Assert.True(BosLevelWorldIds.TryDecode(BosLevelWorldIds.GeometryElement, out kind, out _, out _));
        Assert.Equal(BosLevelWorldElementKind.World, kind);
        Assert.True(BosLevelWorldIds.TryDecode(BosLevelWorldIds.GroundElement, out kind, out _, out _));
        Assert.Equal(BosLevelWorldElementKind.Ground, kind);
        Assert.False(BosLevelWorldIds.TryDecode(BosLevelWorldMapBuilder.StartElement(4), out _, out _, out _));
        Assert.False(BosLevelWorldIds.TryDecode(0x0200_0000_0001_0000UL, out _, out _, out _));
        Assert.NotEqual(BosLevelWorldIds.ActorElement(12), BosLevelWorldIds.WeaponElement(12, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => BosLevelWorldIds.ObjectElement(-1));
        Assert.Equal("bos/level/data/c1/tst", BosLevelWorldIds.LevelOfModel("bos/level/data/c1/tst#object/#00000001"));
        Assert.Equal("bos/level/data/c1/tst", BosLevelWorldIds.LevelOfModel("bos/level/data/c1/tst"));
    }

    private static (string Title, IReadOnlyDictionary<string, string> Rows) Describe(WorldEntry entry,
        BosLevelWorldSceneResult scene, ulong id)
    {
        var details = BosLevelWorldInspection.DescribeSceneElement(entry, scene, id);
        Assert.NotNull(details);
        return (details.DisplayName,
            details.Properties.ToDictionary(static pair => pair.Key, static pair => pair.Value));
    }

    private static Dictionary<string, string> MarkerRows(WorldMapPresentation map,
        IWorldElementTargets elements, ulong id)
    {
        Assert.True(elements.TryGetTarget(id, out var target), "the map marks 0x" + id.ToString("X16",
            CultureInfo.InvariantCulture));
        return map.Describe!(target).Properties.ToDictionary(static pair => pair.Key, static pair => pair.Value);
    }
}
