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
///             INFOs merge by id (INAM, case ignored) in load order (FormID order: the plugin stamp, then the stored
///             order) and take their place as Morrowind.exe gives it (Morrowind rules 3 and 4, read in Morrowind.exe by
///             both readers, every branch confirmed by a second reader). Rule 3: the first file keeps its stored order,
///             except that an empty PNAM puts an INFO at the front; a later file's new INFO goes right after the INFO
///             its PNAM names, at the front for an empty PNAM, at the end when no INFO of the topic has that id. The
///             first file is stamp 0, the program's file index 0 (read: the loader's first-file flag is set only when
///             its file counter is 0, MW-A section 2 step 4, confirmed as F2-4); BMT stamps source i of a load order i
///             (SemanticSourceSet.BuildMergedRecords; the Dialogue tab's primary file keeps 0). Rule 4: a redefinition
///             whose PNAM is unchanged (compared exactly) keeps its place; one whose new PNAM names the INFO right
///             before it stays; any other moves right after the INFO its new PNAM names, or to the front when that PNAM
///             is empty or names no INFO of the topic. A later definition replaces the earlier one in its place. A
///             deleted INFO (DELE) is placed like any other and holds its place for the INFOs placed after it, since a
///             deleted INFO never passes (Morrowind rule 2, read by both); it is left out of the view (ours). Inferred:
///             the stored PNAM the next file is compared with is the last definition's, and a later definition of a
///             deleted INFO brings it back. Ours: an id the first file repeats is taken as a redefinition (the program
///             does not look). Measured (November 17, 2026): Morrowind, Tribunal and Bloodmoon merged this way give
///             2,884 topics and 31,822 INFOs, the counts of Bethesda's merged GOTY Xbox master, and its INFO order in
///             2,882 of the 2,884 topics ("attack" and "greeting 1" differ by one INFO that only one side holds; the
///             common INFOs are in the same order); the rule this replaced, which put every redefinition again after
///             its PNAM, gave 2,881 ("idle" differed). On the three masters 4,502 redefinitions keep an unchanged PNAM,
///             613 already follow the INFO their new PNAM names, 17 move; no INFO reaches the branches "moved with an
///             empty PNAM", "moved, naming nothing" or "new, naming nothing", and none is deleted.
///         </item>
///         <item>
///             Each <c>Choice "text" n</c> of an INFO becomes one step per (topic, n, text): a synthetic topic whose
///             chain is the same topic's INFOs that hold the condition <c>Choice = n</c>, in merged order (ours;
///             Morrowind.exe not read). Its FormIDs run from <see cref="FirstChoiceStepFormId" /> up, in the TES3
///             shared range no plugin stamp reaches (Tes3FormIdScheme) and clear of the other synthetic ids there
///             (the exterior worldspace 0xFF000000, the weather 0xFF00D000 to 0xFF00DFFF).
///         </item>
///         <item>
///             A line's keywords are the topics Morrowind.exe marks in its text (Morrowind rule 21, read in
///             Morrowind.exe and confirmed by a second reader; <see cref="Tes3TopicMarks" />): every topic that is
///             not Voice, in the order topics were first loaded, at a word start, ASCII case ignored, with no word
///             end required, the line's own topic included; quest-name and Voice INFOs are not marked. Each marked
///             topic is listed once, in text order. The game makes a mark a link only when the speaker has a
///             response to it (rule 22): applied only to a topic with no response at all, which is left out; every
///             other marked topic is listed.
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

        // 2. INFOs by id in load order (FormID order: the plugin stamp, then the stored order), placed by
        //    Morrowind rules 3 and 4; the first file is stamp 0 (the program's file index 0).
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

            if (Place(chain, info, info.FormId >> 24 == 0))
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
                // A deleted INFO held its place while the chain was placed (rule 2); it is left out here.
                InfoChain = chain.Where(info => !info.Tes3!.Deleted)
                    .Select(info => new InfoDialogueNode { Info = WithSpeakers(info, ids) }).ToList()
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

    /// <summary>
    ///     Places one INFO in its topic's chain (Morrowind rules 3 and 4, the class summary's item 2); true when it is
    ///     a later file's new INFO whose PNAM names no INFO of the chain (appended at its end; a deleted one included).
    ///     A deleted INFO is placed like any other and stays in the chain (rule 2); the node list leaves it out.
    /// </summary>
    /// <param name="chain">The topic's merged INFOs so far, in walk order, deleted ones included.</param>
    /// <param name="info">The next INFO in load order.</param>
    /// <param name="firstFile">True for an INFO of the first file, stamp 0 (the program's file index 0).</param>
    private static bool Place(List<DialogueRecord> chain, DialogueRecord info, bool firstFile)
    {
        var detail = info.Tes3!;
        var existing = IndexOfId(chain, detail.Id);
        if (existing >= 0)
        {
            Redefine(chain, existing, info);
            return false;
        }

        // Rule 3: an empty PNAM leads, in the first file too; the first file keeps its stored order.
        if (detail.PreviousId.Length == 0)
        {
            chain.Insert(0, info);
            return false;
        }

        if (firstFile)
        {
            chain.Add(info);
            return false;
        }

        var named = IndexOfId(chain, detail.PreviousId);
        if (named < 0)
        {
            chain.Add(info);
            return true;
        }

        chain.Insert(named + 1, info);
        return false;
    }

    /// <summary>
    ///     Rule 4: a redefinition replaces the INFO at <paramref name="existing" />, in its place when its PNAM is
    ///     unchanged (compared exactly) or names the INFO right before it; else it moves right after the INFO its PNAM
    ///     names, or to the front when the PNAM is empty or names no INFO of the chain. Inferred: replacing the stored
    ///     INFO makes the next file meet this definition's PNAM; the GOTY control gives 2,882 equal topics under either
    ///     reading, so it does not settle it.
    /// </summary>
    private static void Redefine(List<DialogueRecord> chain, int existing, DialogueRecord info)
    {
        var previousId = info.Tes3!.PreviousId;
        if (string.Equals(chain[existing].Tes3!.PreviousId, previousId, StringComparison.Ordinal))
        {
            chain[existing] = info;
            return;
        }

        var named = previousId.Length == 0 ? -1 : IndexOfId(chain, previousId);
        if (named >= 0 && named + 1 == existing)
        {
            chain[existing] = info;
            return;
        }

        chain.RemoveAt(existing);
        if (named < 0)
        {
            chain.Insert(0, info);
            return;
        }

        // The removal shifts a named INFO that stood after the old place one back.
        chain.Insert(named < existing ? named + 1 : named, info);
    }

    /// <summary>
    ///     The position of the INFO whose id is <paramref name="id" />, or -1: case ignored, as the program's
    ///     _stricmp ignores ASCII case (rule 3; no INAM or PNAM of the three masters holds a letter).
    /// </summary>
    private static int IndexOfId(List<DialogueRecord> chain, string id)
    {
        return chain.FindIndex(entry => string.Equals(entry.Tes3!.Id, id, StringComparison.OrdinalIgnoreCase));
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

    /// <summary>
    ///     The topics each line names: the marks Morrowind.exe makes in it (<see cref="Tes3TopicMarks" />,
    ///     Morrowind rule 21) over the merged topics in first-seen order, in every response part of every INFO the
    ///     program marks (<see cref="Tes3TopicMarks.IsMarked" />), each topic once, in text order. A marked topic
    ///     whose merged chain holds no response is left out: the game links a mark only when the speaker has a
    ///     response to it (rule 22), and such a topic has none for any speaker (the masters: "my tale", 15 texts,
    ///     measured). The general case, a speaker without a passing response, is MW-CHOOSE's: every other marked
    ///     topic is kept.
    /// </summary>
    private static void AddKeywords(List<TopicDialogueNode> nodes)
    {
        var marker = Tes3TopicMarks.Prepare(nodes);
        foreach (var infoNode in nodes.SelectMany(node => node.InfoChain))
        {
            if (infoNode.Info.Tes3 is not { } detail || !Tes3TopicMarks.IsMarked(detail))
            {
                continue;
            }

            foreach (var response in infoNode.Info.Responses)
            {
                if (string.IsNullOrEmpty(response.Text))
                {
                    continue;
                }

                foreach (var (_, _, topic) in marker.Mark(response.Text))
                {
                    // Rule 22: a topic with no response at all is never a link, whoever speaks.
                    if (topic.InfoChain.Count > 0 &&
                        !infoNode.KeywordTopics.Exists(existing => ReferenceEquals(existing, topic)))
                    {
                        infoNode.KeywordTopics.Add(topic);
                    }
                }
            }
        }
    }
}
