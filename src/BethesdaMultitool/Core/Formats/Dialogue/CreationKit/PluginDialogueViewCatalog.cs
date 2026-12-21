using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.Parsing;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Decoding;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Semantic.LoadOrder;

namespace BethesdaMultitool.Core.Formats.Dialogue.CreationKit;

internal sealed record DialoguePluginRecord(uint FormId, uint FileLocalFormId, string Signature, string Name,
    string? EditorId, string? Plugin, IReadOnlyList<string> OverrideOrder);

internal readonly record struct DialoguePluginReference(uint StoredId, uint? FormId)
{
    internal uint DisplayId => FormId ?? StoredId;
}

internal sealed record DialoguePluginView(DialoguePluginRecord Record, uint? QuestFormId,
    IReadOnlyList<DialoguePluginReference> BranchLinks, IReadOnlyList<DialoguePluginReference> TopicLinks, bool Readable);

internal sealed record DialoguePluginBranch(DialoguePluginRecord Record, uint? QuestFormId,
    uint? StartingTopicFormId, bool Readable);

internal sealed record DialoguePluginTopic(DialoguePluginRecord Record, uint? QuestFormId,
    uint? BranchFormId, int InfoCount, bool BranchReadable);

/// <summary>Authoritative references from DLVW, DLBR and DIAL in the current selected plugin records.</summary>
internal sealed class PluginDialogueViewCatalog
{
    private PluginDialogueViewCatalog(IReadOnlyList<DialoguePluginView> views,
        IReadOnlyDictionary<uint, DialoguePluginBranch> branches,
        IReadOnlyDictionary<uint, DialoguePluginTopic> topics,
        IReadOnlyDictionary<uint, DialoguePluginRecord> quests, bool viewCoverageComplete, bool branchMembershipComplete)
    {
        Views = views;
        Branches = branches;
        Topics = topics;
        Quests = quests;
        BranchMembershipComplete = branchMembershipComplete;
        TopicsByBranch = topics.Values.Where(topic => topic.BranchFormId is not null)
            .GroupBy(topic => topic.BranchFormId!.Value)
            .ToDictionary(group => group.Key, group => (IReadOnlyList<DialoguePluginTopic>)group.OrderBy(topic => topic.Record.FormId).ToArray());
        var referenced = views.SelectMany(view => view.BranchLinks).Where(reference => reference.FormId.HasValue)
            .Select(reference => reference.FormId.GetValueOrDefault()).ToHashSet();
        OutsideBranches = viewCoverageComplete
            ? branches.Values.Where(branch => !referenced.Contains(branch.Record.FormId))
                .OrderBy(branch => branch.Record.FormId).ToArray()
            : [];
    }

    internal IReadOnlyList<DialoguePluginView> Views { get; }
    internal IReadOnlyDictionary<uint, DialoguePluginBranch> Branches { get; }
    internal IReadOnlyDictionary<uint, DialoguePluginTopic> Topics { get; }
    internal IReadOnlyDictionary<uint, DialoguePluginRecord> Quests { get; }
    internal IReadOnlyDictionary<uint, IReadOnlyList<DialoguePluginTopic>> TopicsByBranch { get; }
    internal IReadOnlyList<DialoguePluginBranch> OutsideBranches { get; }
    internal bool BranchMembershipComplete { get; }

    /// <summary>Known branch topics plus its authored starting topic, even when that reference is unresolved.</summary>
    internal IReadOnlyList<uint> BranchTopics(DialoguePluginBranch branch)
    {
        var topics = TopicsByBranch.GetValueOrDefault(branch.Record.FormId, [])
            .Select(topic => topic.Record.FormId).ToList();
        if (branch.StartingTopicFormId is { } start && !topics.Contains(start)) topics.Insert(0, start);
        return topics;
    }

    internal bool HasNoLines(DialoguePluginBranch branch) =>
        branch.Readable && BranchMembershipComplete &&
        (!TopicsByBranch.TryGetValue(branch.Record.FormId, out var topics) || topics.All(topic => topic.InfoCount == 0)) &&
        (branch.StartingTopicFormId is not { } start || Topics.TryGetValue(start, out var startTopic) && startTopic.InfoCount == 0);

