using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.EsmView.Dialogue.Rules;

/// <summary>
///     The order in which New Vegas walks a topic's responses, laid out as the game lays it out when its data files
///     load (New Vegas rules 1 to 3 of DIALOGUE-SYSTEM-RE L1-NV/A-verify/VERIFY.md, read in the game's Xbox 360
///     MemDebug program of August 22, 2010). It decides no response: which entry is said is a later package's.
///     <list type="number">
///         <item>
///             Groups (rule 1). TESTopic::Load creates one group per quest in the order of the DIAL's QSTI subrecords
///             (<see cref="DialogTopicRecord.QuestOrder" />); a quest met only on an INFO's QSTI is appended when that
///             INFO loads, in load order (30 such groups in FalloutNV.esm, NV-ORDER/measure). After the data files
///             load, CompileFilesTask::ThreadProc runs SortQuestsOnAllTopics: a stable sort by the quest's priority
///             (QUST DATA byte 1, UNSIGNED), highest first; a group without quest counts -1. "New Vegas rule 1:
///             ... ties keep the DIAL's QSTI order, then quests met only on INFOs in load order." The sort is Read by
///             both readers; that it runs at load is Read by one.
///         </item>
///         <item>
///             Inside a group (rule 2): each response in load order is placed by its PNAM, the response before it:
///             none, at the end (every PC master response: 0 of 23,247 carry PNAM); 0, at the front; a response of
///             the group, after it; a response not in the group, at the front (TESTopic::InsertInfo's message case).
///             "New Vegas rule 2: PC master: file order (no PNAM); console: after the PNAM-named previous response
///             (0 = front). Read by both." That the PNAM lookup is within the group is inferred: the index the game
///             reads is the response's place in its own group. "0 of 23,247" is the master's: the PC story DLCs
///             carry PNAM on every INFO (DeadMoney.esm 2,151 of 2,151: 1,022 PNAM 0, 1,128 naming an earlier
///             response of the same group, 1 naming an INFO not in the file, NV-ORDER/measure/out/
///             dlc_pnam_deadmoney.txt; HonestHearts, OldWorldBlues and LonesomeRoad likewise by the review), and no
///             PNAM there names a response of another group or a later one: the inferred within-group lookup never
///             decides, and an INFO not in the file is the read "not found: to the front" case.
///         </item>
///         <item>
///             Linked responses (rule 3): each INFC of the DIAL (<see cref="DialogTopicRecord.InfoLinks" />), in the
///             group of the QSTI before it, inserts its INFO at its INFX: "New Vegas rule 3: ... at index INFX
///             (negative, missing or past the end = the end); INFCs that name no INFO, or an INFO already in the
///             group, are dropped. Read by both (writer, drop, insert); INFX = index Read by one." The inserts are
///             made one after another into the group's growing list (GetMatchingInfo). A repeated INFC id in one
///             group moves the later index onto the earlier entry and drops the duplicate (VERIFY "New readings";
///             a repeated INFC without INFX keeps the earlier index: OURS, none in the master).
///             An INFC before any QSTI has no group and is dropped (OURS: all 18 of the master's name no INFO). An
///             INFC that names no loaded INFO is dropped silently, as the game drops it (rule 3).
///         </item>
///     </list>
///     Deleted INFOs, which the game skips when it inserts them, are not marked on the model and stay in, so a later
///     entry's Index and an INFX place would shift by one where one is deleted (the master and the five DLC files
///     hold none). Across plugins (override DIALs and a later plugin's INFOs) the walk is NOT read: the merged
///     records are walked as BMT loads them (for the master file only).
///     <para>
///         This is the order the game TESTS responses in: data for the chooser (a later package), never the order the
///         Dialogue tab or the CLI list a topic's rows in (the owner's ruling of November 17, 2026: rows are read in
///         story order, DIALOGUE-STORY-ORDER). An entry's <see cref="WalkEntry.Index" /> is its "tested nth" place.
///     </para>
/// </summary>
internal static class NewVegasWalkOrder
{
    /// <summary>
    ///     The walk of <paramref name="topic" />, or null: for every game but New Vegas (these are New Vegas's rules;
    ///     Fallout 3's QuestOrder and InfoLinks are stored data its own reading will decide on), and when the walk
    ///     cannot be laid out because a group's quest is not among <paramref name="quests" /> (its priority is not
    ///     known: OURS; 100, 76, 23 and 55 topics of DeadMoney, HonestHearts, OldWorldBlues and LonesomeRoad opened
    ///     alone, by the review). An INFC naming no loaded INFO is dropped silently, as the game drops it (in those
    ///     four DLCs opened alone every topic with such an INFC is already null).
    /// </summary>
    /// <param name="game">The game of the records; only New Vegas is walked.</param>
    /// <param name="topic">The DIAL, with its QSTI order and INFC/INFX links.</param>
    /// <param name="stored">The topic's own responses in load order (the stored order).</param>
    /// <param name="quests">Every loaded quest by FormID (their priorities).</param>
    /// <param name="infos">Every loaded response by FormID (the linked responses).</param>
    internal static WalkOrder? For(BethesdaGame game, DialogTopicRecord topic, IReadOnlyList<DialogueRecord> stored,
        IReadOnlyDictionary<uint, QuestRecord> quests, IReadOnlyDictionary<uint, DialogueRecord> infos)
    {
        ArgumentNullException.ThrowIfNull(topic);
        if (game != BethesdaGame.FalloutNewVegas)
        {
            return null;
        }

        ArgumentNullException.ThrowIfNull(stored);
        ArgumentNullException.ThrowIfNull(quests);
        ArgumentNullException.ThrowIfNull(infos);

        var groups = new List<Group>();
        var byQuest = new Dictionary<uint, Group>();
        Group? noQuest = null;

        Group GroupOf(uint? quest)
        {
            if (quest is not { } id)
            {
                if (noQuest is null)
                {
                    noQuest = new Group(null);
                    groups.Add(noQuest);
                }

                return noQuest;
            }

            if (!byQuest.TryGetValue(id, out var group))
            {
                group = new Group(id);
                byQuest.Add(id, group);
                groups.Add(group);
            }

            return group;
        }

        // Rule 1: the DIAL's QSTI order creates the groups; rule 3: each INFC joins the group of the QSTI before it.
        foreach (var quest in topic.QuestOrder)
        {
            GroupOf(quest);
        }

        foreach (var link in topic.InfoLinks)
        {
            // OURS: an INFC before any QSTI has no group and is dropped (the master's 18 name no INFO).
            if (link.QuestFormId is not { } linkQuest)
            {
                continue;
            }

            var group = GroupOf(linkQuest);
            var earlier = group.Links.FindIndex(entry => entry.InfoFormId == link.InfoFormId);
            if (earlier >= 0)
            {
                // A repeated INFC id: the later index moves onto the earlier entry, the duplicate is dropped
                // (VERIFY); without an INFX of its own it keeps the earlier index (OURS).
                var kept = group.Links[earlier];
                group.Links[earlier] = kept with { Index = link.Index ?? kept.Index };
                continue;
            }

            group.Links.Add(link);
        }

        // Rule 2: the topic's own responses, in load order, each placed by its PNAM inside its quest's group.
        foreach (var info in stored)
        {
            var group = GroupOf(NewVegasNewGameConditionRules.Instance.ResponseQuest(info));
            group.Own.Insert(PlaceOf(group.Own, info.PreviousInfo), info);
        }

        // OURS: a group whose quest is not loaded has no known priority: no walk is laid out.
        if (groups.Exists(candidate => candidate.Quest is { } quest && !quests.ContainsKey(quest)))
        {
            return null;
        }

        // Rule 1: the stable sort by unsigned priority, highest first (OrderBy is stable).
        var sorted = groups
            .OrderByDescending(candidate => candidate.Quest is { } quest ? quests[quest].Priority : -1)
            .ToList();

        var entries = new List<WalkEntry>();
        for (var g = 0; g < sorted.Count; g++)
        {
            var group = sorted[g];
            var own = new HashSet<uint>(group.Own.Select(info => info.FormId));
            var walk = group.Own.Select(info => (Info: info, From: (uint?)null)).ToList();
            foreach (var link in group.Links)
            {
                // Rule 3: an INFC naming no INFO, or an INFO already in the group's own list, is dropped.
                if (!infos.TryGetValue(link.InfoFormId, out var linked) || own.Contains(link.InfoFormId))
                {
                    continue;
                }

                var at = link.Index is { } index && index >= 0 && index <= walk.Count ? index : walk.Count;
                walk.Insert(at, (linked, linked.TopicFormId ?? 0));
            }

            foreach (var (info, from) in walk)
            {
                entries.Add(new WalkEntry(entries.Count, info, group.Quest, g, from));
            }
        }

        return new WalkOrder(topic.FormId, entries, NewVegasRules.WalkOrderRules);
    }

    /// <summary>Where rule 2 places a response in its group: by the PNAM it stores (see the class).</summary>
    private static int PlaceOf(List<DialogueRecord> group, uint? previous)
    {
        if (previous is not { } named)
        {
            return group.Count;
        }

        if (named == 0)
        {
            return 0;
        }

        var at = group.FindIndex(info => info.FormId == named);
        return at < 0 ? 0 : at + 1;
    }

    private sealed class Group(uint? quest)
    {
        internal uint? Quest { get; } = quest;
        internal List<DialogueRecord> Own { get; } = [];
        internal List<DialogueInfoLink> Links { get; } = [];
    }
}
