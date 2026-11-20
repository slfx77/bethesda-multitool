using BethesdaMultitool.Core.EsmView.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;

namespace BethesdaMultitool.Tests.Core.EsmView.Dialogue;

/// <summary>
///     STORY-OB's synthetic Oblivion dialogue: the owner's example, Heirloom (Oblivion.esm 0x00035680, quest Newheim's
///     Flagon with stages 22, 33 and 95 (its FormID here is synthetic), speaker Newheim the Portly 0x00035740) with its
///     three responses as stored (measured by STORY-OB/tools/ob_story_print.py: 0x00002E56 tests GetItemCount == 95 and
///     no stage, 0x00002E5A GetStage == 33, 0x00002E91 GetStage == 0), and condition builders by Oblivion's function
///     indexes (GetStage 58, GetStageDone 59, GetItemCount 47, GetIsID 72: the indexes the Oblivion table names).
/// </summary>
internal static class StoryOrderFixtures
{
    internal const ushort GetStage = 58;
    internal const ushort GetStageDone = 59;
    internal const ushort GetItemCount = 47;
    internal const ushort GetIsId = 72;

    internal const uint Flagon = 0x00035681;
    internal const uint Newheim = 0x00035740;
    internal const uint HeirloomTopic = 0x00035680;

    internal const string Thanks = "I can't thank you enough for returning it, friend.";
    internal const string GotIt = "Ah, you've got it! Thank the gods!";
    internal const string TookIt = "Took my flagon, they did!";

    /// <summary>The comparison operators by their CTDA type bits (type >> 5).</summary>
    internal const int Equal = 0, NotEqual = 1, Greater = 2, GreaterOrEqual = 3, Less = 4, LessOrEqual = 5;

    /// <summary>Newheim's Flagon's stored stages.</summary>
    internal static readonly int[] FlagonStages = [22, 33, 95];

    /// <summary>One CTDA: the operator in the type's top three bits, OR in bit 0x01, a global in bit 0x04.</summary>
    internal static DialogueCondition Condition(ushort function, int op, float value, uint parameter1,
        uint parameter2 = 0, bool or = false, bool global = false) =>
        new()
        {
            Type = (byte)((op << 5) | (or ? 0x01 : 0) | (global ? 0x04 : 0)),
            ComparisonValue = value,
            FunctionIndex = function,
            Parameter1 = parameter1,
            Parameter2 = parameter2
        };

    /// <summary>A response of <paramref name="quest" /> said by <paramref name="speaker" /> (null: unnamed).</summary>
    internal static InfoDialogueNode Node(uint formId, string text, uint? quest, uint? speaker,
        params DialogueCondition[] conditions) =>
        new()
        {
            Info = new DialogueRecord
            {
                FormId = formId,
                TopicFormId = HeirloomTopic,
                QuestFormId = quest,
                SpeakerFormId = speaker,
                Responses = [new DialogueResponse { Text = text }],
                Conditions = [.. conditions]
            }
        };

    /// <summary>Heirloom's three responses in stored order: 0x2E56, 0x2E5A, 0x2E91.</summary>
    internal static InfoDialogueNode[] Heirloom() =>
    [
        Node(0x2E56, Thanks, Flagon, Newheim, Condition(GetItemCount, Equal, 95, 0x00035750),
            Condition(GetIsId, Equal, 1, Newheim)),
        Node(0x2E5A, GotIt, Flagon, Newheim, Condition(GetStage, Equal, 33, Flagon),
            Condition(GetIsId, Equal, 1, Newheim)),
        Node(0x2E91, TookIt, Flagon, Newheim, Condition(GetStage, Equal, 0, Flagon),
            Condition(GetIsId, Equal, 1, Newheim))
    ];

    /// <summary>
    ///     A 3-CYCLE (fix list S5), one speaker of Newheim's Flagon, stored A (GetStage == 33), B (no stage test), C
    ///     (GetStage == 22). By hand: the keyed lines are A and C, B is stored between them, so B follows A, the line
    ///     stored before it; by key C (22) comes before A (33): story order C, A, B, the stored positions 2, 0, 1 (rows
    ///     3, 1, 2 in stored numbers). Its inverse, 1, 2, 0, is what a permutation read the wrong way gives; Heirloom
    ///     (a reversal) is its own inverse and cannot tell them apart.
    /// </summary>
    internal static InfoDialogueNode[] Cycle() =>
    [
        Node(0x3001, "Line A.", Flagon, Newheim, Condition(GetStage, Equal, 33, Flagon)),
        Node(0x3002, "Line B.", Flagon, Newheim, Condition(GetItemCount, Greater, 0, 0x00035750)),
        Node(0x3003, "Line C.", Flagon, Newheim, Condition(GetStage, Equal, 22, Flagon))
    ];

    /// <summary>
    ///     Three lines of Newheim that test no stage (GetItemCount and GetIsID only): none can be ordered by its own
    ///     quest's stages, so the no-key note is true by its words (fix list S2).
    /// </summary>
    internal static InfoDialogueNode[] NoStageTests() =>
    [
        Node(0x4001, "First.", Flagon, Newheim, Condition(GetItemCount, Equal, 95, 0x00035750),
            Condition(GetIsId, Equal, 1, Newheim)),
        Node(0x4002, "Second.", Flagon, Newheim, Condition(GetIsId, Equal, 1, Newheim)),
        Node(0x4003, "Third.", Flagon, Newheim, Condition(GetItemCount, Greater, 0, 0x00035750))
    ];

    /// <summary>
    ///     The topic node of <paramref name="nodes" /> (Heirloom's id and name; kind 0, a topic the player picks).
    /// </summary>
    internal static TopicDialogueNode Topic(params InfoDialogueNode[] nodes) =>
        new()
        {
            Topic = new DialogTopicRecord { FormId = HeirloomTopic, EditorId = "heirloom", TopicType = 0 },
            TopicFormId = HeirloomTopic,
            TopicName = "heirloom",
            InfoChain = [.. nodes]
        };

    /// <summary>Newheim's Flagon's stages as the scales a parse gives.</summary>
    internal static QuestStageScales FlagonScales(params (uint Quest, int[] Stages)[] more)
    {
        var quests = new List<(uint Quest, IEnumerable<int> Stages)> { (Flagon, FlagonStages) };
        quests.AddRange(more.Select(entry => (entry.Quest, (IEnumerable<int>)entry.Stages)));
        return QuestStageScales.From(quests);
    }

    /// <summary>The FormIDs of <paramref name="nodes" /> in their order.</summary>
    internal static uint[] Ids(IEnumerable<InfoDialogueNode> nodes) => [.. nodes.Select(node => node.Info.FormId)];
}
