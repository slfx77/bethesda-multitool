using System.Runtime.CompilerServices;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;

namespace BethesdaMultitool.Core.Formats.Tes3;

/// <summary>
///     Builds the merged Morrowind dialogue (<see cref="Tes3DialogueView" />) of a record collection, one plugin or a
///     whole load order.
///     <list type="number">
///         <item>
///             Topics merge by name (case-insensitive); a name's winner is its highest FormID, the last loaded DIAL.
///         </item>
///         <item>
///             INFOs merge by id (INAM) in FormID order: a later definition replaces the earlier one, DELE removes it
///             (ours; no master deletes an INFO, so that branch has met no real data), and a definition goes right
///             after the INFO its PNAM names (at the front for an empty PNAM, at the end when the named INFO is
///             absent). Measured: Morrowind, Tribunal and Bloodmoon merged this way give 2,884 topics and 31,822
///             INFOs, the counts of Bethesda's merged GOTY Xbox master, and its INFO order in 2,881 of the 2,884
///             topics for the load order Morrowind, Tribunal, Bloodmoon.
///         </item>
///         <item>
///             Each <c>Choice "text" n</c> of an INFO becomes one step per (topic, n, text): a synthetic topic whose
///             chain is the same topic's INFOs that hold the condition <c>Choice = n</c>, in merged order (ours;
///             Morrowind.exe not read). Its FormIDs run from <see cref="FirstChoiceStepFormId" /> up, in the TES3
///             shared range no plugin stamp reaches (Tes3FormIdScheme) and clear of the other synthetic ids there
///             (the exterior worldspace 0xFF000000, the weather 0xFF00D000 to 0xFF00DFFF).
///         </item>
///         <item>
///             A line's keywords are the regular topics with at least one INFO whose name its text holds, compared
///             ignoring case, starting and ending at a letter-or-digit boundary, the longest name first at each
///             position, without overlap, in text order, not the line's own topic (ours; Morrowind.exe not read:
///             whether the game also tests what the player knows is open, R3).
///         </item>
///     </list>
///     Greetings 0 to 9 stay ten stored topics: how the game walks them is not modeled. Each node's speaker, faction
///     and race are resolved again in the collection's own editor-id index, so a line whose ONAM names an actor
///     another plugin defines has its speaker, and a redefined actor is one speaker (the last loaded).
/// </summary>
internal static class Tes3DialogueTreeBuilder
{
    internal const uint FirstChoiceStepFormId = 0xFF800000u;

    private static readonly ConditionalWeakTable<RecordCollection, Tes3DialogueView> Cache = new();

    /// <summary>
    ///     The merged dialogue of <paramref name="records" />, built on first use and kept with the instance.
    /// </summary>
    internal static Tes3DialogueView For(RecordCollection records)
    {
        return Cache.GetValue(records, static r => Build(r.DialogTopics, r.Dialogues, Tes3IdIndex.For(r)));
    }

    /// <summary>
    ///     A copy of <paramref name="records" /> whose DialogueTree is the merged Morrowind tree (topics by name, INFOs
    ///     in PNAM order, merged speakers) WITHOUT the synthetic Choice steps, added topics and keywords: those live
    ///     only in the view <see cref="For" /> returns, which the Dialogue tab and the CLI twins read. Other readers
    ///     of DialogueTree (esm reports, dialogue stats) see no synthetic id.
    /// </summary>
    internal static RecordCollection WithTes3Dialogue(RecordCollection records)
    {
        var plain = Build(records.DialogTopics, records.Dialogues, Tes3IdIndex.For(records), synthesize: false);
        return records with { DialogueTree = plain.Tree };
    }

