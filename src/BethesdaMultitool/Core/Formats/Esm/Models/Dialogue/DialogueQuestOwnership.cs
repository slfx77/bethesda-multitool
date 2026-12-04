using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;

/// <summary>
///     Which quest a dialogue line belongs to, per game. An INFO's own quest (QSTI: Oblivion, Fallout 3, New Vegas)
///     always wins. Skyrim, Fallout 4 and Fallout 76 INFO records carry no quest field (their xEdit INFO
///     definitions have none; DIAL has QNAM), so a line structurally attached to its topic takes the topic's QNAM.
///     That last rule is ours: no executable was read for it (Skyrim since 2026-10-27, Fallout 4 and Fallout 76
///     since QUEST-BROWSE). In Starfield.esm every INFO is a child of a DIAL whose QNAM resolves to a QUST.
/// </summary>
internal static class DialogueQuestOwnership
{
    /// <summary>Whether the game's INFO takes its topic's quest (DIAL QNAM) when it has none of its own.</summary>
    internal static bool InfoTakesTopicQuest(BethesdaGame game) =>
        game is BethesdaGame.Skyrim or BethesdaGame.Fallout4 or BethesdaGame.Fallout76 or BethesdaGame.Starfield;

    /// <summary>
    ///     The topic whose QNAM its lines inherit, or null (another game, a synthetic or record-less topic).
    /// </summary>
    internal static TopicDialogueNode? InheritanceParent(TopicDialogueNode topic, BethesdaGame game) =>
        InfoTakesTopicQuest(game) && topic.TopicFormId != 0 && topic.Topic?.FormId == topic.TopicFormId
            ? topic
            : null;

    /// <summary>The quest the viewer files a line under: its own, else the inheritance parent's QNAM.</summary>
    internal static uint? EffectiveQuest(InfoDialogueNode info, TopicDialogueNode? inheritanceParent)
    {
        if (info.Info.QuestFormId is > 0)
        {
            return info.Info.QuestFormId;
        }

        if (inheritanceParent is not null && info.Info.TopicFormId == inheritanceParent.TopicFormId)
        {
            return inheritanceParent.Topic?.QuestFormId;
        }

        return info.Info.QuestFormId;
    }

    /// <summary>Resolves a line against the parent topic in the current collection.</summary>
    internal static uint? EffectiveQuest(DialogueRecord info, IReadOnlyDictionary<uint, DialogTopicRecord> topics,
        BethesdaGame game)
    {
        if (info.QuestFormId is > 0 || !InfoTakesTopicQuest(game) || info.TopicFormId is not > 0)
        {
            return info.QuestFormId;
        }

        return topics.GetValueOrDefault(info.TopicFormId.Value)?.QuestFormId;
    }

    /// <summary>The quest an INFO takes from its topic, only when it has none of its own; else null.</summary>
    internal static uint? TopicQuestFor(DialogueRecord info, TopicDialogueNode? topic, BethesdaGame game)
    {
        if (info.QuestFormId is > 0 || topic is null || InheritanceParent(topic, game) is not { } parent ||
            info.TopicFormId != parent.TopicFormId)
        {
            return null;
        }

        return parent.Topic?.QuestFormId is > 0 ? parent.Topic.QuestFormId : null;
    }
}
