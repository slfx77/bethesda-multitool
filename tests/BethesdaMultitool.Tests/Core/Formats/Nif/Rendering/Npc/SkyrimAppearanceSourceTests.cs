using System.Buffers.Binary;
using System.Text;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.Runtime;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Appearance;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Npc;

/// <summary>Literal Skyrim appearance references read through the analyzed-record scanner and selected factory.</summary>
public sealed class SkyrimAppearanceSourceTests
{
    private const uint NpcId = 0x01000800;
    private const uint RaceId = 0x01000801;
    private const uint FaceId = 0x01000900;
    private const uint HairId = 0x01000901;
    private const uint BrowId = 0x01000902;
    private const uint EyeId = 0x01000903;
    private const uint SkinId = 0x01000A00;

    /// <summary>PNAM and ordered morph roles, rather than filenames or a last NAM1, select the original head sources.</summary>
    [Fact]
    public void AnalyzedHeadPartsRetainTypedOrderExtrasMorphsAndPhysicalRecordIdentity()
    {
        var face = Record("HDPT", FaceId,
            ("MODL", Text(@"actors\character\object.nif")), ("PNAM", UInt32(1)),
            ("HNAM", UInt32(BrowId)), ("HNAM", UInt32(EyeId)),
            ("NAM0", UInt32(0)), ("NAM1", Text(@"morphs\race.tri")),
            ("NAM0", UInt32(2)), ("NAM1", Text(@"morphs\chargen-a.tri")),
            ("NAM0", UInt32(99)), ("NAM1", Text(@"morphs\future.tri")),
            ("NAM0", UInt32(1)), ("NAM1", Text(@"morphs\expression.tri")),
            ("NAM0", UInt32(2)), ("NAM1", Text(@"morphs\chargen-b.tri")));
        var index = Scan(BethesdaGame.Skyrim,
            Npc(false, HairId, FaceId), Race(@"skeletons\male.nif", @"skeletons\female.nif"),
            HeadPart(HairId, 3, @"actors\character\face-decoy.nif"), face,
            HeadPart(BrowId, 6, @"parts\brow.nif"), HeadPart(EyeId, 2, @"parts\eye.nif"));
        var definition = index.HeadParts[FaceId];
        Assert.Equal(SkyrimHeadPartType.Face, definition.PartType);
        Assert.Equal([BrowId, EyeId], definition.ExtraPartFormIds);
        Assert.False(definition.HasMalformedMorphReferences);
        Assert.Equal(new HeadPartMorphReference[]
        {
            new(0, @"morphs\race.tri"), new(2, @"morphs\chargen-a.tri"),
            new(99, @"morphs\future.tri"), new(1, @"morphs\expression.tri"),
            new(2, @"morphs\chargen-b.tri")
        }, definition.Morphs);

        var appearance = new NpcAppearanceFactory(index).Build(NpcId, index.Npcs[NpcId], "Skyrim.esm");
        Assert.Equal(@"meshes\actors\character\object.nif", appearance.BaseHeadNifPath);
        Assert.Equal(@"meshes\morphs\expression.tri", appearance.BaseHeadTriPath);
        Assert.Equal(@"meshes\actors\character\facegendata\facegeom\Skyrim.esm\01000800.nif",
            appearance.FaceGenNifPath);
        Assert.Equal(new[] { HairId, FaceId, BrowId, EyeId }, appearance.HeadParts.Select(part => part.FormId));
        foreach (var part in appearance.HeadParts)
        {
            Assert.Equal(index.HeadParts[part.FormId].PartType, part.Definition.PartType);
            Assert.Equal(index.HeadParts[part.FormId].ModelPath, part.Definition.ModelPath);
            Assert.Equal("MappedRecord", part.Owner.Status);
            Assert.Equal("HDPT", part.Owner.Signature);
            Assert.Equal(part.FormId, part.Owner.FileLocalFormId);
        }
        Assert.Equal(@"meshes\parts\eye.nif", appearance.HeadParts[^1].MeshPath);

        var olderGame = Scan(BethesdaGame.FalloutNewVegas, face).HeadParts[FaceId];
        Assert.Null(olderGame.PartType);
        Assert.Empty(olderGame.ExtraPartFormIds);
        Assert.Empty(olderGame.Morphs);
    }

    /// <summary>Broken pair boundaries remain explicit and cannot become a guessed expression source.</summary>
    /// <param name="scenario">The independent malformed subrecord arrangement.</param>
    [Theory]
    [InlineData("orphan")]
    [InlineData("trailing")]
    [InlineData("overwritten")]
    [InlineData("short")]
    public void MalformedMorphPairBoundariesStayObservable(string scenario)
    {
        (string sig, byte[] data)[] fields = scenario switch
        {
            "orphan" => [("NAM1", Text("orphan.tri"))],
            "trailing" => [("NAM0", UInt32(1))],
            "overwritten" => [("NAM0", UInt32(0)), ("NAM0", UInt32(1)), ("NAM1", Text("expression.tri"))],
            "short" => [("NAM0", new byte[3]), ("NAM1", Text("invalid.tri"))],
            _ => throw new InvalidOperationException("Unknown fixture arrangement.")
        };
        var part = Scan(BethesdaGame.Skyrim, Record("HDPT", FaceId, fields)).HeadParts[FaceId];
        Assert.True(part.HasMalformedMorphReferences);
        if (scenario == "overwritten")
        {
            Assert.Equal(new HeadPartMorphReference(1, "expression.tri"), Assert.Single(part.Morphs));
        }
        else
        {
            Assert.Empty(part.Morphs);
        }
    }

    /// <summary>Only the selected sex's authored ANAM is admitted; the other sex and FO3 defaults cannot fill a gap.</summary>
    /// <param name="female">The NPC's authored ACBS sex bit.</param>
    /// <param name="selectedPresent">Whether that sex has an authored skeleton path.</param>
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void SelectedSexSkeletonUsesAuthoredAnamWithoutCrossGameFallback(bool female, bool selectedPresent)
    {
        var male = female || selectedPresent ? @"custom\male-only.nif" : null;
        var femalePath = !female || selectedPresent ? @"custom\female-only.nif" : null;
        var index = Scan(BethesdaGame.Skyrim, Npc(female), Race(male, femalePath));
        Assert.Equal(male, index.Races[RaceId].MaleSkeletonModelPath);
        Assert.Equal(femalePath, index.Races[RaceId].FemaleSkeletonModelPath);
        var appearance = new NpcAppearanceFactory(index).Build(NpcId, index.Npcs[NpcId], "Skyrim.esm");
        if (selectedPresent)
        {
            Assert.Equal(female ? @"meshes\custom\female-only.nif" : @"meshes\custom\male-only.nif",
                appearance.SkeletonNifPath);
        }
        else
        {
            Assert.Null(appearance.SkeletonNifPath);
            Assert.Contains(appearance.SourcePreparationIssues,
                issue => issue.Contains("skeleton", StringComparison.OrdinalIgnoreCase));
        }
    }