    /// <summary>Builds the merged Morrowind dialogue view from the DIAL and INFO records.</summary>
    /// <param name="topics">The DIAL records.</param>
    /// <param name="dialogues">The INFO records; only those with Tes3 details are merged.</param>
    /// <param name="ids">The collection's editor-id index: when given, speakers are resolved again in it.</param>
    /// <param name="synthesize">False for a tree without Choice steps, added topics and keywords.</param>
    internal static Tes3DialogueView Build(List<DialogTopicRecord> topics, List<DialogueRecord> dialogues,
        Tes3IdIndex? ids = null, bool synthesize = true)
    {
        // 1. Topics by name, first-seen order; the winner of a name is its highest FormID.
        var dialByFormId = new Dictionary<uint, DialogTopicRecord>();
        var groups = new Dictionary<string, List<DialogTopicRecord>>(StringComparer.OrdinalIgnoreCase);
        var names = new List<string>();
        foreach (var topic in topics.Where(t => !string.IsNullOrEmpty(t.EditorId)).OrderBy(t => t.FormId))
        {
            if (!dialByFormId.TryAdd(topic.FormId, topic))
            {
                continue;
            }

            if (!groups.TryGetValue(topic.EditorId!, out var group))
            {
                group = [];
                groups.Add(topic.EditorId!, group);
                names.Add(topic.EditorId!);
            }

            group.Add(topic);
        }

        // 2. INFOs by id in FormID order, placed after the INFO their PNAM names.
        var chains = new Dictionary<string, List<DialogueRecord>>(StringComparer.OrdinalIgnoreCase);
        var unplaced = 0;
        var withoutTopic = 0;
        foreach (var info in dialogues.Where(d => d.Tes3 is not null).OrderBy(d => d.FormId))
        {
            if (info.TopicFormId is not { } topicFormId || !dialByFormId.TryGetValue(topicFormId, out var dial))
            {
                withoutTopic++;
                continue;
            }

            if (!chains.TryGetValue(dial.EditorId!, out var chain))
            {
                chain = [];
                chains.Add(dial.EditorId!, chain);
            }

            if (Place(chain, info))
            {
                unplaced++;
            }
        }

        // 3. One node per name.
        var nodes = new List<TopicDialogueNode>(names.Count);
        var aliases = new Dictionary<uint, TopicDialogueNode>();
        var infos = new Dictionary<uint, InfoDialogueNode>();
        var topicOfInfo = new Dictionary<uint, TopicDialogueNode>();
        var definitions = new Dictionary<uint, int>();
        foreach (var name in names)
        {
            var group = groups[name];
            var winner = group[^1];
            if (!chains.TryGetValue(name, out var chain))
            {
                chain = [];
            }

            var node = new TopicDialogueNode
            {
                Topic = winner,
                TopicFormId = winner.FormId,
                TopicName = winner.EditorId,
                InfoChain = chain.Select(info => new InfoDialogueNode { Info = WithSpeakers(info, ids) }).ToList()
            };
            nodes.Add(node);
            definitions[node.TopicFormId] = group.Count;
            foreach (var other in group)
            {
                if (other.FormId != winner.FormId)
                {
                    aliases.TryAdd(other.FormId, node);
                }
            }

            foreach (var infoNode in node.InfoChain)
            {
                infos.TryAdd(infoNode.Info.FormId, infoNode);
                topicOfInfo.TryAdd(infoNode.Info.FormId, node);
            }
        }

        var byName = new Dictionary<string, TopicDialogueNode>(StringComparer.OrdinalIgnoreCase);
        foreach (var node in nodes)
        {
            byName.TryAdd(node.TopicName!, node);
        }

        var journalEntries = JournalEntries(nodes);
        var steps = new List<TopicDialogueNode>();
        if (synthesize)
        {
            steps = AddChoiceSteps(nodes);
            AddTopics(nodes, byName);
            AddKeywords(nodes);
        }

        return new Tes3DialogueView(nodes, steps, aliases, infos, topicOfInfo, journalEntries, definitions, unplaced,
            withoutTopic);
    }

