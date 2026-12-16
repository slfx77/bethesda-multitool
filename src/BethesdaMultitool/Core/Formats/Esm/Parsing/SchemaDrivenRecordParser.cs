using System.Buffers;
using System.Collections.Frozen;
using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue.Scenes;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using BethesdaMultitool.Core.Formats.Esm.Parsing.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Parsing.Handlers;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Decoding;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Schema;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Utils;

namespace BethesdaMultitool.Core.Formats.Esm.Parsing;

/// <summary>
///     A game-agnostic record parser driven entirely by a generated <see cref="RecordDef" /> schema
///     (<see cref="RecordModel.EsmSchemas" />). It decodes <em>every</em> top-level record of a plugin into
///     a <see cref="GenericEsmRecord" /> carrying an ordered, labeled <see cref="DecodedNode" /> tree, so a
///     game whose layouts diverge from the hand-written FNV handlers (Oblivion, Skyrim, FO4, and
///     FO76) is read correctly without a bespoke typed handler per type. Mirrors the role of
///     <see cref="Tes3.Tes3RecordParser" /> for the post-TES3 (6-byte subrecord) family.
///     <para>
///         A console split INFO (the Skyrim and Oblivion Xbox 360 masters store most INFO records as two records with
///         one FormID; <see cref="ConsoleSplitInfo" />) is read as ONE record, its typed INFO and its generic record,
///         after every record is read and before the dialogue tree is built (<see cref="MergeConsoleSplitInfos" />).
///     </para>
/// </summary>
internal sealed class SchemaDrivenRecordParser(RecordParserContext context, IReadOnlyList<RecordDef> schema)
{
    /// <summary>
    ///     Per-cell child / placement record types: extremely high volume (REFR alone is ~90% of an
    ///     Oblivion plugin — ~1.07M of 1.16M records) and not browsable base definitions. The Records tab
    ///     lists base records, not the millions of placed instances, so decoding every one into a field
    ///     tree is pure waste (the bulk of parse time and retained memory). Skipping them keeps the read
    ///     fast and the browser usable; placement/world structure is out of scope for the schema read path.
    /// </summary>
    private static readonly HashSet<string> NonBrowsableChildTypes = new(StringComparer.Ordinal)
    {
        "REFR", "ACHR", "ACRE", "PGRD", "PGRE", "PMIS", "LAND", "NAVM", "ROAD",
        "PARW", "PBAR", "PBEA", "PCON", "PFLA", "PHZD", "PWAT"
    };

    private readonly Dictionary<string, RecordDef> _byType = BuildIndex(schema);
    private readonly RecordParserContext _context = context;
    private readonly List<DialogueRecord> _infos = [];
    private readonly List<QuestRecord> _quests = [];

    // Scene actors refer to alias IDs in their owning quest.
    private readonly Dictionary<uint, Dictionary<int, string>> _questAliases = [];
    private readonly List<SceneRecord> _scenes = [];

    // Every INFO record of a Skyrim or Oblivion load read from a file, for the console split INFO rule; empty for
    // every other load.
    private readonly List<ConsoleSplitInfoCandidate> _splitCandidates = [];

    // The game's response group (ConsoleSplitInfo.ResponseSignatures): Skyrim's or Oblivion's, null for every other
    // game, which never pairs.
    private readonly FrozenSet<string>? _splitResponseSignatures = ConsoleSplitInfo.ResponseSignatures(context.Game);

    // Typed dialogue, built game-aware from DIAL/INFO so the Dialogue tab works (the shared
    // DialogueTreeBuilder consumes these). Populated as a side effect while decoding records.
    private readonly List<DialogTopicRecord> _topics = [];

    /// <summary>
    ///     The lazy decoder every parsed record points at, or null when the record set has no file
    ///     behind it (synthesized DMP records, hand-built test fixtures) and trees must therefore be
    ///     materialized during the parse as before.
    /// </summary>
    private readonly DecodedTreeSource? _treeSource =
        DecodedTreeSource.CanServe(context) ? new DecodedTreeSource(context, BuildIndex(schema)) : null;