    /// <summary>ACBS animation flags choose the authored project while ANAM skeletal sex remains unchanged.</summary>
    /// <param name="female">The NPC's authored sex flag.</param>
    /// <param name="oppositeAnimations">The NPC's authored opposite-animation flag.</param>
    /// <param name="expectedProject">The authored project selected independently of the skeleton.</param>
    [Theory]
    [InlineData(false, false, "male.hkx")]
    [InlineData(false, true, "female.hkx")]
    [InlineData(true, false, "female.hkx")]
    [InlineData(true, true, "male.hkx")]
    public void BehaviorProjectsFollowAuthoredAnimationFlagsWithoutChangingSkeletons(
        bool female, bool oppositeAnimations, string expectedProject)
    {
        var flags = new byte[oppositeAnimations ? 24 : 4];
        BinaryPrimitives.WriteUInt32LittleEndian(flags, (female ? 1u : 0u) | (oppositeAnimations ? 0x80000u : 0u));
        var index = Scan(BethesdaGame.Skyrim,
            Record("NPC_", NpcId, ("RNAM", UInt32(RaceId)), ("ACBS", flags)),
            BehaviorRace(("NAM3", []), ("MNAM", []), ("MODL", Text("projects/male.hkx")),
                ("MODT", [1, 2]), ("FNAM", []), ("MODL", Text("projects/female.hkx")),
                ("NAM4", UInt32(0)), ("MNAM", []), ("MODL", Text("after-section-decoy.hkx"))));
        Assert.Equal(oppositeAnimations, index.Npcs[NpcId].UsesOppositeGenderAnimations);
        Assert.Equal("projects/male.hkx", index.Races[RaceId].MaleBehaviorProjectPath);
        Assert.Equal("projects/female.hkx", index.Races[RaceId].FemaleBehaviorProjectPath);
        var appearance = new NpcAppearanceFactory(index).Build(NpcId, index.Npcs[NpcId], "Skyrim.esm");
        Assert.Equal(female ? @"meshes\skeletons\female.nif" : @"meshes\skeletons\male.nif", appearance.SkeletonNifPath);
        Assert.Equal(@"meshes\projects\" + expectedProject, appearance.BehaviorProjectPath);
        Assert.Equal(oppositeAnimations, appearance.UsesOppositeGenderAnimations);
        Assert.Empty(appearance.BehaviorProjectIssues);
        var projectUse = Assert.Single(appearance.AssetUses.Nodes, node => node.Component == "behavior-project");
        Assert.Equal("RACE", projectUse.Owner!.Signature);
        Assert.Equal(RaceId, projectUse.Owner.FileLocalFormId);
        Assert.Equal(female ^ oppositeAnimations ? "NAM3/FNAM/MODL" : "NAM3/MNAM/MODL", projectUse.Field);
        Assert.Equal(appearance.BehaviorProjectPath, projectUse.RequestedPath);
        var flagUse = Assert.Single(appearance.AssetUses.Nodes, node => node.Component == "animation-selection");
        Assert.Equal("NPC_", flagUse.Owner!.Signature);
        Assert.Equal(NpcId, flagUse.Owner.FileLocalFormId);
        Assert.Equal("ACBS.Flags[0,19]", flagUse.Field);
        Assert.Contains(flagUse.Id, projectUse.Parents);
        Assert.Contains(Assert.Single(appearance.AssetUses.Nodes, node => node.Component == "race").Id, projectUse.Parents);

        var selected = new NpcAppearanceIndex { Game = BethesdaGame.Skyrim };
        NpcAppearanceSelection.Append(selected, index, id => id + 0x02000000);
        var selectedAppearance = new NpcAppearanceFactory(selected).Build(0x03000800, selected.Npcs[0x03000800], "Skyrim.esm");
        Assert.Equal(appearance.BehaviorProjectPath, selectedAppearance.BehaviorProjectPath);
        Assert.Equal(oppositeAnimations, selectedAppearance.UsesOppositeGenderAnimations);
        Assert.Empty(selectedAppearance.BehaviorProjectIssues);
        var clone = selectedAppearance.CloneWithTextureVariant(null, "test");
        Assert.Equal(selectedAppearance.BehaviorProjectPath, clone.BehaviorProjectPath);
        Assert.Equal(oppositeAnimations, clone.UsesOppositeGenderAnimations);
        Assert.Same(selectedAppearance.BehaviorProjectIssues, clone.BehaviorProjectIssues);
        Assert.Equal(RaceId, index.Npcs[NpcId].RaceFormId);
    }

    /// <summary>Malformed graph fields cannot become first-wins or last-wins authored project selections.</summary>
    /// <param name="scenario">The independent malformed subrecord arrangement.</param>
    [Theory]
    [InlineData("orphan")]
    [InlineData("missing-model")]
    [InlineData("duplicate-model")]
    [InlineData("duplicate-gender")]
    [InlineData("duplicate-section")]
    [InlineData("nonempty-section")]
    [InlineData("nonempty-gender")]
    [InlineData("unterminated")]
    [InlineData("empty")]
    public void MalformedBehaviorProjectsRemainSeparateFromGeometryPreparation(string scenario)
    {
        (string sig, byte[] data)[] fields = scenario switch
        {
            "orphan" => [("NAM3", []), ("MODL", Text("orphan.hkx"))],
            "missing-model" => [("NAM3", []), ("MNAM", []), ("FNAM", []), ("MODL", Text("female.hkx"))],
            "duplicate-model" => [("NAM3", []), ("MNAM", []), ("MODL", Text("first.hkx")), ("MODL", Text("last.hkx"))],
            "duplicate-gender" => [("NAM3", []), ("MNAM", []), ("MODL", Text("first.hkx")), ("MNAM", []), ("MODL", Text("last.hkx"))],
            "duplicate-section" => [("NAM3", []), ("MNAM", []), ("MODL", Text("first.hkx")), ("NAM3", []), ("FNAM", []), ("MODL", Text("last.hkx"))],
            "nonempty-section" => [("NAM3", [1]), ("MNAM", []), ("MODL", Text("male.hkx"))],
            "nonempty-gender" => [("NAM3", []), ("MNAM", [1]), ("MODL", Text("male.hkx"))],
            "unterminated" => [("NAM3", []), ("MNAM", []), ("MODL", Encoding.UTF8.GetBytes("male.hkx"))],
            "empty" => [("NAM3", []), ("MNAM", []), ("MODL", Text(""))],
            _ => throw new InvalidOperationException("Unknown fixture arrangement.")
        };
        var index = Scan(BethesdaGame.Skyrim, Npc(false), BehaviorRace(fields));
        var race = index.Races[RaceId];
        Assert.Null(race.MaleBehaviorProjectPath);
        Assert.Null(race.FemaleBehaviorProjectPath);
        Assert.NotEmpty(race.BehaviorProjectIssues);
        var appearance = new NpcAppearanceFactory(index).Build(NpcId, index.Npcs[NpcId], "Skyrim.esm");
        Assert.Null(appearance.BehaviorProjectPath);
        Assert.Same(race.BehaviorProjectIssues, appearance.BehaviorProjectIssues);
        Assert.Equal(@"meshes\skeletons\male.nif", appearance.SkeletonNifPath);
        Assert.DoesNotContain(appearance.SourcePreparationIssues, issue => issue.Contains("behavior", StringComparison.OrdinalIgnoreCase));
        var selected = new NpcAppearanceIndex { Game = BethesdaGame.Skyrim };
        NpcAppearanceSelection.Append(selected, index, id => id);
        Assert.Equal(race.BehaviorProjectIssues, selected.Races[RaceId].BehaviorProjectIssues);
    }

    /// <summary>An absent authored project never borrows the other side or derives an HKX path from the skeleton.</summary>
    /// <param name="female">The NPC's authored sex flag.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MissingSelectedBehaviorProjectHasDedicatedDiagnostic(bool female)
    {
        var index = Scan(BethesdaGame.Skyrim, Npc(female), BehaviorRace(
            ("NAM3", []), (female ? "MNAM" : "FNAM", []), ("MODL", Text("other-side.hkx"))));
        var appearance = new NpcAppearanceFactory(index).Build(NpcId, index.Npcs[NpcId], "Skyrim.esm");
        Assert.Null(appearance.BehaviorProjectPath);
        Assert.Contains(female ? "female" : "male", Assert.Single(appearance.BehaviorProjectIssues));
        Assert.DoesNotContain(appearance.SourcePreparationIssues, issue => issue.Contains("behavior", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(appearance.AssetUses.Nodes, node => node.Component == "behavior-project");
    }

    /// <summary>The slots at which a race wears its head and hair reach the person, also through a chosen record set.</summary>
    [Fact]
    public void HeadSlotsOfTheRaceReachThePerson()
    {
        var data = new byte[128];
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(72), 1);
        var index = Scan(BethesdaGame.Skyrim, Npc(false), BehaviorRace(("DATA", data)));
        Assert.Equal(new SkyrimHeadSlots(0, 1), index.Races[RaceId].SkyrimHeadSlots);
        var selected = new NpcAppearanceIndex { Game = BethesdaGame.Skyrim };
        NpcAppearanceSelection.Append(selected, index, id => id);
        var person = new NpcAppearanceFactory(selected).Build(NpcId, selected.Npcs[NpcId], "Skyrim.esm");
        Assert.Equal(new SkyrimHeadSlots(0, 1), person.SkyrimHeadSlots);
        Assert.Null(Scan(BethesdaGame.Skyrim, Npc(false), BehaviorRace(("DATA", data[..72]))).Races[RaceId].SkyrimHeadSlots);
    }

    /// <summary>A mesh prefix cannot turn an absolute or traversing RACE project into an admissible asset reference.</summary>
    /// <param name="project">The authored invalid project path, retained by the scanner for diagnosis.</param>
    [Theory]
    [InlineData("../project.hkx")]
    [InlineData("safe/../project.hkx")]
    [InlineData("./project.hkx")]
    [InlineData(@"C:\project.hkx")]
    [InlineData("C:project.hkx")]
    [InlineData(@"\project.hkx")]
    [InlineData(@"\\server\project.hkx")]
    [InlineData("/project.hkx")]
    [InlineData("safe//project.hkx")]
    [InlineData("safe/*.hkx")]
    [InlineData("safe?/project.hkx")]
    [InlineData("safe./project.hkx")]
    [InlineData("safe /project.hkx")]
    public void RootedOrTraversingBehaviorProjectHasDedicatedDiagnostic(string project)
    {
        var index = Scan(BethesdaGame.Skyrim, Npc(false), BehaviorRace(
            ("NAM3", []), ("MNAM", []), ("MODL", Text(project))));
        Assert.Equal(project, index.Races[RaceId].MaleBehaviorProjectPath);
        var appearance = new NpcAppearanceFactory(index).Build(NpcId, index.Npcs[NpcId], "Skyrim.esm");
        Assert.Null(appearance.BehaviorProjectPath);
        Assert.Contains("relative mesh path", Assert.Single(appearance.BehaviorProjectIssues));
        Assert.DoesNotContain(appearance.SourcePreparationIssues, issue => issue.Contains("behavior", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(appearance.AssetUses.Nodes, node => node.Component == "behavior-project");
    }

    /// <summary>A template that is not there leaves the person's own race and reports the look only when the look was asked for.</summary>
    /// <param name="templateFlags">The groups that the person takes from the template, at offset 18 of the configuration.</param>
    /// <param name="reported">Whether the look is one of them.</param>
    [Theory]
    [InlineData(1, true)]
    [InlineData(2, false)]
    [InlineData(0x100, false)]
    [InlineData(0xFFFF, true)]
    public void AMissingTemplateLeavesThePersonsOwnRace(ushort templateFlags, bool reported)
    {
        var index = Scan(BethesdaGame.Skyrim,
            Record("NPC_", NpcId, ("RNAM", UInt32(RaceId)), ("ACBS", Configuration(templateFlags)), ("TPLT", UInt32(0x01000802))),
            BehaviorRace(("NAM3", []), ("MNAM", []), ("MODL", Text("male.hkx"))));
        var appearance = new NpcAppearanceFactory(index).Build(NpcId, index.Npcs[NpcId], "Skyrim.esm");
        Assert.Equal(@"meshes\male.hkx", appearance.BehaviorProjectPath);
        Assert.Empty(appearance.BehaviorProjectIssues);
        Assert.Equal(reported, appearance.SourcePreparationIssues.Any(issue =>
            issue.Contains("01000802", StringComparison.Ordinal) && issue.Contains("face and body", StringComparison.Ordinal)));
    }

    /// <summary>
    ///     The look comes from the template, also from the template's own template, with the finished head of the person who
    ///     owns the look. Name and clothes stay the person's, because their group is not taken over.
    /// </summary>
    /// <param name="takesLook">Whether the person's flags name the look.</param>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TheLookComesFromTheTemplateAndTheNameStays(bool takesLook)
    {
        const uint middle = 0x01000802, owner = 0x01000803, otherRace = 0x01000812;
        var index = Scan(BethesdaGame.Skyrim,
            Record("NPC_", NpcId, ("EDID", Text("Guard")), ("RNAM", UInt32(RaceId)),
                ("ACBS", Configuration(takesLook ? (ushort)1 : (ushort)2)), ("TPLT", UInt32(middle)), ("NAM7", Float32(10f))),
            Record("NPC_", middle, ("RNAM", UInt32(RaceId)), ("ACBS", Configuration(1)), ("TPLT", UInt32(owner))),
            Record("NPC_", owner, ("EDID", Text("FaceOwner")), ("RNAM", UInt32(otherRace)), ("ACBS", Configuration(0, female: true)),
                ("NAM7", Float32(80f))),
            Race("male.nif", "female.nif"),
            Record("RACE", otherRace, ("MNAM", []), ("ANAM", Text("other-male.nif")), ("FNAM", []), ("ANAM", Text("other-female.nif"))));
        var appearance = new NpcAppearanceFactory(index).Build(NpcId, index.Npcs[NpcId], "Skyrim.esm");
        Assert.Equal("Guard", appearance.EditorId);
        Assert.Equal(NpcId, appearance.NpcFormId);
        Assert.Equal(takesLook, appearance.IsFemale);
        Assert.Equal(takesLook ? 80f : 10f, appearance.Weight);
        Assert.Equal(takesLook ? @"meshes\other-female.nif" : @"meshes\male.nif", appearance.SkeletonNifPath);
        Assert.Equal($@"meshes\actors\character\facegendata\facegeom\Skyrim.esm\{(takesLook ? owner : NpcId):X8}.nif",
            appearance.FaceGenNifPath);
    }

    /// <summary>Two people who name each other end with a report, not with an endless search.</summary>
    [Fact]
    public void TemplatesThatNameEachOtherAreReported()
    {
        const uint other = 0x01000802;
        var index = Scan(BethesdaGame.Skyrim,
            Record("NPC_", NpcId, ("RNAM", UInt32(RaceId)), ("ACBS", Configuration(1)), ("TPLT", UInt32(other))),
            Record("NPC_", other, ("RNAM", UInt32(RaceId)), ("ACBS", Configuration(1)), ("TPLT", UInt32(NpcId))),
            Race("male.nif", null));
        var appearance = new NpcAppearanceFactory(index).Build(NpcId, index.Npcs[NpcId], "Skyrim.esm");
        Assert.Contains(appearance.SourcePreparationIssues, issue => issue.Contains("no usable person", StringComparison.Ordinal));
        Assert.Equal(@"meshes\male.nif", appearance.SkeletonNifPath);
    }

    /// <summary>
    ///     The clothes come from the template's outfit, its leveled list gives one item for the level, and a later item takes
    ///     off an earlier one on the same body slot.
    /// </summary>
    [Fact]
    public void ClothesComeFromTheTemplateThroughItsLeveledList()
    {
        const uint template = 0x01000802, outfit = 0x01000B00, list = 0x01000D00;
        const uint low = 0x01000A01, high = 0x01000A02, replaced = 0x01000A03;
        var index = Scan(BethesdaGame.Skyrim,
            Record("NPC_", NpcId, ("RNAM", UInt32(RaceId)), ("ACBS", Configuration(0x100)), ("TPLT", UInt32(template))),
            Record("NPC_", template, ("RNAM", UInt32(RaceId)), ("ACBS", Configuration(0)), ("DOFT", UInt32(outfit))),
            Race("male.nif", null), Record("OTFT", outfit, ("INAM", Packed(replaced, list))),
            Record("LVLI", list, ("LVLD", [0]), ("LVLF", [0]), ("LLCT", [2]),
                ("LVLO", Packed(1, low, 1)), ("LVLO", Packed(30, high, 1))),
            Armor(low, 4, "BODT", [low + 0x100]), Addon(low + 0x100, RaceId, 4, "low.nif", null),
            Armor(high, 4, "BODT", [high + 0x100]), Addon(high + 0x100, RaceId, 4, "high.nif", null),
            Armor(replaced, 4, "BODT", [replaced + 0x100]), Addon(replaced + 0x100, RaceId, 4, "replaced.nif", null));
        var appearance = new NpcAppearanceFactory(index).Build(NpcId, index.Npcs[NpcId], "Skyrim.esm");
        Assert.Equal(@"meshes\low.nif", Assert.Single(appearance.EquippedItems!).MeshPath);
    }

    /// <summary>A race without its own clothes wears those of the race that its record names; its skin must be its own.</summary>
    [Fact]
    public void ARaceWearsTheClothesOfItsArmorRace()
    {
        const uint clothesRace = 0x01000812, outfit = 0x01000B00, shirt = 0x01000A01;
        var index = Scan(BethesdaGame.Skyrim, BodyNpc(false, null, outfit),
            Record("RACE", RaceId, ("WNAM", UInt32(SkinId)), ("RNAM", UInt32(clothesRace)), ("MNAM", []), ("ANAM", Text("male.nif"))),
            Record("OTFT", outfit, ("INAM", UInt32(shirt))),
            Armor(shirt, 4, "BODT", [shirt + 0x100]), Addon(shirt + 0x100, clothesRace, 4, "shirt.nif", null),
            Armor(SkinId, 4, "BODT", [SkinId + 0x100]), Addon(SkinId + 0x100, clothesRace, 4, "skin.nif", null));
        var appearance = new NpcAppearanceFactory(index).Build(NpcId, index.Npcs[NpcId], "Skyrim.esm");
        Assert.Equal(@"meshes\shirt.nif", Assert.Single(appearance.EquippedItems!).MeshPath);
        Assert.Empty(appearance.SkinParts);
    }

    /// <summary>A person's level is the stored one, or a share of the player's within the stored limits.</summary>
    [Theory]
    [InlineData(0x00u, 12, 1, 12)]
    [InlineData(0x80u, 1500, 20, 30)]
    [InlineData(0x80u, 1000, 1, 10)]
    [InlineData(0x80u, 1000, 90, 50)]
    public void LevelFollowsThePlayerWithinItsLimits(uint flags, ushort stored, ushort player, ushort expected)
    {
        var configuration = new byte[24];
        BinaryPrimitives.WriteUInt32LittleEndian(configuration, flags);
        BinaryPrimitives.WriteUInt16LittleEndian(configuration.AsSpan(8), stored);
        BinaryPrimitives.WriteUInt16LittleEndian(configuration.AsSpan(10), 10);
        BinaryPrimitives.WriteUInt16LittleEndian(configuration.AsSpan(12), 50);
        var index = Scan(BethesdaGame.Skyrim, Record("NPC_", NpcId, ("RNAM", UInt32(RaceId)), ("ACBS", configuration)));
        Assert.Equal(expected, SkyrimTemplateSource.Level(index, NpcId, index.Npcs[NpcId], player));
    }

    /// <summary>Skyrim-only ACBS and NAM3 semantics do not reinterpret another game's authored data.</summary>
    [Fact]
    public void BehaviorProjectSelectionIsOriginalSkyrimOnly()
    {
        var index = Scan(BethesdaGame.FalloutNewVegas,
            Record("NPC_", NpcId, ("RNAM", UInt32(RaceId)), ("ACBS", UInt32(0x80001))),
            BehaviorRace(("NAM3", []), ("MNAM", []), ("MODL", Text("not-skyrim.hkx"))));
        Assert.False(index.Npcs[NpcId].UsesOppositeGenderAnimations);
        Assert.Null(index.Races[RaceId].MaleBehaviorProjectPath);
        var appearance = new NpcAppearanceFactory(index).Build(NpcId, index.Npcs[NpcId], "FalloutNV.esm");
        Assert.Null(appearance.BehaviorProjectPath);
        Assert.Empty(appearance.BehaviorProjectIssues);
    }

    /// <summary>Selected load-order rebasing changes references, never role numbers, morph ordering or original source objects.</summary>
    [Fact]
    public void SelectionRebasesExtraHeadPartsAndRaceSkinWithoutChangingDefinitions()
    {
        var original = Scan(BethesdaGame.Skyrim, Npc(false, FaceId), Race("male.nif", "female.nif"),
            Record("HDPT", FaceId, ("PNAM", UInt32(1)), ("HNAM", UInt32(EyeId)),
                ("HNAM", UInt32(BrowId)), ("NAM0", UInt32(99)), ("NAM1", Text("unknown-role.tri"))),
            HeadPart(EyeId, 2, "eye.nif"), HeadPart(BrowId, 6, "brow.nif"));
        var selected = new NpcAppearanceIndex { Game = BethesdaGame.Skyrim };
        NpcAppearanceSelection.Append(selected, original,
            id => (id >> 24) == 1 ? id + 0x02000000 : id);

        Assert.Equal(0x03000801u, selected.Npcs[0x03000800].RaceFormId);
        Assert.Equal(0x03000900u, Assert.Single(selected.Npcs[0x03000800].HeadPartFormIds!));
        Assert.Equal(0x03000A00u, selected.Races[0x03000801].SkinFormId);
        var head = selected.HeadParts[0x03000900];
        Assert.Equal(SkyrimHeadPartType.Face, head.PartType);
        Assert.Equal(new uint[] { 0x03000903, 0x03000902 }, head.ExtraPartFormIds);
        Assert.Equal(new HeadPartMorphReference(99, "unknown-role.tri"), Assert.Single(head.Morphs));
        Assert.Equal("male.nif", selected.Races[0x03000801].MaleSkeletonModelPath);
        Assert.Equal("female.nif", selected.Races[0x03000801].FemaleSkeletonModelPath);
        Assert.Equal(SkinId, original.Races[RaceId].SkinFormId);
        Assert.Equal(new[] { EyeId, BrowId }, original.HeadParts[FaceId].ExtraPartFormIds);
    }

    /// <summary>Multiple authored Face records remain a reported ambiguity, rather than choosing by root order or name.</summary>
    [Fact]
    public void MultipleAuthoredFacesDoNotInventOneHeadOrExpressionTri()
    {
        var index = Scan(BethesdaGame.Skyrim, Npc(false, FaceId, HairId), Race("male.nif", "female.nif"),
            HeadPart(FaceId, 1, "first.nif"), HeadPart(HairId, 1, "second.nif"));
        var appearance = new NpcAppearanceFactory(index).Build(NpcId, index.Npcs[NpcId], "Skyrim.esm");
        Assert.Null(appearance.BaseHeadNifPath);
        Assert.Null(appearance.BaseHeadTriPath);
        Assert.Equal(new[] { FaceId, HairId }, appearance.HeadParts.Select(part => part.FormId));
        Assert.Contains(appearance.SourcePreparationIssues,
            issue => issue.Contains("face", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Explicit skins and packed outfits retain armature order, race membership, selected sex and source IDs.</summary>
    /// <param name="female">The selected NPC sex.</param>
    /// <param name="npcSkinOverride">Whether NPC WNAM replaces the RACE WNAM skin.</param>
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void BodyReferencesUseExactArmaturesAndPackedOutfitOrder(bool female, bool npcSkinOverride)
    {
        const uint overrideSkin = 0x01000A01;
        const uint outfitId = 0x01000B00;
        const uint chestArmor = 0x01000B01;
        const uint bootsArmor = 0x01000B02;
        const uint skinA = 0x01000C00;
        const uint skinB = 0x01000C01;
        const uint wrongRace = 0x01000C02;
        const uint overrideAddon = 0x01000C03;
        const uint chestAddon = 0x01000C04;
        const uint bootsAddon = 0x01000C05;
        const uint otherRace = 0x01000802;
        var index = Scan(BethesdaGame.Skyrim,
            BodyNpc(female, npcSkinOverride ? overrideSkin : null, outfitId), Race("male.nif", "female.nif"),
            Record("OTFT", outfitId, ("INAM", Packed(bootsArmor, chestArmor))),
            Armor(SkinId, 3, "BODT", [skinB, wrongRace, skinA]),
            Armor(overrideSkin, 4, "BOD2", [overrideAddon]),
            Armor(chestArmor, 0x40, "BODT", [chestAddon]),
            Armor(bootsArmor, 0x80, "BOD2", [bootsAddon]),
            Addon(skinA, RaceId, 1, "skin-a-m.nif", "skin-a-f.nif"),
            Addon(skinB, otherRace, 2, "skin-b-m.nif", "skin-b-f.nif", [0x01000803, RaceId]),
            Addon(wrongRace, otherRace, 0x1000, "wrong-race-m.nif", "wrong-race-f.nif"),
            Addon(overrideAddon, RaceId, 4, "override-m.nif", "override-f.nif"),
            Addon(chestAddon, RaceId, 0x40, "chest-m.nif", "chest-f.nif"),
            Addon(bootsAddon, RaceId, 0x80, "boots-m.nif", "boots-f.nif"));
        var npc = index.Npcs[NpcId];
        Assert.Equal(npcSkinOverride ? overrideSkin : (uint?)null, npc.SkinFormId);
        Assert.Equal(outfitId, npc.DefaultOutfitFormId);
        Assert.Equal(37.5f, npc.Weight);
        Assert.Equal(SkinId, index.Races[RaceId].SkinFormId);
        Assert.Equal(new[] { bootsArmor, chestArmor }, index.Outfits[outfitId]);
        Assert.Equal(new[] { skinB, wrongRace, skinA }, index.Armors[SkinId].AddonFormIds);
        Assert.Equal(3u, index.Armors[SkinId].BipedFlags);
        Assert.Equal(0x80u, index.Armors[bootsArmor].BipedFlags);
        Assert.Null(index.Armors[SkinId].MaleBipedModelPath);
        Assert.Null(index.Armors[SkinId].FemaleBipedModelPath);
        Assert.Equal(new uint[] { 0x01000803, RaceId }, index.ArmorAddons[skinB].AdditionalRaceFormIds);

        var appearance = new NpcAppearanceFactory(index).Build(NpcId, npc, "Skyrim.esm");
        Assert.Equal(npcSkinOverride ? overrideSkin : SkinId, appearance.SkinFormId);
        Assert.Equal(outfitId, appearance.DefaultOutfitFormId);
        Assert.Equal(37.5f, appearance.Weight);
        var suffix = female ? "f.nif" : "m.nif";
        var expectedSkin = npcSkinOverride
            ? new[] { "meshes\\override-" + suffix }
            : new[] { "meshes\\skin-b-" + suffix, "meshes\\skin-a-" + suffix };
        Assert.Equal(expectedSkin, appearance.SkinParts.Select(part => part.MeshPath));
        var expectedAddons = npcSkinOverride ? new[] { overrideAddon } : new[] { skinB, skinA };
        for (var i = 0; i < expectedAddons.Length; i++)
        {
            var owner = Assert.Single(appearance.SkinParts[i].AssetOwners);
            Assert.Equal(npcSkinOverride ? overrideSkin : SkinId, owner.ArmorFormId);
            Assert.Equal(expectedAddons[i], owner.AddonFormId);
            Assert.Equal(female ? "FemaleModelPath" : "MaleModelPath", owner.Field);
        }
        var outfit = appearance.EquippedItems;
        Assert.NotNull(outfit);
        Assert.Equal(new[] { "meshes\\boots-" + suffix, "meshes\\chest-" + suffix },
            outfit.Select(part => part.MeshPath));
        var bootsOwner = Assert.Single(outfit[0].AssetOwners);
        var chestOwner = Assert.Single(outfit[1].AssetOwners);
        Assert.Equal(bootsArmor, bootsOwner.ArmorFormId);
        Assert.Equal(bootsAddon, bootsOwner.AddonFormId);
        Assert.Equal(chestArmor, chestOwner.ArmorFormId);
        Assert.Equal(chestAddon, chestOwner.AddonFormId);
    }

    /// <summary>Native TNAM replacement discards child components, retains ARMA order and preserves selected identity.</summary>
    /// <param name="female">The selected actor's sex, independent of the armor supplier.</param>
    /// <param name="zeroSlot">Whether the terminal parent stores zero ETYP rather than omitting it.</param>
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void ArmorTemplatesReplaceComponentsAndRetainPhysicalProvenance(bool female, bool zeroSlot)
    {
        const uint middle = 0x01000A01, terminal = 0x01000A02, outfitId = 0x01000B00;
        const uint first = 0x01000C00, second = 0x01000C01, wrongRace = 0x01000C02, local = 0x01000C03;
        var index = Scan(BethesdaGame.Skyrim,
            BodyNpc(female, SkinId, outfitId), Race("male.nif", "female.nif"),
            Record("OTFT", outfitId, ("INAM", UInt32(SkinId))),
            Armor(SkinId, 1, "BODT", [local], middle, 0x01000F01),
            Armor(middle, 2, "BOD2", [local], terminal, 0x01000F02),
            Armor(terminal, 4, "BODT", [second, wrongRace, first], equipmentSlot: zeroSlot ? 0u : null),
            Addon(first, RaceId, 0x14, "first-m.nif", "first-f.nif"),
            Addon(second, RaceId, 0x24, "second-m.nif", "second-f.nif"),
            Addon(wrongRace, 0x010008FF, 0x40, "wrong-m.nif", "wrong-f.nif"),
            Addon(local, RaceId, 1, "local-m.nif", "local-f.nif"));

        var appearance = new NpcAppearanceFactory(index).Build(NpcId, index.Npcs[NpcId], "Skyrim.esm");
        var outfit = Assert.IsType<List<EquippedItem>>(appearance.EquippedItems);
        var suffix = female ? "f.nif" : "m.nif";
        Assert.Equal(new[] { "meshes\\second-" + suffix, "meshes\\first-" + suffix }, outfit.Select(part => part.MeshPath));
        Assert.Equal(outfit.Select(part => part.MeshPath), appearance.SkinParts.Select(part => part.MeshPath));
        Assert.Equal(new uint[] { 0x24, 0x14 }, appearance.SkinParts.Select(part => part.BipedFlags));
        foreach (var part in outfit)
        {
            Assert.Equal(4u, part.BipedFlags);
            var armature = Assert.IsType<OriginalSkyrimArmature>(part.SkyrimArmature);
            Assert.Equal(SkinId, armature.ArmorFormId);
            Assert.Equal(SkinId, Assert.Single(part.AssetOwners).ArmorFormId);
            Assert.Equal(4u, armature.OwningArmorFlags);
            Assert.Equal(female, armature.EffectiveFemale);
            var slot = Assert.IsType<OriginalSkyrimEquipmentSlotResolution>(armature.EquipmentSlot);
            Assert.False(slot.IncludesLeftHand);
            Assert.Equal(zeroSlot ? 0u : (uint?)null, slot.EquipSlotFormId);
            Assert.Equal(terminal, Assert.Single(slot.Sources).FileLocalFormId);
        }
        Assert.Equal(new[] { local }, index.Armors[SkinId].AddonFormIds);
        Assert.Equal(middle, index.Armors[SkinId].TemplateArmorFormId);
        Assert.Equal(1u, index.Armors[SkinId].BipedFlags);
        Assert.Equal(new[] { second, first }, outfit.Select(part => part.SkyrimArmature!.AddonFormId));

        var nodes = appearance.AssetUses.Nodes.ToDictionary(node => node.Id);
        foreach (var mesh in nodes.Values.Where(node => node.Component is "equipment-mesh" or "skin-mesh"))
        {
            var armatureUse = nodes[Assert.Single(mesh.Parents)];
            Assert.Equal("MODL", armatureUse.Field);
            Assert.Equal(terminal, armatureUse.Owner!.FileLocalFormId);
            var terminalUse = nodes[Assert.Single(armatureUse.Parents)];
            Assert.Equal("template-replacement", terminalUse.Relation);
            Assert.Equal(terminal, terminalUse.Owner!.FileLocalFormId);
            var middleReference = nodes[Assert.Single(terminalUse.Parents)];
            Assert.Equal("TNAM", middleReference.Field);
            Assert.Equal(middle, middleReference.Owner!.FileLocalFormId);
            var middleUse = nodes[Assert.Single(middleReference.Parents)];
            Assert.Equal(middle, middleUse.Owner!.FileLocalFormId);
            var childReference = nodes[Assert.Single(middleUse.Parents)];
            Assert.Equal("TNAM", childReference.Field);
            Assert.Equal(SkinId, childReference.Owner!.FileLocalFormId);
            Assert.All(new[] { armatureUse, terminalUse, middleReference, middleUse, childReference }, node =>
            {
                Assert.Equal("MappedRecord", node.Owner!.Status);
                Assert.True(node.Owner.RecordOffset >= 0);
                Assert.Equal("Skyrim.esm", node.Owner.Plugin);
            });
        }
        Assert.All(nodes.Values.Where(node => node.Component == "equipment-slot"), node =>
            Assert.Equal(terminal, node.Owner!.FileLocalFormId));
        Assert.All(nodes.Values.Where(node => node.Component == "equipment"), node =>
            Assert.Equal(SkinId, node.Owner!.FileLocalFormId));
    }

    /// <summary>A bare TNAM child has no local slots or models until the native template replacement supplies them.</summary>
    [Fact]
    public void ArmorTemplateSuppliesMissingChildComponentsOnlyForSkyrim()
    {
        const uint parent = 0x01000A01, addonId = 0x01000C00;
        var child = Record("ARMO", SkinId, ("TNAM", UInt32(parent)));
        var index = Scan(BethesdaGame.Skyrim, BodyNpc(false, SkinId, 0), child,
            Armor(parent, 4, "BODT", [addonId]), Addon(addonId, RaceId, 4, "parent.nif", null));
        Assert.Equal(0u, index.Armors[SkinId].BipedFlags);
        Assert.Empty(index.Armors[SkinId].AddonFormIds);
        var issues = new List<string>();

        var part = Assert.Single(SkyrimNpcSourceResolver.ResolveSkin(index, index.Npcs[NpcId], null, issues));

        Assert.Empty(issues);
        Assert.Equal("meshes\\parent.nif", part.MeshPath);
        Assert.Equal(SkinId, part.SkyrimArmature!.ArmorFormId);
        Assert.Equal(4u, part.SkyrimArmature.OwningArmorFlags);
        Assert.DoesNotContain(SkinId, Scan(BethesdaGame.Oblivion, child).Armors.Keys);
        Assert.DoesNotContain(SkinId, Scan(BethesdaGame.FalloutNewVegas, child).Armors.Keys);
        Assert.DoesNotContain(SkinId, Scan(BethesdaGame.Skyrim, Record("ARMO", SkinId, ("TNAM", UInt32(0)))).Armors.Keys);
    }

    /// <summary>Unqualified TNAM chains are preview limitations and never fall back to the child's usable mesh.</summary>
    /// <param name="scenario">The unavailable, conflicting or cyclic physical source.</param>
    [Theory]
    [InlineData("missing")]
    [InlineData("wrong-type")]
    [InlineData("cycle")]
    [InlineData("self-cycle")]
    [InlineData("deleted-parent")]
    [InlineData("deleted-child")]
    [InlineData("ambiguous")]
    [InlineData("clamped")]
    public void ArmorTemplateSourceFailuresDoNotBorrowLocalAppearance(string scenario)
    {
        const uint parent = 0x01000A01, addonId = 0x01000C00;
        var childBytes = Armor(SkinId, 1, "BODT", [addonId], scenario == "self-cycle" ? SkinId : parent);
        var parentBytes = Armor(parent, 4, "BODT", [addonId], scenario == "cycle" ? SkinId : null);
        if (scenario == "deleted-parent") BinaryPrimitives.WriteUInt32LittleEndian(parentBytes.AsSpan(8), 0x20);
        if (scenario == "deleted-child") BinaryPrimitives.WriteUInt32LittleEndian(childBytes.AsSpan(8), 0x20);
        var records = new List<byte[]>
        {
            BodyNpc(false, SkinId, 0), childBytes,
            Addon(addonId, RaceId, 1, "usable-local.nif", "usable-local-f.nif")
        };
        if (scenario == "wrong-type") records.Add(HeadPart(parent, 1, "wrong-type.nif"));
        else if (scenario != "missing") records.Add(parentBytes);
        if (scenario == "ambiguous") records.Add(parentBytes);
        var index = Scan(BethesdaGame.Skyrim, records.ToArray());
        if (scenario == "clamped") index.StoredOwners[parent] = index.StoredOwners[parent] with { Status = "MappedWithClamp" };
        var issues = new List<string>();

        Assert.Empty(SkyrimNpcSourceResolver.ResolveSkin(index, index.Npcs[NpcId], null, issues));

        Assert.Contains("BMT cannot resolve Skyrim ARMO", Assert.Single(issues));
        Assert.Contains("template", issues[0]);
    }

    /// <summary>The bounded lookup accepts its final permitted source and rejects one additional ancestor.</summary>
    /// <param name="count">Number of records including the selected child.</param>
    /// <param name="accepted">Whether the chain is within the existing 16-record preview bound.</param>
    [Theory]
    [InlineData(16, true)]
    [InlineData(17, false)]
    public void ArmorTemplateTraversalIsBounded(int count, bool accepted)
    {
        const uint addonId = 0x01000C00;
        var records = new List<byte[]> { BodyNpc(false, SkinId, 0), Addon(addonId, RaceId, 4, "terminal.nif", null) };
        for (var i = 0; i < count; i++)
            records.Add(Armor(SkinId + (uint)i, 4, "BODT", [addonId],
                i + 1 < count ? SkinId + (uint)i + 1 : null));
        var index = Scan(BethesdaGame.Skyrim, records.ToArray());
        var issues = new List<string>();

        var parts = SkyrimNpcSourceResolver.ResolveSkin(index, index.Npcs[NpcId], null, issues);

        if (accepted) { Assert.Single(parts); Assert.Empty(issues); }
        else { Assert.Empty(parts); Assert.Contains("depth", Assert.Single(issues)); }
    }

    /// <summary>An empty retained terminal component replaces the child instead of retaining its local armatures.</summary>
    [Fact]
    public void EmptyTerminalArmaturesDoNotMergeWithChild()
    {
        const uint parent = 0x01000A01, addonId = 0x01000C00;
        var index = Scan(BethesdaGame.Skyrim, BodyNpc(false, SkinId, 0),
            Armor(SkinId, 1, "BODT", [addonId], parent), Armor(parent, 4, "BODT", [addonId]),
            Addon(addonId, RaceId, 1, "child.nif", null));
        // The scanner currently omits empty terminal records; exercise the resolver's replacement
        // contract with a retained source owner so future scanner support cannot reintroduce merging.
        index.Armors[parent] = new ArmoScanEntry { BipedFlags = 4, AddonFormIds = [] };
        var issues = new List<string>();

        Assert.Empty(SkyrimNpcSourceResolver.ResolveSkin(index, index.Npcs[NpcId], null, issues));

        Assert.Contains(issues, issue => issue.Contains("no authored armature", StringComparison.Ordinal));
        Assert.Equal(new[] { addonId }, index.Armors[SkinId].AddonFormIds);
    }

    /// <summary>Only the verified female-to-male ARMA fallback is admitted; male does not borrow female/world models.</summary>
    /// <param name="female">The sex whose explicit armature path is absent.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MissingModelUsesOnlyTheAuthoredFemaleToMaleFallback(bool female)
    {
        const uint outfitId = 0x01000B00;
        const uint addonId = 0x01000C00;
        var index = Scan(BethesdaGame.Skyrim, BodyNpc(female, null, outfitId), Race("male.nif", "female.nif"),
            Record("OTFT", outfitId, ("INAM", UInt32(SkinId))),
            Armor(SkinId, 1, "BODT", [addonId]),
            Addon(addonId, RaceId, 1, female ? "other-sex.nif" : null, female ? null : "other-sex.nif"));
        var appearance = new NpcAppearanceFactory(index).Build(NpcId, index.Npcs[NpcId], "Skyrim.esm");
        Assert.NotNull(appearance.EquippedItems);
        if (female)
        {
            Assert.Equal(@"meshes\other-sex.nif", Assert.Single(appearance.SkinParts).MeshPath);
            Assert.Equal(@"meshes\other-sex.nif", Assert.Single(appearance.EquippedItems).MeshPath);
            Assert.Equal("MaleModelPath", Assert.Single(appearance.EquippedItems[0].AssetOwners).Field);
            Assert.DoesNotContain(appearance.SourcePreparationIssues,
                issue => issue.Contains("selected sex", StringComparison.OrdinalIgnoreCase));
        }
        else
        {
            Assert.Empty(appearance.SkinParts);
            Assert.Empty(appearance.EquippedItems);
            Assert.Contains(appearance.SourcePreparationIssues,
                issue => issue.Contains("selected sex", StringComparison.OrdinalIgnoreCase));
        }
    }

    /// <summary>Authored template, weight-slider and texture overrides remain explicit unresolved source obligations.</summary>
    /// <param name="scenario">The raw source feature not yet prepared for full actor composition.</param>
    /// <param name="female">The selected sex for DNAM and texture-set fields.</param>
    [Theory]
    [InlineData("template", false)]
    [InlineData("slider", false)]
    [InlineData("slider", true)]
    [InlineData("texture", true)]
    public void UnpreparedBodySourceFeaturesRemainReported(string scenario, bool female)
    {
        const uint outfitId = 0x01000B00;
        const uint addonId = 0x01000C00;
        const uint unknown = 0x01000F00;
        var dnam = new byte[12]; // Skyrim ARMA priorities, male/female weight flags, sound and adjustment.
        if (scenario == "slider")
        {
            dnam[female ? 3 : 2] = 2;
        }
        var extraNpc = scenario == "template"
            ? new[] { ("TPLT", UInt32(unknown)), ("ACBS", Configuration(1)) }
            : Array.Empty<(string, byte[])>();
        var index = Scan(BethesdaGame.Skyrim,
            BodyNpc(female, null, outfitId, extraNpc), Race("male.nif", "female.nif"),
            Record("OTFT", outfitId, ("INAM", UInt32(SkinId))),
            Armor(SkinId, 1, "BOD2", [addonId], scenario == "template" ? unknown : null),
            Addon(addonId, RaceId, 1, "body-m.nif", "body-f.nif", dnam: dnam,
                femaleTexture: scenario == "texture" ? unknown : null));
        var addon = index.ArmorAddons[addonId];
        Assert.Equal(scenario == "slider" && !female, addon.MaleWeightSlider);
        Assert.Equal(scenario == "slider" && female, addon.FemaleWeightSlider);
        if (scenario == "texture")
        {
            Assert.Equal(unknown, addon.FemaleTextureSetFormId);
            Assert.Null(addon.MaleTextureSetFormId);
        }
        var appearance = new NpcAppearanceFactory(index).Build(NpcId, index.Npcs[NpcId], "Skyrim.esm");
        var obligation = scenario == "slider" ? "weight" : scenario;
        Assert.Contains(appearance.SourcePreparationIssues,
            issue => issue.Contains(obligation, StringComparison.OrdinalIgnoreCase));
        if (scenario == "template")
        {
            Assert.Equal(unknown, index.Npcs[NpcId].TemplateFormId);
            Assert.Equal((ushort)0x0001, index.Npcs[NpcId].TemplateFlags);
            Assert.Equal(unknown, index.Armors[SkinId].TemplateArmorFormId);
            var owner = index.Owner(NpcId, "NPC_");
            Assert.Equal("MappedRecord", owner.Status);
            Assert.Equal("NPC_", owner.Signature);
            Assert.Equal(NpcId, owner.FileLocalFormId);
            Assert.Empty(appearance.SkinParts);
            Assert.Contains(appearance.SourcePreparationIssues,
                issue => issue.Contains("NPC", StringComparison.Ordinal) && issue.Contains("template", StringComparison.Ordinal));
            Assert.Contains(appearance.SourcePreparationIssues,
                issue => issue.Contains("ARMO", StringComparison.Ordinal) && issue.Contains("template", StringComparison.Ordinal));
        }
        else
        {
            Assert.Single(appearance.SkinParts);
        }
    }

    /// <summary>Selected-sex RACE defaults retain raw indices while typed Face references and explicit NPC precedence select the source.</summary>
    [Fact]
    public void IndexedRaceDefaultsRetainSexOrderAndExplicitNpcFacePrecedence()
    {
        const uint femaleFace = 0x01000910;
        const uint maleFace = 0x01000911;
        var race = Record("RACE", RaceId,
            ("MNAM", []), ("ANAM", Text("male.nif")),
            ("FNAM", []), ("ANAM", Text("female.nif")),
            ("NAM0", []),
            ("MNAM", []), ("INDX", UInt32(29)), ("HEAD", UInt32(HairId)),
            ("INDX", UInt32(3)), ("HEAD", UInt32(maleFace)),
            ("FNAM", []), ("INDX", UInt32(51)), ("HEAD", UInt32(EyeId)),
            ("INDX", UInt32(8)), ("HEAD", UInt32(femaleFace)), ("NAM1", []));
        byte[][] sources =
        [
            race,
            Record("HDPT", femaleFace, ("PNAM", UInt32(1)), ("MODL", Text("default-female.nif")),
                ("NAM0", UInt32(1)), ("NAM1", Text("default-female.tri"))),
            HeadPart(maleFace, 1, "default-male.nif"),
            HeadPart(HairId, 3, "male-hair.nif"), HeadPart(EyeId, 2, "female-eyes.nif"),
            HeadPart(BrowId, 5, "npc-marks.nif"),
            Record("HDPT", FaceId, ("PNAM", UInt32(1)), ("MODL", Text("explicit-face.nif")),
                ("NAM0", UInt32(1)), ("NAM1", Text("explicit-face.tri")))
        ];
        var index = Scan(BethesdaGame.Skyrim, [Npc(true, BrowId), .. sources]);
        RaceHeadPartReference[] maleDefaults = [new(29, HairId), new(3, maleFace)];
        RaceHeadPartReference[] femaleDefaults = [new(51, EyeId), new(8, femaleFace)];
        Assert.Equal(maleDefaults, index.Races[RaceId].MaleHeadParts);
        Assert.Equal(femaleDefaults, index.Races[RaceId].FemaleHeadParts);
        Assert.False(index.Races[RaceId].HasMalformedHeadPartReferences);
        Assert.Equal("male.nif", index.Races[RaceId].MaleSkeletonModelPath);
        Assert.Equal("female.nif", index.Races[RaceId].FemaleSkeletonModelPath);

        var appearance = new NpcAppearanceFactory(index).Build(NpcId, index.Npcs[NpcId], "Skyrim.esm");
        Assert.Equal(femaleFace, appearance.BaseHeadPartFormId);
        Assert.Equal(@"meshes\default-female.nif", appearance.BaseHeadNifPath);
        Assert.Equal(@"meshes\default-female.tri", appearance.BaseHeadTriPath);
        Assert.Equal(femaleDefaults, appearance.DefaultHeadParts);
        Assert.Equal(new[] { BrowId, EyeId, femaleFace }, appearance.HeadParts.Select(part => part.FormId));
        foreach (var part in appearance.HeadParts)
        {
            Assert.Equal(part.FormId, part.Owner.FileLocalFormId);
            Assert.Equal("HDPT", part.Owner.Signature);
        }

        var explicitIndex = Scan(BethesdaGame.Skyrim, [Npc(true, FaceId, BrowId), .. sources]);
        var explicitAppearance = new NpcAppearanceFactory(explicitIndex)
            .Build(NpcId, explicitIndex.Npcs[NpcId], "Skyrim.esm");
        Assert.Equal(FaceId, explicitAppearance.BaseHeadPartFormId);
        Assert.Equal(@"meshes\explicit-face.nif", explicitAppearance.BaseHeadNifPath);
        Assert.Equal(@"meshes\explicit-face.tri", explicitAppearance.BaseHeadTriPath);
        Assert.Equal(femaleDefaults, explicitAppearance.DefaultHeadParts);
        Assert.Equal(new[] { FaceId, BrowId, EyeId, femaleFace },
            explicitAppearance.HeadParts.Select(part => part.FormId));

        var selected = new NpcAppearanceIndex { Game = BethesdaGame.Skyrim };
        NpcAppearanceSelection.Append(selected, index,
            id => (id >> 24) == 1 ? id + 0x02000000 : id);
        Assert.Equal(new RaceHeadPartReference[] { new(29, 0x03000901), new(3, 0x03000911) },
            selected.Races[0x03000801].MaleHeadParts);
        Assert.Equal(new RaceHeadPartReference[] { new(51, 0x03000903), new(8, 0x03000910) },
            selected.Races[0x03000801].FemaleHeadParts);
        Assert.Equal(femaleDefaults, index.Races[RaceId].FemaleHeadParts);

        for (var direction = 0; direction < 2; direction++)
        {
            var from = direction == 0 ? "MNAM" : "FNAM";
            var to = direction == 0 ? "FNAM" : "MNAM";
            var malformed = Scan(BethesdaGame.Skyrim, Record("RACE", RaceId,
                ("NAM0", []), (from, []), ("INDX", UInt32(7)), (to, []), ("HEAD", UInt32(femaleFace))))
                .Races[RaceId];
            Assert.True(malformed.HasMalformedHeadPartReferences);
            Assert.Empty(malformed.MaleHeadParts);
            Assert.Empty(malformed.FemaleHeadParts);
        }
    }

    /// <summary>Per-shape texture selection follows the effective model sex, including the authored female-to-male fallback.</summary>
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void ArmatureAlternatesFollowTheEffectiveModelSex(bool female, bool fallback)
    {
        const uint addonId = 0x01000C00, maleTexture = 0x01000D00, femaleTexture = 0x01000D01;
        var index = Scan(BethesdaGame.Skyrim, BodyNpc(female, SkinId, 0),
            Armor(SkinId, 4, "BOD2", [addonId]),
            Addon(addonId, RaceId, 4, "male.nif", fallback ? null : "female.nif", extra:
            [
                ("MO2S", Alternates(("MaleShape", maleTexture, 7), ("HiddenShape", 0u, 2))),
                ("MO3S", fallback ? new byte[] { 1, 0, 0, 0 } : Alternates(("FemaleShape", femaleTexture, 3)))
            ]),
            Record("TXST", maleTexture, ("TX00", Text("male.dds"))),
            Record("TXST", femaleTexture, ("TX00", Text("female.dds"))));
        var issues = new List<string>();

        var selected = Assert.Single(SkyrimNpcSourceResolver.ResolveSkin(index, index.Npcs[NpcId], null, issues));
        var armature = Assert.IsType<OriginalSkyrimArmature>(selected.SkyrimArmature);

        Assert.Empty(issues);
        Assert.Equal(female && !fallback, armature.EffectiveFemale);
        Assert.Equal(female && !fallback ? @"meshes\female.nif" : @"meshes\male.nif", selected.MeshPath);
        var first = armature.AlternateTextures[0];
        Assert.Equal(female && !fallback ? "FemaleShape" : "MaleShape", first.Key.ShapeName);
        Assert.Same(index.TextureSets[female && !fallback ? femaleTexture : maleTexture], first.Value);
        Assert.Single(armature.AlternateTextures);
    }

    /// <summary>A missing nonzero TXST is an issue; zero is skipped while built-in null texture 0x28 hides its geometry.</summary>
    [Fact]
    public void ArmatureAlternatesDistinguishMissingTextureFromNoOpAndNullTextureSet()
    {
        const uint addonId = 0x01000C00, missingTexture = 0x01000D00;
        var index = Scan(BethesdaGame.Skyrim, BodyNpc(false, SkinId, 0),
            Armor(SkinId, 4, "BOD2", [addonId]),
            Addon(addonId, RaceId, 4, "male.nif", null, extra:
            [("MO2S", Alternates(("Missing", missingTexture, 1), ("NoOp", 0u, 2), ("Hidden", 0x28u, 3)))]));
        var issues = new List<string>();

        var selected = Assert.Single(SkyrimNpcSourceResolver.ResolveSkin(index, index.Npcs[NpcId], null, issues));
        var armature = Assert.IsType<OriginalSkyrimArmature>(selected.SkyrimArmature);

        Assert.Contains($"TXST {missingTexture:X8}", Assert.Single(issues));
        var hide = Assert.Single(armature.AlternateTextures);
        Assert.Equal(new AlternateTextureEntry("Hidden", 0x28, 3), hide.Key);
        Assert.Null(hide.Value);
    }

    /// <summary>The wire no-op and built-in null texture are distinct and require no plugin TXST record.</summary>
    [Theory]
    [InlineData(0u, false)]
    [InlineData(0x28u, true)]
    public void ReservedAlternateTextureIdsDoNotRequirePluginTextureRecords(uint textureId, bool keepsOverride)
    {
        const uint addonId = 0x01000C00;
        var index = Scan(BethesdaGame.Skyrim, BodyNpc(false, SkinId, 0),
            Armor(SkinId, 4, "BOD2", [addonId]),
            Addon(addonId, RaceId, 4, "male.nif", null, extra:
            [("MO2S", Alternates(("Shape", textureId, 1)))]));
        var issues = new List<string>();

        var part = Assert.Single(SkyrimNpcSourceResolver.ResolveSkin(index, index.Npcs[NpcId], null, issues));
        var armature = Assert.IsType<OriginalSkyrimArmature>(part.SkyrimArmature);

        Assert.Empty(issues);
        if (keepsOverride)
        {
            var entry = Assert.Single(armature.AlternateTextures);
            Assert.Equal(new AlternateTextureEntry("Shape", 0x28, 1), entry.Key);
            Assert.Null(entry.Value);
        }
        else Assert.Empty(armature.AlternateTextures);
    }

    /// <summary>Rebasing preserves reserved IDs and uses the selected TXST rather than an unrebased or earlier source record.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SelectionRebasesArmatureAlternatesAndRetainsUnavailableOwnerIssues(bool ownerAvailable)
    {
        const uint addonId = 0x01000C00, textureId = 0x01000D00, mappedTexture = 0x03000D00;
        var original = Scan(BethesdaGame.Skyrim, BodyNpc(false, SkinId, 0),
            Armor(SkinId, 4, "BOD2", [addonId]),
            Addon(addonId, RaceId, 4, "male.nif", "female.nif", extra:
            [
                ("MO2S", Alternates(("Shape", textureId, 7), ("NoOp", 0u, 2), ("Hidden", 0x28u, 3))),
                ("MO3S", Alternates(("FemaleShape", textureId, 9)))
            ]), Record("TXST", textureId, ("TX00", Text("earlier.dds"))));
        var selected = new NpcAppearanceIndex { Game = BethesdaGame.Skyrim };
        selected.TextureSets[textureId] = new TextureSetRecord { FormId = textureId, DiffuseTexture = "unrebased-decoy.dds" };
        var checkedReferences = new List<uint>();
        NpcAppearanceSelection.Append(selected, original, id => id is 0 or 0x28 ? 0xDEAD0000u : (id >> 24) == 1 ? id + 0x02000000 : id,
            id => { checkedReferences.Add(id); return ownerAvailable || id != textureId; });
        var winner = new TextureSetRecord { FormId = mappedTexture, DiffuseTexture = "selected-override.dds" };
        selected.TextureSets[mappedTexture] = winner;
        var issues = new List<string>();

        var part = Assert.Single(SkyrimNpcSourceResolver.ResolveSkin(selected, selected.Npcs[0x03000800], null, issues));
        var armature = Assert.IsType<OriginalSkyrimArmature>(part.SkyrimArmature);

        Assert.Equal(new AlternateTextureEntry("Shape", mappedTexture, 7), armature.AlternateTextures[0].Key);
        Assert.Same(winner, armature.AlternateTextures[0].Value);
        Assert.Equal(2, armature.AlternateTextures.Count);
        Assert.Equal(0x28u, armature.AlternateTextures[1].Key.TextureSetFormId);
        Assert.Null(armature.AlternateTextures[1].Value);
        Assert.Equal(0u, selected.ArmorAddons[0x03000C00].MaleAlternateTextures[1].TextureSetFormId);
        Assert.Equal(0x28u, selected.ArmorAddons[0x03000C00].MaleAlternateTextures[2].TextureSetFormId);
        Assert.Equal(mappedTexture, Assert.Single(selected.ArmorAddons[0x03000C00].FemaleAlternateTextures).TextureSetFormId);
        Assert.Equal(textureId, original.ArmorAddons[addonId].MaleAlternateTextures[0].TextureSetFormId);
        Assert.Equal("earlier.dds", original.TextureSets[textureId].DiffuseTexture);
        Assert.DoesNotContain(0u, checkedReferences);
        Assert.DoesNotContain(0x28u, checkedReferences);
        if (ownerAvailable) Assert.Empty(issues);
        else Assert.Contains("owner is unavailable", Assert.Single(issues));
    }

    /// <summary>Malformed declarations stay visible at preparation instead of borrowing the other sex's valid list.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MalformedSelectedArmatureAlternatesReachPreparationIssues(bool female)
    {
        const uint addonId = 0x01000C00;
        var valid = Alternates(("Hidden", 0u, 2));
        var index = Scan(BethesdaGame.Skyrim, BodyNpc(female, SkinId, 0),
            Armor(SkinId, 4, "BOD2", [addonId]),
            Addon(addonId, RaceId, 4, "male.nif", "female.nif", extra:
            [("MO2S", female ? valid : valid[..^1]), ("MO3S", female ? valid[..^1] : valid)]));
        var issues = new List<string>();

        var part = Assert.Single(SkyrimNpcSourceResolver.ResolveSkin(index, index.Npcs[NpcId], null, issues));

        Assert.Empty(Assert.IsType<OriginalSkyrimArmature>(part.SkyrimArmature).AlternateTextures);
        Assert.Contains(female ? "MO3S" : "MO2S", Assert.Single(issues));
    }

    /// <summary>Builds literal PC alternate-texture payloads without invoking the production parser or writer.</summary>
    private static byte[] Alternates(params (string Name, uint Texture, int Index)[] entries)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream, Encoding.ASCII, leaveOpen: true);
        writer.Write((uint)entries.Length);
        foreach (var entry in entries)
        {
            var name = Encoding.ASCII.GetBytes(entry.Name);
            writer.Write(name.Length);
            writer.Write(name);
            writer.Write(entry.Texture);
            writer.Write(entry.Index);
        }
        return stream.ToArray();
    }

    /// <summary>Uses literal records and retained offsets through the real analyzed-index source path.</summary>
    private static NpcAppearanceIndex Scan(BethesdaGame game, params byte[][] records)
    {
        var descriptors = new List<DetectedMainRecord>();
        var offset = 0;
        foreach (var record in records)
        {
            descriptors.Add(new DetectedMainRecord(Encoding.ASCII.GetString(record, 0, 4),
                BinaryPrimitives.ReadUInt32LittleEndian(record.AsSpan(4)), BinaryPrimitives.ReadUInt32LittleEndian(record.AsSpan(8)),
                BinaryPrimitives.ReadUInt32LittleEndian(record.AsSpan(12)), offset, false) { HeaderSize = 24 });
            offset += record.Length;
        }

        var bytes = records.SelectMany(record => record).ToArray();
        return NpcAppearanceIndexBuilder.Build(new ByteArrayMemoryAccessor(bytes), bytes.LongLength,
            descriptors, false, game, cancellationToken: TestContext.Current.CancellationToken);
    }

    private static byte[] Npc(bool female, params uint[] headParts)
    {
        var fields = new List<(string sig, byte[] data)>
        {
            ("EDID", Text("AuthoredActor")), ("RNAM", UInt32(RaceId)), ("ACBS", UInt32(female ? 1u : 0u))
        };
        fields.AddRange(headParts.Select(id => ("PNAM", UInt32(id))));
        return Record("NPC_", NpcId, fields.ToArray());
    }

    /// <summary>An actor configuration (ACBS) with the template flags at offset 18.</summary>
    private static byte[] Configuration(ushort templateFlags, bool female = false)
    {
        var bytes = new byte[24];
        bytes[0] = female ? (byte)1 : (byte)0;
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(18), templateFlags);
        return bytes;
    }

    private static byte[] BehaviorRace(params (string sig, byte[] data)[] projectFields) => Record("RACE", RaceId,
        [("MNAM", []), ("ANAM", Text(@"skeletons\male.nif")),
            ("FNAM", []), ("ANAM", Text(@"skeletons\female.nif")),
            ("MODL", Text("before-section-decoy.hkx")), ("NAM2", []), .. projectFields]);

    private static byte[] Race(string? male, string? female)
    {
        var fields = new List<(string sig, byte[] data)>
        {
            ("EDID", Text("AuthoredRace")), ("WNAM", UInt32(SkinId)),
            ("ANAM", Text("unmarked-decoy.nif")), ("MNAM", [])
        };
        if (male != null)
        {
            fields.Add(("ANAM", Text(male)));
        }
        fields.Add(("FNAM", []));
        if (female != null)
        {
            fields.Add(("ANAM", Text(female)));
        }
        fields.Add(("MODL", Text("not-a-skeleton.nif")));
        return Record("RACE", RaceId, fields.ToArray());
    }

    private static byte[] BodyNpc(bool female, uint? skin, uint outfit,
        params (string sig, byte[] data)[] extra)
    {
        var fields = new List<(string sig, byte[] data)>
        {
            ("EDID", Text("BodyActor")), ("RNAM", UInt32(RaceId)), ("ACBS", UInt32(female ? 1u : 0u)),
            ("DOFT", UInt32(outfit)), ("NAM7", Float32(37.5f))
        };
        if (skin.HasValue)
        {
            fields.Add(("WNAM", UInt32(skin.Value)));
        }
        fields.AddRange(extra);
        return Record("NPC_", NpcId, fields.ToArray());
    }

    private static byte[] Armor(uint id, uint flags, string biped, uint[] addons, uint? template = null, uint? equipmentSlot = null)
    {
        var fields = new List<(string sig, byte[] data)>
        {
            (biped, Biped(flags, biped)), ("MOD2", Text("world-decoy.nif"))
        };
        fields.AddRange(addons.Select(addon => ("MODL", UInt32(addon))));
        if (template.HasValue)
        {
            fields.Add(("TNAM", UInt32(template.Value)));
        }
        if (equipmentSlot.HasValue) fields.Add(("ETYP", UInt32(equipmentSlot.Value)));
        return Record("ARMO", id, fields.ToArray());
    }

    private static byte[] Addon(uint id, uint race, uint flags, string? male, string? female,
        uint[]? additionalRaces = null, byte[]? dnam = null, uint? femaleTexture = null,
        (string sig, byte[] data)[]? extra = null)
    {
        var fields = new List<(string sig, byte[] data)>
        {
            ("BOD2", Biped(flags, "BOD2")), ("RNAM", UInt32(race))
        };
        if (male != null)
        {
            fields.Add(("MOD2", Text(male)));
        }
        if (female != null)
        {
            fields.Add(("MOD3", Text(female)));
        }
        fields.AddRange((additionalRaces ?? []).Select(additional => ("MODL", UInt32(additional))));
        if (dnam != null)
        {
            fields.Add(("DNAM", dnam));
        }
        if (femaleTexture.HasValue)
        {
            fields.Add(("NAM1", UInt32(femaleTexture.Value)));
        }
        fields.AddRange(extra ?? []);
        return Record("ARMA", id, fields.ToArray());
    }

    private static byte[] Biped(uint flags, string signature)
    {
        var bytes = new byte[signature == "BODT" ? 12 : 8];
        BinaryPrimitives.WriteUInt32LittleEndian(bytes, flags);
        return bytes;
    }

    private static byte[] Packed(params uint[] ids) => ids.SelectMany(UInt32).ToArray();

    private static byte[] Float32(float value)
    {
        var bytes = new byte[4];
        BinaryPrimitives.WriteSingleLittleEndian(bytes, value);
        return bytes;
    }

    private static byte[] HeadPart(uint id, uint type, string model) => Record("HDPT", id,
        ("MODL", Text(model)), ("PNAM", UInt32(type)));

    private static byte[] Record(string signature, uint id, params (string sig, byte[] data)[] fields) =>
        EsmTestRecordBuilder.BuildRecordWithSubrecordsLE(signature, id, fields);

    private static byte[] Text(string value) => EsmTestRecordBuilder.NullTermString(value);

    private static byte[] UInt32(uint value)
    {
        var bytes = new byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(bytes, value);
        return bytes;
    }
}
