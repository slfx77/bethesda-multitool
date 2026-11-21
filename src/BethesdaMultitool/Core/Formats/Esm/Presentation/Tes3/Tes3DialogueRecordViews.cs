using System.Globalization;
using BethesdaMultitool.Core.EsmView.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using BethesdaMultitool.Core.Formats.Tes3;
using BethesdaMultitool.Core.Ui;
using static BethesdaMultitool.Core.Formats.Esm.Presentation.RecordDetailHelpers;

namespace BethesdaMultitool.Core.Formats.Esm.Presentation.Tes3;

/// <summary>The editor-id index and the merged dialogue of one record collection, both cached with it.</summary>
internal sealed record Tes3DialogueContext(Tes3IdIndex Ids, Tes3DialogueView Dialogue)
{
    /// <summary>The plugin file of each load stamp, where the merge registered them (Tes3PluginNames).</summary>
    internal IReadOnlyList<string>? PluginNames { get; init; }

    internal static Tes3DialogueContext For(RecordCollection records)
    {
        return new Tes3DialogueContext(Tes3IdIndex.For(records), Tes3DialogueTreeBuilder.For(records))
        {
            PluginNames = Tes3PluginNames.Get(records)
        };
    }

    /// <summary>The plugin file a synthetic FormID was stamped from, else "load index N".</summary>
    internal string PluginOf(uint formId)
    {
        var stamp = (int)(formId >> 24);
        return PluginNames is { } names && stamp < names.Count
            ? names[stamp]
            : string.Create(CultureInfo.InvariantCulture, $"load index {stamp}");
    }
}

/// <summary>
///     The Morrowind views of a DIAL (its merged topic and responses) and of an INFO: its filters with links, its
///     SCVR conditions decoded beside the stored string, the result script verbatim, the Choice steps, the journal
///     entries it writes, the topics it adds and the topics its text names. The Dialogue tab's detail panel shows
///     the same INFO model, flattened (<see cref="Flatten" />).
/// </summary>
internal static class Tes3DialogueRecordViews
{
    internal const int MaxListedResponses = 200;

    /// <summary>The label of the Responses section's row that counts the responses not listed.</summary>
    internal const string NotListedLabel = "Not listed";

    private const int CutLength = 80;

    internal static RecordDetailModel BuildTopic(GenericEsmRecord dial, RecordCollection records)
    {
        var context = Tes3DialogueContext.For(records);
        var node = context.Dialogue.FindTopic(dial.EditorId);
        var topic = records.DialogTopics.Find(candidate => candidate.FormId == dial.FormId) ?? node?.Topic;
        var identity = new List<RecordDetailEntry>
        {
            Scalar("Form ID", Tes3ViewEntries.Hex(dial.FormId)),
            Scalar("Topic", dial.EditorId),
            Scalar("Dialog Type", Tes3RecordLabels.DialogType(topic?.Tes3DialogType))
        };
        var responses = new List<RecordDetailListItem>();
        var unlisted = 0;
        if (node is not null)
        {
            var definitions = context.Dialogue.DefinitionCount(node);
            if (definitions > 1)
            {
                identity.Add(Scalar("Definitions", definitions.ToString(CultureInfo.InvariantCulture)));
            }

            if (node.TopicFormId != dial.FormId)
            {
                identity.Add(new RecordDetailEntry
                {
                    Kind = RecordDetailEntryKind.Link,
                    Label = "Merged Into",
                    Value = $"{node.TopicName} ({Tes3ViewEntries.Hex(node.TopicFormId)})",
                    LinkedFormId = node.TopicFormId
                });
            }

            identity.Add(Scalar("Responses", node.InfoChain.Count.ToString(CultureInfo.InvariantCulture)));
            responses = Responses(node, context);
            unlisted = Math.Max(0, node.InfoChain.Count - MaxListedResponses);
        }

        return Model(dial.RecordType, dial.FormId, dial.EditorId, dial.FullName,
        [
            Section("Identity", identity),
            ResponsesSection(responses, unlisted)
        ]);
    }

