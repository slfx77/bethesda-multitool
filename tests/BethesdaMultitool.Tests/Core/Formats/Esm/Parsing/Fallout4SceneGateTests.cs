using BethesdaMultitool.Core.Games;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.Parsing;

/// <summary>
///     F4-SCENE-READ test 12, PER GAME: the INFO's own Fallout 4 data is gated on
///     <see cref="BethesdaGame.Fallout4" /> (the game value, never a family). Fallout 76 runs the same extractor
///     (IDialogueExtractor.cs: <c>Fallout4 or Fallout76</c>) and shares the prompt, the shared INFO, the topic's
///     subtype and flags and the scene layout, measured in its master (Fallout76MasterRetailTests); its program is not
///     read and its ENAM flags have other names, so it keeps data of its own (Fallout76SceneTests) and the rest stays
///     Fallout 4's. The Fallout 4 half is the control: the same bytes do give
///     the reads there, so the Fallout 76 half cannot pass on bytes that never held them.
/// </summary>
public sealed class Fallout4SceneGateTests
{
    /// <summary>
    ///     The sample plugin under Fallout 76: the prompt, the shared INFO and the DIAL subtype and flag byte as in
    ///     Fallout 4, but no Fallout 4 INFO data (ENAM's three-bit remap only). Under Fallout 4 (the control) all of
    ///     them. Near miss: the Fallout 4 flags applied to Fallout 76.
    /// </summary>
    [Fact]
    public void Fallout76_SharesTheInfoFields_ButNotFallout4sOwnData()
    {
        var fallout76 = Fallout4ScenePluginBytes.SamplePlugin(BethesdaGame.Fallout76);
        var fallout4 = Fallout4ScenePluginBytes.SamplePlugin(BethesdaGame.Fallout4);

        var shared76 = Assert.Single(fallout76.Dialogues, info => info.FormId == 0x01000A30);
        var shared4 = Assert.Single(fallout4.Dialogues, info => info.FormId == 0x01000A30);
        var flagged76 = Assert.Single(fallout76.Dialogues, info => info.FormId == 0x01000A13);
        var flagged4 = Assert.Single(fallout4.Dialogues, info => info.FormId == 0x01000A13);
        var topic76 = Assert.Single(fallout76.DialogTopics, topic => topic.FormId == 0x01000913);
        var topic4 = Assert.Single(fallout4.DialogTopics, topic => topic.FormId == 0x01000913);

        // Control: the Fallout 4 reads are there for Fallout 4.
        Assert.Equal("Hi", shared4.PromptText);
        Assert.Equal(0x01000A03u, shared4.SharedInfoFormId);
        Assert.Equal((ushort)0x0005, flagged4.Fallout4!.Flags);
        Assert.Null(flagged4.Fallout76);
        Assert.Equal("SCEN", topic4.Subtype4CC);
        Assert.Equal((byte)0x01, topic4.TopicFlags);
        Assert.True(Assert.Single(fallout4.Scenes).IsPlayerDialogueScene);

        // Fallout 76.
        Assert.Equal("Hi", shared76.PromptText);
        Assert.Equal(0x01000A03u, shared76.SharedInfoFormId);
        Assert.Null(shared76.Fallout4);
        Assert.Null(flagged76.Fallout4);
        Assert.Equal(0x0005u, flagged76.Fallout76!.Flags);
        Assert.Equal((byte)0x04, flagged76.InfoFlags);
        Assert.Equal(flagged4.InfoFlags, flagged76.InfoFlags);
        Assert.Equal("SCEN", topic76.Subtype4CC);
        Assert.Equal((byte)0x01, topic76.TopicFlags);
        Assert.Equal(topic4.TopicType, topic76.TopicType);
        Assert.False(Assert.Single(fallout76.Scenes).IsPlayerDialogueScene);
    }
}