    /// <summary>
    ///     The INFO with its speaker (NPC_ then CREA), faction and race resolved again in <paramref name="ids" /> from
    ///     its stored strings; the same instance when nothing changes.
    /// </summary>
    private static DialogueRecord WithSpeakers(DialogueRecord info, Tes3IdIndex? ids)
    {
        if (ids is null || info.Tes3 is not { } detail)
        {
            return info;
        }

        var speaker = Winner(ids, detail.Speaker, Tes3ReferenceFields.Actors);
        var faction = Winner(ids, detail.Faction, Tes3ReferenceFields.Factions);
        var race = Winner(ids, detail.Race, Tes3ReferenceFields.Races);
        if (speaker == info.SpeakerFormId && faction == info.SpeakerFactionFormId && race == info.SpeakerRaceFormId)
        {
            return info;
        }

        return info with { SpeakerFormId = speaker, SpeakerFactionFormId = faction, SpeakerRaceFormId = race };
    }

    private static uint? Winner(Tes3IdIndex ids, string? id, string[] types)
    {
        return string.IsNullOrEmpty(id) ? null : ids.Resolve(id, types).FormId;
    }

    /// <summary>Places one INFO in its topic's chain; true when its PNAM named no INFO of the chain.</summary>
    private static bool Place(List<DialogueRecord> chain, DialogueRecord info)
    {
        var detail = info.Tes3!;
        var existing = chain.FindIndex(entry => string.Equals(entry.Tes3!.Id, detail.Id, StringComparison.Ordinal));
        if (existing >= 0)
        {
            chain.RemoveAt(existing);
        }

        if (detail.Deleted)
        {
            return false;
        }

        if (detail.PreviousId.Length == 0)
        {
            chain.Insert(0, info);
            return false;
        }

        var previous = chain.FindIndex(entry =>
            string.Equals(entry.Tes3!.Id, detail.PreviousId, StringComparison.Ordinal));
        if (previous < 0)
        {
            chain.Add(info);
            return true;
        }

        chain.Insert(previous + 1, info);
        return false;
    }

    /// <summary>Journal topics: (name, index) to the first INFO with that index.</summary>
    private static Dictionary<string, Dictionary<int, InfoDialogueNode>> JournalEntries(List<TopicDialogueNode> nodes)
    {
        var entries = new Dictionary<string, Dictionary<int, InfoDialogueNode>>(StringComparer.OrdinalIgnoreCase);
        foreach (var node in nodes)
        {
            if (node.Topic?.Tes3DialogType != Tes3DialogType.Journal)
            {
                continue;
            }

            var byIndex = new Dictionary<int, InfoDialogueNode>();
            foreach (var infoNode in node.InfoChain)
            {
                byIndex.TryAdd(infoNode.Info.Tes3!.DispositionOrIndex, infoNode);
            }

            entries.TryAdd(node.TopicName!, byIndex);
        }

        return entries;
    }

    /// <summary>One step per (topic, number, text) of the Choice commands, joined to each INFO that names it.</summary>
    private static List<TopicDialogueNode> AddChoiceSteps(List<TopicDialogueNode> nodes)
    {
        var steps = new List<TopicDialogueNode>();
        var byKey = new Dictionary<(uint TopicFormId, int Number, string Text), TopicDialogueNode>();
        var nextFormId = FirstChoiceStepFormId;
        foreach (var node in nodes)
        {
            foreach (var infoNode in node.InfoChain)
            {
                foreach (var choice in infoNode.Info.Tes3!.Choices)
                {
                    var key = (node.TopicFormId, choice.Number, choice.Text);
                    if (!byKey.TryGetValue(key, out var step))
                    {
                        step = NewStep(node, choice, nextFormId++);
                        byKey.Add(key, step);
                        steps.Add(step);
                    }

                    if (!infoNode.ChoiceTopics.Exists(existing => ReferenceEquals(existing, step)))
                    {
                        infoNode.ChoiceTopics.Add(step);
                    }
                }
            }
        }

        return steps;
    }