    /// <summary>
    ///     The Responses section: the listed responses (at most <see cref="MaxListedResponses" />) as its list, then,
    ///     when the topic has more, a row of its own saying how many are not listed. The note is not a response, so it
    ///     is never an item of the list (the record panel's heading counts the list's items).
    /// </summary>
    internal static RecordDetailSection ResponsesSection(List<RecordDetailListItem> responses, int unlisted)
    {
        ArgumentNullException.ThrowIfNull(responses);
        var section = ListSection("Responses", responses);
        if (unlisted <= 0)
        {
            return section;
        }

        return section with
        {
            Entries =
            [
                .. section.Entries,
                Scalar(NotListedLabel, string.Create(CultureInfo.InvariantCulture,
                    $"{unlisted} more; open the topic in the Dialogue tab"))
            ]
        };
    }

    internal static RecordDetailModel BuildInfo(DialogueRecord info, Tes3DialogueContext context)
    {
        var detail = info.Tes3!;
        var ids = context.Ids;
        var dialogue = context.Dialogue;
        // An INFO a later plugin replaced is in no merged chain: its topic is the one its DIAL folded into, and its
        // type its own DATA byte 0 when no topic is found, so a journal index is never labeled a disposition.
        var topic = dialogue.FindTopicOfInfo(info.FormId) ??
                    (info.TopicFormId is { } topicFormId ? dialogue.FindTopic(topicFormId) : null);
        var infoNode = dialogue.FindInfo(info.FormId);
        var dialogType = topic?.Topic?.Tes3DialogType ?? detail.DialogType;
        var journal = dialogType == Tes3DialogType.Journal;

        var identity = new List<RecordDetailEntry>
        {
            Scalar("Form ID", Tes3ViewEntries.Hex(info.FormId)),
            Scalar("Response ID", detail.Id),
            TopicLink("Topic", topic),
            Scalar("Previous Response ID", detail.PreviousId),
            Scalar("Next Response ID", detail.NextId),
            Scalar("Dialog Type", topic is null ? null : Tes3RecordLabels.DialogType(dialogType))
        };
        if (infoNode is null && topic is not null)
        {
            identity.Add(ReplacedBy(detail, topic, context));
        }

        var filters = new List<RecordDetailEntry>
        {
            Tes3ViewEntries.Link("Speaker", detail.Speaker, Tes3ReferenceFields.Actors, ids),
            Tes3ViewEntries.Link("Race", detail.Race, Tes3ReferenceFields.Races, ids),
            Tes3ViewEntries.Link("Class", detail.Class, Tes3ReferenceFields.Classes, ids),
            Tes3ViewEntries.Link("Faction", detail.Faction, Tes3ReferenceFields.Factions, ids),
            Scalar("Speaker Rank", Rank(detail.SpeakerRank)),
            Scalar("Sex", detail.Sex >= 0 ? Tes3RecordLabels.Sex(detail.Sex) : null),
            Tes3ViewEntries.Link("Cell", detail.Cell, Tes3ReferenceFields.Cells, ids),
            Tes3ViewEntries.Link("Player Faction", detail.PlayerFaction, Tes3ReferenceFields.Factions, ids),
            Scalar("Player Rank", Rank(detail.PlayerRank)),
            Scalar(journal ? "Journal Index" : "Disposition",
                detail.DispositionOrIndex.ToString(CultureInfo.InvariantCulture)),
            Scalar("Sound File", detail.SoundFile)
        };

        var conditions = new List<RecordDetailEntry>();
        for (var i = 0; i < detail.Conditions.Count; i++)
        {
            conditions.Add(ConditionEntry(i + 1, detail.Conditions[i], context));
        }

        return Model("INFO", info.FormId, detail.Id, null,
        [
            Section("Identity", identity),
            Section("Filters", filters),
            Section("Conditions", conditions),
            Section("Response",
            [
                new RecordDetailEntry
                {
                    Kind = RecordDetailEntryKind.TextBlock,
                    Label = "Response",
                    Value = detail.Response
                }
            ]),
            Section("Result",
            [
                new RecordDetailEntry
                {
                    Kind = RecordDetailEntryKind.CodeBlock,
                    Label = "Result (stored source)",
                    Value = detail.ResultText
                }
            ]),
            ListSection("Choices", Choices(detail, infoNode)),
            ListSection("Journal", Journal(detail, dialogue)),
            ListSection("Added Topics", AddedTopics(detail, dialogue)),
            ListSection("Keywords", Keywords(infoNode)),
            Section("Quest Flags",
            [
                Scalar("Quest Named", BoolText(detail.QuestNamed)),
                Scalar("Quest Finished", BoolText(detail.QuestFinished)),
                Scalar("Quest Restarted", BoolText(detail.QuestRestarted))
            ])
        ]);
    }

