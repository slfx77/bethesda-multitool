using BethesdaMultitool.CLI.Commands.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue.Scenes;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.Parsing;

[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class StarfieldSceneRetailTests
{
    [Fact]
    public async Task InstalledMasterPreservesSceneLayoutActorAliasesAndVariableChoices()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var esm = RealAssetPaths.Masters.Starfield();
        Assert.SkipUnless(esm is not null, RealAssetPaths.SkipMessage("Starfield.esm"));
        Assert.SkipUnless(new FileInfo(esm).Length == 1_457_098_709, "The measured Starfield master is required.");
        var result = await RealAssetEsmCache.LoadAloneAsync(esm, TestContext.Current.CancellationToken);
        var records = result.Records;
        Assert.Equal(7613, records.Scenes.Count);
        Assert.Equal(32879, records.Scenes.Sum(scene => scene.Phases.Count));
        Assert.Equal(3467, records.Scenes.Sum(scene => scene.Phases.Sum(phase => phase.StartConditions.Count)));
        Assert.Equal(734, records.Scenes.Sum(scene => scene.Phases.Sum(phase => phase.CompletionConditions.Count)));
        Assert.Equal(13915, records.Scenes.Sum(scene => scene.Actors.Count));
        Assert.Equal(9915, records.Scenes.Sum(scene => scene.Actors.Count(actor => actor.AliasName is not null)));

        var actions = records.Scenes.SelectMany(scene => scene.Actions).ToList();
        Assert.Equal(36290, actions.Count);
        Assert.Equal(31602, actions.Count(action => action.AliasName is not null));
        Assert.Equal(634, actions.Count(action => action.Type == SceneActionType.Radio));
        Assert.Equal(5379, actions.Count(action => action.Type == SceneActionType.PlayerDialogue));
        Assert.Equal(20797, actions.Sum(action => action.StarfieldChoices.Count));
        Assert.Equal(21, actions.Max(action => action.StarfieldChoices.Count));
        var scene = Assert.Single(records.Scenes, item => item.FormId == 0x5B8A);
        Assert.Equal(0x2FAEu, scene.QuestFormId);
        var barrett = Assert.Single(scene.Actions, item => item.StarfieldChoices.Count == 5);
        Assert.Equal("Barrett", barrett.AliasName);
        Assert.Equal(0xC5A5u, barrett.StarfieldChoices[^1].PlayerTopicFormId);
        Assert.Equal(0xC5A4u, barrett.StarfieldChoices[^1].NpcTopicFormId);
        var lines = DialogueSceneCommand.Lines(records, "0x5B8A", out var found);
        Assert.True(found);
        Assert.Contains("    Choice 5", lines);
        Assert.Contains(lines, line => line.Contains("NPC 0000C5A4", StringComparison.Ordinal));
    }
}