    /// <summary>Reads only the relevant records and preserves their original link occurrences.</summary>
    internal static PluginDialogueViewCatalog Build(RecordCollection records, LoadOrderRecordIndex? index,
        string? primaryPlugin, CancellationToken token = default,
        Func<GenericEsmRecord, IReadOnlyList<RawSubrecord>?>? read = null)
    {
        ArgumentNullException.ThrowIfNull(records);
        var views = new List<DialoguePluginView>();
        var branches = new Dictionary<uint, DialoguePluginBranch>();
        var topics = new Dictionary<uint, DialoguePluginTopic>();
        var quests = new Dictionary<uint, DialoguePluginRecord>();
        var completeViews = true;
        var completeMembership = true;
        if (records.Game is not (BethesdaGame.Skyrim or BethesdaGame.Fallout4))
            return new(views, branches, topics, quests, false, false);

        var infoCounts = records.Dialogues.Where(info => info.TopicFormId is > 0)
            .GroupBy(info => info.TopicFormId!.Value)
            .ToDictionary(group => group.Key, group => group.Count());
        var genericIds = new HashSet<uint>();
        foreach (var group in records.GenericRecords.Where(record =>
                     record.RecordType is "DLVW" or "DLBR" or "DIAL" or "QUST").GroupBy(record => record.FormId))
        {
            token.ThrowIfCancellationRequested();
            genericIds.Add(group.Key);
            var record = group.First();
            var descriptor = record.RebasedOrigin?.Descriptor ?? record.Descriptor;
            var identity = group.Count() == 1 && descriptor?.IsDeleted != true
                ? Identity(record.FormId, record.RecordType, record.EditorId, record.FullName, index, primaryPlugin)
                : null;
            if (identity is null)
            {
                if (group.Any(item => item.RecordType == "DLVW")) completeViews = false;
                if (group.Any(item => item.RecordType == "DIAL")) completeMembership = false;
                continue;
            }
            if (record.RecordType == "QUST")
            {
                quests.Add(record.FormId, identity);
                continue;
            }

            var origin = record.RebasedOrigin;
            var stored = read is not null ? read(record) : record.ReadSubrecords() ?? origin?.ReadSubrecords();
            // This existing mapper requires a loaded owner and rejects clamped file-local slots.
            // Unlike the permissive display mapping, it cannot mistake a missing plugin link for an unrelated record.
            var fields = ReadFields(record.RecordType, records.Game, record.IsBigEndian, stored, origin?.MapScriptReference);
            switch (record.RecordType)
            {
                case "DLVW":
                    views.Add(new(identity, fields.Quest, fields.Branches, fields.Topics, fields.Readable));
                    completeViews &= fields.Readable;
                    break;
                case "DLBR":
                    branches.Add(record.FormId, new(identity, fields.Quest, fields.Start, fields.Readable));
                    break;
                case "DIAL":
                    topics.Add(record.FormId, new(identity, fields.Quest, fields.Branch,
                        infoCounts.GetValueOrDefault(record.FormId), fields.Readable));
                    completeMembership &= fields.Readable;
                    break;
            }
        }

        foreach (var group in records.DialogTopics.GroupBy(topic => topic.FormId))
        {
            token.ThrowIfCancellationRequested();
            var topic = group.First();
            if (genericIds.Contains(topic.FormId))
            {
                if (!topics.ContainsKey(topic.FormId)) completeMembership = false;
                continue;
            }
            if (group.Count() != 1 ||
                Identity(topic.FormId, "DIAL", topic.EditorId, topic.FullName, index, primaryPlugin) is not { } identity)
            {
                completeMembership = false;
                continue;
            }
            if (topics.TryAdd(topic.FormId, new(identity, topic.QuestFormId, null,
                    infoCounts.GetValueOrDefault(topic.FormId), false))) completeMembership = false;
        }
        foreach (var group in records.Quests.GroupBy(quest => quest.FormId))
        {
            token.ThrowIfCancellationRequested();
            var quest = group.First();
            if (group.Count() != 1 || genericIds.Contains(quest.FormId) || Identity(quest.FormId, "QUST", quest.EditorId, quest.FullName,
                    index, primaryPlugin) is not { } identity) continue;
            quests.TryAdd(quest.FormId, identity);
        }
        return new(views.OrderBy(view => view.Record.FormId).ToArray(), branches, topics, quests,
            completeViews, completeMembership);
    }

    private static DialoguePluginRecord? Identity(uint id, string signature, string? editorId, string? fullName,
        LoadOrderRecordIndex? index, string? primaryPlugin)
    {
        if (id == 0) return null;
        var name = !string.IsNullOrWhiteSpace(fullName) ? fullName :
            !string.IsNullOrWhiteSpace(editorId) ? editorId : $"{id:X8}";
        if (index is null) return new(id, id, signature, name, editorId, primaryPlugin,
            primaryPlugin is null ? [] : [primaryPlugin]);
        if (!index.Records.TryGetValue(id, out var identity) || identity.DeletedByWinner ||
            identity.TypeConflict || identity.HasAmbiguousWinningRecords || identity.Winner.WasClamped ||
            identity.Winner.Signature != signature) return null;
        return new(id, identity.Winner.FileLocalFormId, signature, name, editorId, identity.Winner.Plugin,
            identity.Versions.Select(version => version.Plugin).ToArray());
    }

    internal sealed record Fields(uint? Quest, uint? Start, uint? Branch, IReadOnlyList<DialoguePluginReference> Branches,
        IReadOnlyList<DialoguePluginReference> Topics, bool Readable);

    /// <summary>Reads only form references defined by Skyrim and Fallout 4's DLVW, DLBR and DIAL schemas.</summary>
    internal static Fields ReadFields(string type, BethesdaGame game, bool bigEndian,
        IReadOnlyList<RawSubrecord>? stored, Func<uint, uint?>? mapFormId = null)
    {
        if (stored is null) return new(null, null, null, [], [], false);
        var readable = true;
        var quests = new List<DialoguePluginReference>();
        var branches = new List<DialoguePluginReference>();
        var topics = new List<DialoguePluginReference>();
        var starts = new List<DialoguePluginReference>();
        foreach (var subrecord in stored)
        {
            var target = subrecord.Signature switch
            {
                "QNAM" => quests,
                "BNAM" when type is "DLVW" or "DIAL" => branches,
                "TNAM" when type == "DLVW" && game == BethesdaGame.Skyrim => topics,
                "SNAM" when type == "DLBR" => starts,
                _ => null
            };
            if (target is null) continue;
            if (subrecord.Data.Length != sizeof(uint))
            {
                readable = false;
                continue;
            }
            var id = RecordParserContext.ReadFormId(subrecord.Data, bigEndian);
            uint? mapped = id == 0 ? null : mapFormId is null ? id : mapFormId(id);
            if (id != 0 && mapped is null) readable = false;
            target.Add(new(id, mapped));
        }

        uint? Unique(IReadOnlyList<DialoguePluginReference> ids)
        {
            if (ids.Count > 1) readable = false;
            return ids.Count == 1 ? ids[0].FormId : null;
        }

        var quest = Unique(quests);
        var start = Unique(starts);
        var branch = type == "DIAL" ? Unique(branches) : null;
        return new(quest, start, branch, type == "DLVW" ? branches : [], topics, readable);
    }
}