    /// <summary>
    ///     The model as detail rows (the Dialogue tab's panel): one row per list item, one per other entry, each with
    ///     its link; a code block entry (the INFO's result text) stays code (R2-1).
    /// </summary>
    internal static List<DialogueRecordDetailBuilder.DetailRow> Flatten(RecordDetailModel model)
    {
        var rows = new List<DialogueRecordDetailBuilder.DetailRow>();
        foreach (var entry in model.Sections.SelectMany(section => section.Entries))
        {
            if (entry.Kind == RecordDetailEntryKind.List)
            {
                foreach (var item in entry.Items ?? Array.Empty<RecordDetailListItem>())
                {
                    rows.Add(new DialogueRecordDetailBuilder.DetailRow(item.Label, item.Value, item.LinkedFormId));
                }

                continue;
            }

            rows.Add(new DialogueRecordDetailBuilder.DetailRow(entry.Label, entry.Value, entry.LinkedFormId)
            {
                Code = entry.Kind == RecordDetailEntryKind.CodeBlock ? CodeRole.Block : CodeRole.None
            });
        }

        return rows;
    }

    /// <summary>The step a Choice links: the INFO node's choice topic whose text is the choice's (ours).</summary>
    internal static TopicDialogueNode? StepOf(InfoDialogueNode? infoNode, Tes3InfoChoice choice)
    {
        return infoNode?.ChoiceTopics.Find(step =>
            string.Equals(step.Topic?.FullName, choice.Text, StringComparison.Ordinal));
    }

    /// <summary>The text cut at 80 characters (77 and "...").</summary>
    internal static string Cut(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return "";
        }

