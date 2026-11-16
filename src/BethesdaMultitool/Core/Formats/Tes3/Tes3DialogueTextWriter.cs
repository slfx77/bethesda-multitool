using System.Globalization;
using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using BethesdaMultitool.Core.Formats.Esm.Presentation;
using BethesdaMultitool.Core.Formats.Esm.Presentation.Tes3;

namespace BethesdaMultitool.Core.Formats.Tes3;

/// <summary>
///     The plain-text Morrowind dialogue of the CLI twins (<c>dialogue topic</c>, <c>dialogue tree</c>,
///     <c>dialogue npc</c>), built in Core from the same INFO model as the Data and Dialogue tabs
///     (<see cref="Tes3DialogueRecordViews.BuildInfo" />), so tests pin it. No markup.
/// </summary>
internal static class Tes3DialogueTextWriter
{
    private static readonly Tes3DialogType?[] TreeTypeOrder =
    [
        Tes3DialogType.RegularTopic,
        Tes3DialogType.Greeting,
        Tes3DialogType.Persuasion,
        Tes3DialogType.Voice,
        Tes3DialogType.Journal,
        null
    ];

    /// <summary>One topic: its header, then each response with its filters, conditions, result and links.</summary>
    internal static List<string> WriteTopic(TopicDialogueNode topic, Tes3DialogueContext context)
    {
        var lines = new List<string>
        {
            $"Topic: {Name(topic)} [{Tes3RecordLabels.DialogType(topic.Topic?.Tes3DialogType)}] " +
            Tes3ViewEntries.Hex(topic.TopicFormId),
            Invariant($"Definitions: {context.Dialogue.DefinitionCount(topic)}"),
            Invariant($"Responses: {topic.InfoChain.Count}")
        };

        for (var i = 0; i < topic.InfoChain.Count; i++)
        {
            var info = topic.InfoChain[i].Info;
            if (info.Tes3 is null)
            {
                continue;
            }

            lines.Add("");
            lines.Add(Invariant($"[{i + 1}] INFO {Tes3ViewEntries.Hex(info.FormId)} id {info.Tes3.Id}"));
            lines.AddRange(InfoLines(info, context, _ => true));
        }

        return lines;
    }

    /// <summary>
    ///     The whole dialogue: a count line, then the topics grouped by type (Regular Topic, Greeting, Persuasion,
    ///     Voice, Journal), each group by name, the first <paramref name="limit" /> topics when given, each with the
    ///     Choice steps its responses reach.
    /// </summary>
    internal static List<string> WriteTree(Tes3DialogueView dialogue, int? limit)
    {
        var responses = dialogue.Topics.Sum(topic => topic.InfoChain.Count);
        var lines = new List<string>
        {
            Invariant($"Morrowind dialogue: {dialogue.Topics.Count} topics, {responses} responses, ") +
            Invariant($"{dialogue.ChoiceSteps.Count} Choice steps")
        };

        var ordered = TreeTypeOrder
            .SelectMany(type => dialogue.Topics
                .Where(topic => topic.Topic?.Tes3DialogType == type)
                .OrderBy(Name, StringComparer.OrdinalIgnoreCase));
        if (limit is { } count)
        {
            ordered = ordered.Take(count);
        }

        foreach (var topic in ordered)
        {
            var type = Tes3RecordLabels.DialogType(topic.Topic?.Tes3DialogType);
            lines.Add(Invariant($"[{type}] {Name(topic)} ({topic.InfoChain.Count} responses)"));
            var seen = new HashSet<TopicDialogueNode>(ReferenceEqualityComparer.Instance);
            foreach (var infoNode in topic.InfoChain)
            {
                if (infoNode.Info.Tes3 is not { } detail)
                {
                    continue;
                }

                foreach (var choice in detail.Choices)
                {
                    if (Tes3DialogueRecordViews.StepOf(infoNode, choice) is { } step && seen.Add(step))
                    {
                        lines.Add(Invariant(
                            $"    Choice {choice.Number} \"{choice.Text}\" -> {step.InfoChain.Count} response(s)"));
                    }
                }
            }
        }

        return lines;
    }

    /// <summary>One response's Conditions, Choices and Journal lines (the <c>dialogue npc</c> summary).</summary>
    internal static List<string> WriteInfoSummary(InfoDialogueNode node, Tes3DialogueContext context)
    {
        if (node.Info.Tes3 is null)
        {
            return [];
        }

        return InfoLines(node.Info, context,
            section => section is "Conditions" or "Choices" or "Journal");
    }

    private static List<string> InfoLines(DialogueRecord info, Tes3DialogueContext context,
        Func<string, bool> includeSection)
    {
        var lines = new List<string>();
        var model = Tes3DialogueRecordViews.BuildInfo(info, context);
        foreach (var section in model.Sections)
        {
            if (section.Title == "Identity" || !includeSection(section.Title))
            {
                continue;
            }

            foreach (var entry in section.Entries)
            {
                AddEntry(lines, section.Title, entry, context);
            }
        }

        return lines;
    }

    private static void AddEntry(List<string> lines, string section, RecordDetailEntry entry,
        Tes3DialogueContext context)
    {
        switch (entry.Kind)
        {
            case RecordDetailEntryKind.TextBlock:
                lines.Add($"  Response: {entry.Value}");
                break;
            case RecordDetailEntryKind.CodeBlock:
                lines.Add("  Result:");
                foreach (var line in (entry.Value ?? "").Split('\n'))
                {
                    lines.Add("    " + line.TrimEnd('\r'));
                }

                break;
            case RecordDetailEntryKind.List:
                AddList(lines, section, entry.Items ?? Array.Empty<RecordDetailListItem>(), context);
                break;
            default:
                lines.Add($"  {entry.Label}: {entry.Value}");
                break;
        }
    }

    private static void AddList(List<string> lines, string section, IReadOnlyList<RecordDetailListItem> items,
        Tes3DialogueContext context)
    {
        switch (section)
        {
            case "Choices":
                foreach (var item in items)
                {
                    var count = item.LinkedFormId is { } stepFormId
                        ? context.Dialogue.FindTopic(stepFormId)?.InfoChain.Count ?? 0
                        : 0;
                    lines.Add(Invariant($"  {item.Label}: {item.Value} -> {count} response(s)"));
                }

                break;
            case "Journal":
                foreach (var item in items)
                {
                    lines.Add($"  Journal: {item.Label} -> {item.Value}");
                }

                break;
            case "Added Topics":
                foreach (var item in items)
                {
                    lines.Add($"  Added topic: {item.Label}");
                }

                break;
            case "Keywords":
                lines.Add($"  Keywords: {string.Join(", ", items.Select(item => item.Label))}");
                break;
            default:
                foreach (var item in items)
                {
                    lines.Add($"  {item.Label}: {item.Value}");
                }

                break;
        }
    }

    private static string Name(TopicDialogueNode topic)
    {
        return topic.TopicName ?? Tes3ViewEntries.Hex(topic.TopicFormId);
    }

    private static string Invariant(FormattableString text)
    {
        return text.ToString(CultureInfo.InvariantCulture);
    }
}