    // INFO FormID -> (parent topic FormID, ordering index within the topic), from the GRUP-based
    // TopicToInfoMap the analyzer already built (structural, game-agnostic).
    private Dictionary<uint, (uint Topic, ushort Index)> _infoLink = [];

    public RecordCollection ParseAll(IProgress<(int percent, string phase)>? progress = null)
    {
        _infoLink = BuildInfoLink(_context.ScanResult.TopicToInfoMap);

        var generic = new List<GenericEsmRecord>();
        var buffer = ArrayPool<byte>.Shared.Rent(64 * 1024);
        try
        {
            var total = _context.DistinctRecords.Count;
            var done = 0;
            foreach (var record in _context.DistinctRecords)
            {
                if (!NonBrowsableChildTypes.Contains(record.RecordType))
                {
                    generic.Add(ParseRecord(record, buffer));
                }

                if (++done % 16384 == 0)
                {
                    progress?.Report((total == 0 ? 100 : (int)(done * 100L / total), "Decoding records..."));
                }
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }

        progress?.Report((100, "Complete"));

        // The stored records, counted before a console split INFO's two records become one: `stats` keeps reporting
        // what the file holds.
        var storedRecords = generic.Count;
        MergeConsoleSplitInfos(generic);

        var dialogueTree = new DialogueTreeBuilder(_context).BuildDialogueTrees(_infos, _topics, _quests);

        return new RecordCollection
        {
            GenericRecords = generic,
            Quests = _quests,
            DialogTopics = _topics,
            Dialogues = _infos,
            DialogueTree = dialogueTree,
            Scenes = Fallout4SceneReader.WithAliasNames(_scenes, _questAliases),
            FormIdToEditorId = _context.FormIdToEditorId,
            FormIdToDisplayName = _context.FormIdToFullName,
            TotalRecordsProcessed = storedRecords
            // UnparsedTypeCounts left empty: browsable records are decoded; placement children are skipped.
        };
    }

    /// <summary>Inverts the topic-&gt;infos GRUP map into info-&gt;(topic, order-index) for INFO linkage.</summary>
    private static Dictionary<uint, (uint Topic, ushort Index)> BuildInfoLink(
        Dictionary<uint, List<uint>> topicToInfo)
    {
        var link = new Dictionary<uint, (uint, ushort)>();
        foreach (var (topic, infos) in topicToInfo)
        {
            for (var i = 0; i < infos.Count; i++)
            {
                link[infos[i]] = (topic, (ushort)i);
            }
        }

        return link;
    }

    private GenericEsmRecord ParseRecord(DetectedMainRecord record, byte[] buffer)
    {
        var recordData = _context.ReadRecordData(record, buffer);
        if (recordData == null)
        {
            if (record.RecordType == "INFO")
            {
                // Unread, it is whole, and still counts toward its FormID's records (ConsoleSplitInfo.FindPairs).
                NoteSplitCandidate(record, null);
            }

            return new GenericEsmRecord
            {
                FormId = record.FormId,
                RecordType = record.RecordType,
                EditorId = _context.GetEditorId(record.FormId),
                FullName = _context.FormIdToFullName.GetValueOrDefault(record.FormId),
                Offset = record.Offset,
                IsBigEndian = record.IsBigEndian
            };
        }

        var (data, dataSize) = recordData.Value;

        string? editorId = null;
        string? fullName = null;
        string? modelPath = null;
        string? maleWorldModelPath = null;
        string? femaleWorldModelPath = null;
        var isArmor = record.RecordType == "ARMO";
        ObjectBounds? bounds = null;
        // True from an OBTE to the STOP that closes it (Fallout 4, Fallout 76, Starfield): those subrecords are the
        // record's object templates, and a FULL there names one template, never the record. The record's own FULL
        // lies outside: before OBTE on weapons and armor, after the STOP on actors. Only OBTE opens a run: Starfield
        // closes other groups with STOP too.
        var inObjectTemplates = false;
        var eagerDefinition = _treeSource is null ? _byType.GetValueOrDefault(record.RecordType) : null;
        var needsDialogueFields = _context.Game switch
        {
            BethesdaGame.Starfield or BethesdaGame.Fallout4 or BethesdaGame.Fallout76
                when record.RecordType is "SCEN" or "QUST" => true,
            _ => record.RecordType is "DIAL" or "INFO"
        };
        // The summary below reads spans directly. Only eager trees and typed dialogue readers
        // consume raw subrecords here. File-backed trees read their own fields on first access.
        List<RawSubrecord>? subrecords = eagerDefinition is not null || needsDialogueFields ? [] : null;

        foreach (var sub in EsmSubrecordUtils.IterateSubrecords(data, dataSize, record.IsBigEndian))
        {
            var subData = data.AsSpan(sub.DataOffset, sub.DataLength);
            switch (sub.Signature)
            {
                case "EDID":
                    editorId = EsmStringUtils.ReadNullTermString(subData);
                    if (!string.IsNullOrEmpty(editorId))
                    {
                        _context.FormIdToEditorId[record.FormId] = editorId;
                    }

                    break;
                case "OBTE":
                    inObjectTemplates = true;
                    break;
                case "STOP":
                    inObjectTemplates = false;
                    break;
                case "FULL" when !inObjectTemplates:
                    fullName = _context.ReadFullName(subData);
                    break;
                case "MODL" when isArmor && ItemRecordHandler.IsModernArmorAddonReference(_context.Game, subData):
                    break;
                case "MODL" when modelPath == null:
                    modelPath = EsmStringUtils.ReadNullTermString(subData);
                    break;
                // Placed armor uses the dropped model. The generic fallback must agree with the typed world index.
                case "MOD2" when isArmor:
                    maleWorldModelPath = EsmStringUtils.ReadNullTermString(subData);
                    break;
                case "MOD4" when isArmor:
                    femaleWorldModelPath = EsmStringUtils.ReadNullTermString(subData);
                    break;
                case "OBND" when sub.DataLength == 12:
                    bounds = RecordParserContext.ReadObjectBounds(subData, record.IsBigEndian);
                    break;
            }

            subrecords?.Add(new RawSubrecord(sub.Signature, subData.ToArray()));
        }

        // Decode now only when there is no file to re-read later. With an accessor the tree is left to
        // DecodedTreeSource: these are read one record at a time by the browser, the CLI show
        // renderers and the presentation profiles, and never by the render path, so materializing all
        // of them up front bought nothing and cost 1,873 MB on Fallout 76.
        IReadOnlyList<DecodedNode>? tree = null;
        if (eagerDefinition is not null && subrecords is not null)
        {
            tree = SchemaRecordDecoder.Decode(
                eagerDefinition, subrecords, record.IsBigEndian, game: _context.Game, formVersion: record.FormVersion,
                localizedStrings: _context.LocalizedStrings);
        }

        if (!string.IsNullOrEmpty(fullName))
        {
            _context.FormIdToFullName.TryAdd(record.FormId, fullName);
        }

        if (needsDialogueFields && subrecords is not null)
        {
            ExtractDialogue(record, editorId, subrecords);
        }

        return new GenericEsmRecord
        {
            FormId = record.FormId,
            RecordType = record.RecordType,
            EditorId = editorId ?? _context.GetEditorId(record.FormId),
            FullName = fullName,
            ModelPath = maleWorldModelPath ?? femaleWorldModelPath ?? modelPath,
            Bounds = bounds,
            DecodedTree = tree,
            TreeSource = _treeSource,
            Descriptor = _treeSource is null ? null : record,
            Offset = record.Offset,
            IsBigEndian = record.IsBigEndian
        };
    }

    /// <summary>Build typed dialogue alongside the generic record, using the selected game's layout.</summary>
    private void ExtractDialogue(DetectedMainRecord record, string? editorId, IReadOnlyList<RawSubrecord> subrecords)
    {
        switch (record.RecordType)
        {
            case "DIAL":
                var dialogueTopic = BuildTopic(record.FormId, editorId, subrecords, record.IsBigEndian);
                _topics.Add(_context.Game == BethesdaGame.Starfield
                    ? dialogueTopic with { Offset = record.Offset, RawRecordOffset = record.Offset }
                    : dialogueTopic);
                break;
            case "INFO":
                var link = _infoLink.TryGetValue(record.FormId, out var l) ? l : default;
                var topic = link.Topic == 0 ? (uint?)null : link.Topic;
                NoteSplitCandidate(record, subrecords);
                var info = BuildInfo(record.FormId, editorId, topic, link.Index, subrecords, record.IsBigEndian,
                    record.Flags);
                _infos.Add(_context.Game == BethesdaGame.Starfield
                    ? info with
                    {
                        Offset = record.Offset,
                        RawRecordOffset = record.Offset,
                        RawParentTopicFormIds = topic.HasValue ? [topic.Value] : []
                    }
                    : info);
                break;
            case "SCEN" when _context.Game == BethesdaGame.Starfield:
                _scenes.Add(Fallout4SceneReader.Read(record.FormId, editorId, subrecords, record.IsBigEndian,
                    BethesdaGame.Starfield));
                break;
            case "QUST" when _context.Game == BethesdaGame.Starfield:
                _quests.Add(StarfieldDialogueQuestReader.Read(record, editorId, subrecords, _context));
                _questAliases[record.FormId] = Fallout4SceneReader.ReadQuestAliases(subrecords, record.IsBigEndian,
                    BethesdaGame.Starfield);
                break;
            case "SCEN" when _context.Game is BethesdaGame.Fallout4 or BethesdaGame.Fallout76:
                _scenes.Add(Fallout4SceneReader.Read(record.FormId, editorId, subrecords, record.IsBigEndian,
                    _context.Game));
                break;
            case "QUST" when _context.Game is BethesdaGame.Fallout4 or BethesdaGame.Fallout76:
                _questAliases[record.FormId] = Fallout4SceneReader.ReadQuestAliases(subrecords, record.IsBigEndian,
                    _context.Game);
                break;
        }
    }

    /// <summary>
    ///     Notes one INFO record for the console split INFO rule (<see cref="ConsoleSplitInfo" />), before its typed
    ///     INFO is added (its index in the dialogue list is the list's count). Only a Skyrim or Oblivion load read from
    ///     a file notes any: every other game has no response group, and a context without an accessor reads no
    ///     record's bytes (RecordParserContext.ReadRecordData), so the eager path has nothing to pair.
    ///     <paramref name="subrecords" /> is null for a record that could not be read.
    /// </summary>
    private void NoteSplitCandidate(DetectedMainRecord record, IReadOnlyList<RawSubrecord>? subrecords)
    {
        if (_splitResponseSignatures is not { } responseSignatures || _treeSource is null)
        {
            return;
        }

        var half = subrecords is null
            ? ConsoleSplitInfoHalf.Whole
            : ConsoleSplitInfo.Classify(responseSignatures, subrecords);
        _splitCandidates.Add(new ConsoleSplitInfoCandidate(
            record.FormId, record.Offset, half, subrecords is null ? -1 : _infos.Count, record));
    }

    /// <summary>
    ///     Reads each console split INFO pair (<see cref="ConsoleSplitInfo.FindPairs" />) as one record: the base
    ///     half's typed INFO takes the response half's lines (<see cref="ConsoleSplitInfo.Merge" />), the base half's
    ///     generic record takes the response half's header (<see cref="GenericEsmRecord.SplitResponseDescriptor" />,
    ///     through which its tree and stored subrecords read both records), and the response half's typed INFO and
    ///     generic record go. Every other record keeps its place. Per plugin and before any load-order merge, so an
    ///     override in another plugin never pairs with a master's record; a load with no pair (every PC plugin, every
    ///     game but Skyrim and Oblivion) is left exactly as read.
    /// </summary>
    private void MergeConsoleSplitInfos(List<GenericEsmRecord> generic)
    {
        var pairs = ConsoleSplitInfo.FindPairs(_splitCandidates);
        _splitCandidates.Clear();
        if (pairs.Count == 0)
        {
            return;
        }

        var responseByBase = new Dictionary<(uint FormId, long Offset), DetectedMainRecord>(pairs.Count);
        var responseHalves = new HashSet<(uint FormId, long Offset)>();
        var droppedInfos = new HashSet<int>();
        foreach (var pair in pairs)
        {
            _infos[pair.Base.InfoIndex] =
                ConsoleSplitInfo.Merge(_infos[pair.Base.InfoIndex], _infos[pair.Response.InfoIndex]);
            droppedInfos.Add(pair.Response.InfoIndex);
            responseByBase[(pair.Base.FormId, pair.Base.Offset)] = pair.Response.Descriptor;
            responseHalves.Add((pair.Response.FormId, pair.Response.Offset));
        }

        var keptInfos = 0;
        for (var i = 0; i < _infos.Count; i++)
        {
            if (!droppedInfos.Contains(i))
            {
                _infos[keptInfos++] = _infos[i];
            }
        }

        _infos.RemoveRange(keptInfos, _infos.Count - keptInfos);

        var kept = 0;
        for (var i = 0; i < generic.Count; i++)
        {
            var record = generic[i];
            if (record.RecordType == "INFO")
            {
                if (responseHalves.Contains((record.FormId, record.Offset)))
                {
                    continue;
                }

                if (responseByBase.TryGetValue((record.FormId, record.Offset), out var responseHalf))
                {
                    record = record with { SplitResponseDescriptor = responseHalf };
                }
            }

            generic[kept++] = record;
        }

        generic.RemoveRange(kept, generic.Count - kept);
        Logger.Instance.Info(
            "[Semantic Parse] {0}: {1} Xbox 360 split INFO pairs read as one record each (ConsoleSplitInfo)",
            _context.Game, pairs.Count);
    }

    private DialogTopicRecord BuildTopic(
        uint formId, string? editorId, IReadOnlyList<RawSubrecord> subs, bool isBigEndian)
    {
        return DialogueExtractors.For(_context.Game).BuildTopic(formId, editorId, subs, isBigEndian, _context);
    }

    private DialogueRecord BuildInfo(
        uint formId, string? editorId, uint? topic, ushort index, IReadOnlyList<RawSubrecord> subs,
        bool isBigEndian, uint recordFlags)
    {
        return DialogueExtractors.For(_context.Game) switch
        {
            StarfieldDialogueExtractor => StarfieldDialogueExtractor.BuildInfo(
                formId, editorId, topic, index, subs, isBigEndian, _context, recordFlags),
            Fallout4DialogueExtractor => Fallout4DialogueExtractor.BuildInfo(
                formId, editorId, topic, index, subs, isBigEndian, _context, recordFlags),
            var extractor => extractor.BuildInfo(formId, editorId, topic, index, subs, isBigEndian, _context)
        };
    }

    private static Dictionary<string, RecordDef> BuildIndex(IReadOnlyList<RecordDef> schema)
    {
        var map = new Dictionary<string, RecordDef>(StringComparer.Ordinal);
        foreach (var record in schema)
        {
            map[record.Signature] = record;
        }

        return map;
    }
}