        return text.Length <= CutLength ? text : string.Concat(text.AsSpan(0, CutLength - 3), "...");
    }

    private static List<RecordDetailListItem> Responses(TopicDialogueNode node, Tes3DialogueContext context)
    {
        var journal = node.Topic?.Tes3DialogType == Tes3DialogType.Journal;
        var items = new List<RecordDetailListItem>();
        for (var i = 0; i < node.InfoChain.Count && i < MaxListedResponses; i++)
        {
            var info = node.InfoChain[i].Info;
            var detail = info.Tes3;
            string who;
            if (journal)
            {
                who = string.Create(CultureInfo.InvariantCulture, $"Index {detail?.DispositionOrIndex}");
            }
            else if (detail is { Speaker: { Length: > 0 } speaker })
            {
                who = context.Ids.Display(context.Ids.Resolve(speaker, Tes3ReferenceFields.Actors));
            }
            else
            {
                who = "(any speaker)";
            }

            items.Add(new RecordDetailListItem
            {
                Label = string.Create(CultureInfo.InvariantCulture, $"{i + 1}. {who}"),
                Value = Cut(detail?.Response),
                LinkedFormId = info.FormId
            });
        }

        return items;
    }

    /// <summary>
    ///     "Replaced by": the plugin of the definition that won this INFO's id, linked when the merge holds it. Ids
    ///     compare with case ignored, as the merge matches them (Morrowind rule 3, Tes3DialogueTreeBuilder).
    /// </summary>
    private static RecordDetailEntry ReplacedBy(Tes3InfoDetail detail, TopicDialogueNode topic,
        Tes3DialogueContext context)
    {
        var winner = topic.InfoChain.Find(node =>
            string.Equals(node.Info.Tes3?.Id, detail.Id, StringComparison.OrdinalIgnoreCase));
        if (winner is null)
        {
            return Scalar("Replaced by", "a later definition (none left in the merged view)");
        }

        return new RecordDetailEntry
        {
            Kind = RecordDetailEntryKind.Link,
            Label = "Replaced by",
            Value = context.PluginOf(winner.Info.FormId),
            LinkedFormId = winner.Info.FormId
        };
    }

    private static RecordDetailEntry TopicLink(string label, TopicDialogueNode? topic)
    {
        return topic is null
            ? Scalar(label, null)
            : new RecordDetailEntry
            {
                Kind = RecordDetailEntryKind.Link,
                Label = label,
                Value = topic.TopicName,
                LinkedFormId = topic.TopicFormId
            };
    }

    private static string? Rank(int rank)
    {
        return rank >= 0 ? rank.ToString(CultureInfo.InvariantCulture) : null;
    }

    /// <summary>
    ///     "Condition n": the decoded condition and the stored SCVR string, a link when its object resolves: an Item
    ///     in the items, Dead and Not ID in the actors, Not Faction, Not Class, Not Race and Not Cell in their types,
    ///     a Journal condition to its journal topic.
    /// </summary>
    private static RecordDetailEntry ConditionEntry(int number, Tes3InfoCondition condition,
        Tes3DialogueContext context)
    {
        uint? linked = null;
        if (condition.TypeCode == "4")
        {
            linked = context.Dialogue.FindTopic(condition.Variable)?.TopicFormId;
        }
        else if (ConditionTargets(condition.TypeCode) is { } types)
        {
            linked = context.Ids.Resolve(condition.Variable, types).FormId;
        }

        return new RecordDetailEntry
        {
            Kind = linked is null ? RecordDetailEntryKind.Scalar : RecordDetailEntryKind.Link,
            Label = string.Create(CultureInfo.InvariantCulture, $"Condition {number}"),
            Value = $"{Tes3RecordLabels.FormatCondition(condition)}  [{condition.Stored}]",
            LinkedFormId = linked
        };
    }

    private static string[]? ConditionTargets(string typeCode)
    {
        return typeCode switch
        {
            "5" => Tes3ReferenceFields.Items,
            "6" or "7" => Tes3ReferenceFields.Actors,
            "8" => Tes3ReferenceFields.Factions,
            "9" => Tes3ReferenceFields.Classes,
            "A" => Tes3ReferenceFields.Races,
            "B" => Tes3ReferenceFields.Cells,
            _ => null
        };
    }

    private static List<RecordDetailListItem> Choices(Tes3InfoDetail detail, InfoDialogueNode? infoNode)
    {
        return detail.Choices
            .Select(choice => new RecordDetailListItem
            {
                Label = string.Create(CultureInfo.InvariantCulture, $"Choice {choice.Number}"),
                Value = choice.Text,
                LinkedFormId = StepOf(infoNode, choice)?.TopicFormId
            })
            .ToList();
    }

    private static List<RecordDetailListItem> Journal(Tes3InfoDetail detail, Tes3DialogueView dialogue)
    {
        var items = new List<RecordDetailListItem>();
        foreach (var update in detail.JournalUpdates)
        {
            var entry = dialogue.FindJournalEntry(update.JournalId, update.Index);
            items.Add(new RecordDetailListItem
            {
                Label = string.Create(CultureInfo.InvariantCulture, $"{update.JournalId} {update.Index}"),
                Value = entry is null ? "(no entry with this index)" : Cut(entry.Info.Tes3?.Response),
                LinkedFormId = entry?.Info.FormId
            });
        }

        return items;
    }

    private static List<RecordDetailListItem> AddedTopics(Tes3InfoDetail detail, Tes3DialogueView dialogue)
    {
        var items = new List<RecordDetailListItem>();
        foreach (var name in detail.AddedTopics)
        {
            var added = dialogue.FindTopic(name);
            items.Add(new RecordDetailListItem
            {
                Label = added?.TopicName ?? name,
                Value = added is null ? "(not found)" : "",
                LinkedFormId = added?.TopicFormId
            });
        }

        return items;
    }

    private static List<RecordDetailListItem> Keywords(InfoDialogueNode? infoNode)
    {
        var items = new List<RecordDetailListItem>();
        if (infoNode is null)
        {
            return items;
        }

        foreach (var topic in infoNode.KeywordTopics)
        {
            items.Add(new RecordDetailListItem
            {
                Label = topic.TopicName ?? Tes3ViewEntries.Hex(topic.TopicFormId),
                LinkedFormId = topic.TopicFormId
            });
        }

        return items;
    }
}