    private static TopicDialogueNode NewStep(TopicDialogueNode topic, Tes3InfoChoice choice, uint formId)
    {
        var number = choice.Number;
        return new TopicDialogueNode
        {
            Topic = new DialogTopicRecord
            {
                FormId = formId,
                EditorId = topic.TopicName,
                FullName = choice.Text,
                Tes3DialogType = topic.Topic?.Tes3DialogType
            },
            TopicFormId = formId,
            TopicName = topic.TopicName,
            InfoChain = topic.InfoChain
                .Where(infoNode => infoNode.Info.Tes3!.Conditions.Any(condition => condition.IsChoice(number)))
                .ToList()
        };
    }

    /// <summary>The topics an INFO's AddTopic commands name, each once.</summary>
    private static void AddTopics(List<TopicDialogueNode> nodes, Dictionary<string, TopicDialogueNode> byName)
    {
        foreach (var infoNode in nodes.SelectMany(node => node.InfoChain))
        {
            foreach (var name in infoNode.Info.Tes3!.AddedTopics)
            {
                if (byName.TryGetValue(name, out var added) &&
                    !infoNode.AddedTopics.Exists(existing => ReferenceEquals(existing, added)))
                {
                    infoNode.AddedTopics.Add(added);
                }
            }
        }
    }

    /// <summary>The regular topics each line names (D12; ours).</summary>
    private static void AddKeywords(List<TopicDialogueNode> nodes)
    {
        // Bucketed by the run of letters and digits that starts the name, each bucket longest name first.
        var buckets = new Dictionary<string, List<TopicDialogueNode>>(StringComparer.OrdinalIgnoreCase);
        foreach (var node in nodes)
        {
            if (node.Topic?.Tes3DialogType != Tes3DialogType.RegularTopic || node.InfoChain.Count == 0 ||
                node.TopicName is not { Length: > 0 } name)
            {
                continue;
            }

            var lead = LeadingWord(name);
            if (lead.Length == 0)
            {
                continue;
            }

            if (!buckets.TryGetValue(lead, out var bucket))
            {
                bucket = [];
                buckets.Add(lead, bucket);
            }

            bucket.Add(node);
        }

        foreach (var bucket in buckets.Values)
        {
            bucket.Sort((a, b) => b.TopicName!.Length.CompareTo(a.TopicName!.Length));
        }

        foreach (var node in nodes)
        {
            foreach (var infoNode in node.InfoChain)
            {
                var text = infoNode.Info.Responses.Count > 0 ? infoNode.Info.Responses[0].Text : null;
                if (!string.IsNullOrEmpty(text))
                {
                    AddKeywords(infoNode, node, text, buckets);
                }
            }
        }
    }

    private static void AddKeywords(InfoDialogueNode infoNode, TopicDialogueNode ownTopic, string text,
        Dictionary<string, List<TopicDialogueNode>> buckets)
    {
        var position = 0;
        while (position < text.Length)
        {
            if (!char.IsLetterOrDigit(text[position]) || (position > 0 && char.IsLetterOrDigit(text[position - 1])))
            {
                position++;
                continue;
            }

            var wordEnd = position;
            while (wordEnd < text.Length && char.IsLetterOrDigit(text[wordEnd]))
            {
                wordEnd++;
            }

            var matched = buckets.TryGetValue(text[position..wordEnd], out var bucket)
                ? bucket.Find(candidate => MatchesAt(text, position, candidate.TopicName!))
                : null;
            if (matched is null)
            {
                position = wordEnd;
                continue;
            }

            if (!ReferenceEquals(matched, ownTopic) &&
                !infoNode.KeywordTopics.Exists(existing => ReferenceEquals(existing, matched)))
            {
                infoNode.KeywordTopics.Add(matched);
            }

            position += matched.TopicName!.Length;
        }
    }

    private static bool MatchesAt(string text, int position, string name)
    {
        var end = position + name.Length;
        return end <= text.Length &&
               text.AsSpan(position, name.Length).Equals(name, StringComparison.OrdinalIgnoreCase) &&
               (end == text.Length || !char.IsLetterOrDigit(text[end]));
    }

    private static string LeadingWord(string name)
    {
        var end = 0;
        while (end < name.Length && char.IsLetterOrDigit(name[end]))
        {
            end++;
        }

        return name[..end];
    }
}
