using System.Buffers;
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

    // Fallout 4 only: its SCEN records as scenes and its quests' alias names (F4-SCENE-READ).
    private readonly Dictionary<uint, Dictionary<int, string>> _questAliases = [];
    private readonly List<SceneRecord> _scenes = [];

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
            var total = _context.ScanResult.MainRecords.Count;
            var done = 0;
            foreach (var record in _context.ScanResult.MainRecords)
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

        var dialogueTree = new DialogueTreeBuilder(_context).BuildDialogueTrees(_infos, _topics, []);

        return new RecordCollection
        {
            GenericRecords = generic,
            DialogTopics = _topics,
            Dialogues = _infos,
            DialogueTree = dialogueTree,
            Scenes = Fallout4SceneReader.WithAliasNames(_scenes, _questAliases),
            FormIdToEditorId = _context.FormIdToEditorId,
            FormIdToDisplayName = _context.FormIdToFullName,
            TotalRecordsProcessed = generic.Count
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
        ObjectBounds? bounds = null;
        var eagerDefinition = _treeSource is null ? _byType.GetValueOrDefault(record.RecordType) : null;
        var needsDialogueFields = _context.Game switch
        {
            BethesdaGame.Starfield => false, // Its dialogue comes from the typed parser.
            BethesdaGame.Fallout4 when record.RecordType is "SCEN" or "QUST" => true,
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
                case "FULL":
                    fullName = _context.ReadFullName(subData);
                    break;
                case "MODL" when modelPath == null:
                    modelPath = EsmStringUtils.ReadNullTermString(subData);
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
            ModelPath = modelPath,
            Bounds = bounds,
            DecodedTree = tree,
            TreeSource = _treeSource,
            Descriptor = _treeSource is null ? null : record,
            Offset = record.Offset,
            IsBigEndian = record.IsBigEndian
        };
    }

    /// <summary>
    ///     Builds the typed dialogue model for DIAL/INFO records (game-aware) alongside their generic
    ///     decode, so the Dialogue tab has data. Each schema game has its own extractor: Oblivion (inline
    ///     text, 20-byte CTDA), Skyrim (localized text, TRDT, 32-byte CTDA), and FO4/FO76 (localized text,
    ///     TRDA, 32-byte CTDA — FO76's INFO layout is identical to FO4's). No-op for every other type.
    ///     <para>
    ///         Fallout 4 alone (the game value, never a family; Fallout 76 is read later, after its own program): a
    ///         SCEN becomes a <see cref="SceneRecord" /> (<see cref="Fallout4SceneReader" />), a QUST gives its alias
    ///         names, and an INFO's form flags reach <see cref="Fallout4DialogueExtractor" />.
    ///     </para>
    /// </summary>
    private void ExtractDialogue(DetectedMainRecord record, string? editorId, IReadOnlyList<RawSubrecord> subrecords)
    {
        switch (record.RecordType)
        {
            case "DIAL":
                _topics.Add(BuildTopic(record.FormId, editorId, subrecords, record.IsBigEndian));
                break;
            case "INFO":
                var link = _infoLink.TryGetValue(record.FormId, out var l) ? l : default;
                var topic = link.Topic == 0 ? (uint?)null : link.Topic;
                _infos.Add(BuildInfo(
                    record.FormId, editorId, topic, link.Index, subrecords, record.IsBigEndian, record.Flags));
                break;
            case "SCEN" when _context.Game == BethesdaGame.Fallout4:
                _scenes.Add(Fallout4SceneReader.Read(record.FormId, editorId, subrecords, record.IsBigEndian));
                break;
            case "QUST" when _context.Game == BethesdaGame.Fallout4:
                _questAliases[record.FormId] = Fallout4SceneReader.ReadQuestAliases(subrecords, record.IsBigEndian);
                break;
        }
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
        // The form flags (0x40 an INFO group) are kept for Fallout 4 only; the extractor gates on the game.
        var extractor = DialogueExtractors.For(_context.Game);
        return extractor is Fallout4DialogueExtractor
            ? Fallout4DialogueExtractor.BuildInfo(
                formId, editorId, topic, index, subs, isBigEndian, _context, recordFlags)
            : extractor.BuildInfo(formId, editorId, topic, index, subs, isBigEndian, _context);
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
