using BethesdaMultitool.Core.Formats.Esm.Models.Records.Character;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Appearance.Scanning;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Ui;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Npc;

public sealed class NpcBrowserDmpActorListTests
{
    [Fact]
    public void AddingAMasterKeepsOnlyCapturedCreaturesAndFillsMissingArt()
    {
        var donor = CreateCreature("RetailName", "Retail name", 0);
        var captured = CreatureRecordScanner.FromDump([
            new CreatureRecord { FormId = 1, EditorId = "BetaName", CreatureType = 2 },
            new CreatureRecord
            {
                FormId = 2, ModelPath = @"meshes\beta\skeleton.nif",
                ModelFilesRaw = "body.nif\0"u8.ToArray(), AnimationFilesRaw = []
            },
            new CreatureRecord { FormId = 3, EditorId = "OnlyInTheDump" }
        ], new Dictionary<uint, CreatureScanEntry> { [1] = donor, [2] = donor, [4] = donor });

        Assert.Equal(new uint[] { 1, 2, 3 }, captured.Keys.Order());
        Assert.Equal("BetaName", captured[1].EditorId);
        Assert.Equal(2, captured[1].CreatureType);
        Assert.Equal(donor.ResolveBodyModelPath(), captured[1].ResolveBodyModelPath());
        Assert.Equal(@"meshes\beta\body.nif", captured[2].ResolveBodyModelPath());
        Assert.Empty(captured[2].AnimationPaths!);
        Assert.Null(captured[3].ResolveBodyModelPath());
        Assert.Empty(CreatureRecordScanner.FromDump([], new Dictionary<uint, CreatureScanEntry> { [4] = donor }));
    }

    [Fact]
    public void BuildDmpActorList_CombinesRuntimeNpcsWithGameAwareCompanionEsmCreatures()
    {
        var runtimeNpcs = new Dictionary<uint, NpcAppearance>
        {
            [0x00001234] = new()
            {
                NpcFormId = 0x00001234,
                EditorId = "RuntimeNpc",
                FullName = "Runtime NPC",
                IsFemale = true
            }
        };
        var creatures = new Dictionary<uint, CreatureScanEntry>
        {
            [0x0002B19A] = CreateCreature("CreatureDaedroth", "Daedroth", 1)
        };

        var actors = NpcBrowserService.BuildDmpActorList(
            runtimeNpcs,
            creatures,
            BethesdaGame.Oblivion,
            false);

        Assert.Equal(2, actors.Count);
        var npc = Assert.Single(actors, static actor => !actor.IsCreature);
        Assert.Equal("RuntimeNpc", npc.EditorId);
        Assert.True(npc.IsFemale);

        var creature = Assert.Single(actors, static actor => actor.IsCreature);
        Assert.Equal("Daedra", creature.CreatureTypeName);
        Assert.Equal(@"meshes\creatures\daedroth\daedroth.nif", creature.ModelPath);
    }

    [Fact]
    public void BuildDmpActorList_WithNoRuntimeNpcs_StillProducesSelectableEsmCreature()
    {
        var creatures = new Dictionary<uint, CreatureScanEntry>
        {
            [0x0002B19A] = CreateCreature("CreatureDaedroth", "Daedroth", 1)
        };

        var actors = NpcBrowserService.BuildDmpActorList(
            new Dictionary<uint, NpcAppearance>(),
            creatures,
            BethesdaGame.Oblivion,
            false);

        var creature = Assert.Single(actors);
        Assert.True(creature.IsCreature);

        var selection = NpcStartupActorSelector.Resolve(actors, "CreatureDaedroth");
        Assert.True(selection.IsResolved);
        Assert.Same(creature, selection.Actor);
        Assert.Equal("Daedra", creature.CreatureTypeName);
        Assert.Equal(@"meshes\creatures\daedroth\daedroth.nif", creature.ModelPath);
    }

    [Fact]
    public void BuildDmpActorList_NamedOnlyFiltersBothRuntimeAndCompanionFamilies()
    {
        var runtimeNpcs = new Dictionary<uint, NpcAppearance>
        {
            [1] = new() { NpcFormId = 1, EditorId = "UnnamedRuntimeNpc" }
        };
        var creatures = new Dictionary<uint, CreatureScanEntry>
        {
            [2] = CreateCreature("UnnamedCreature", null, 0),
            [3] = CreateCreature("NamedCreature", "Named Creature", 0)
        };

        var actors = NpcBrowserService.BuildDmpActorList(
            runtimeNpcs,
            creatures,
            BethesdaGame.Oblivion,
            true);

        Assert.Equal("NamedCreature", Assert.Single(actors).EditorId);
    }

    private static CreatureScanEntry CreateCreature(
        string editorId,
        string? fullName,
        byte creatureType)
    {
        return new CreatureScanEntry(
            editorId,
            fullName,
            @"meshes\creatures\daedroth\skeleton.nif",
            ["daedroth.nif"],
            null,
            null,
            creatureType);
    }
}
