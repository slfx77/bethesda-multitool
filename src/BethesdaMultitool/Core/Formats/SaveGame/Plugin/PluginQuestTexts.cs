using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.Esm.Localization;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Presentation.Profiles;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Decoding;
using BethesdaMultitool.Core.Utils;

namespace BethesdaMultitool.Core.Formats.SaveGame.Plugin;

/// <summary>What a plugin's quest says in words, by the numbers a save uses for them.</summary>
/// <param name="Journal">The journal texts by stage and place among the stage's entries, from 0.</param>
/// <param name="Objectives">The objectives' texts by their number.</param>
/// <param name="Aliases">The aliases' names by their number.</param>
internal sealed record PluginQuestTexts(IReadOnlyDictionary<(int Stage, int Entry), string> Journal,
    IReadOnlyDictionary<uint, string> Objectives, IReadOnlyDictionary<uint, string> Aliases)
{
    /// <summary>
    ///     Every journal entry of the quest in stored order, those without a text too. Oblivion saves number the entries
    ///     through the whole quest, later games within a stage.
    /// </summary>
    public IReadOnlyList<(int Stage, string? Text)> Entries { get; init; } = [];

    /// <summary>The texts of every quest of a loaded plugin. Read them while the plugin is open.</summary>
    public static Dictionary<uint, PluginQuestTexts> ReadAll(RecordCollection records)
    {
        var quests = new Dictionary<uint, PluginQuestTexts>();
        foreach (var record in records.GenericRecords.Where(record => record.RecordType == "QUST"))
        {
            if (record.DecodedTree is { } tree)
            {
                quests[record.FormId] = Read(tree, record.ReadSubrecords() ?? []);
            }
        }

        return quests;
    }

    /// <summary>
    ///     Reads a quest's decoded fields in stored order: INDX opens a stage, QSDT an entry of it and CNAM is the
    ///     entry's text; QOBJ opens an objective with the text NNAM. The aliases come from the stored subrecords, since
    ///     the decoder leaves them out: ALST or ALLS is an alias' number and ALID its name.
    /// </summary>
    internal static PluginQuestTexts Read(IReadOnlyList<DecodedNode> tree, IReadOnlyList<RawSubrecord> stored)
    {
        var journal = new Dictionary<(int, int), string>();
        var entries = new List<(int Stage, string? Text)>();
        var objectives = new Dictionary<uint, string>();
        int? stage = null;
        var entry = -1;
        uint? objective = null;
        foreach (var node in Flatten(tree))
        {
            switch (node.Signature)
            {
                case "INDX":
                    (stage, entry, objective) = ((int?)Number(node), -1, null);
                    break;
                case "QSDT":
                    entry++;
                    entries.Add((stage ?? -1, null));
                    break;
                case "CNAM" when stage is { } index && Text(node) is { } text:
                    journal.TryAdd((index, Math.Max(entry, 0)), text);
                    if (entry >= 0)
                    {
                        entries[^1] = (index, text);
                    }

                    break;
                case "QOBJ":
                    (stage, objective) = (null, (uint?)Number(node));
                    break;
                case "NNAM" when objective is { } index && Text(node) is { } text:
                    objectives.TryAdd(index, text);
                    break;
            }
        }

        return new PluginQuestTexts(journal, objectives, ReadAliases(stored)) { Entries = entries };
    }

    private static Dictionary<uint, string> ReadAliases(IReadOnlyList<RawSubrecord> stored)
    {
        var aliases = new Dictionary<uint, string>();
        uint? alias = null;
        foreach (var (signature, data) in stored)
        {
            if (signature is "ALST" or "ALLS" && data.Length == sizeof(uint))
            {
                alias = BinaryPrimitives.ReadUInt32LittleEndian(data);
            }
            else if (signature == "ALID" && alias is { } index)
            {
                aliases.TryAdd(index, EsmStringUtils.ReadNullTermString(data));
            }
        }

        return aliases;
    }

    private static IEnumerable<DecodedNode> Flatten(IEnumerable<DecodedNode> nodes) =>
        nodes.SelectMany(node => Flatten(node.Children).Prepend(node));

    /// <summary>A number, which Skyrim and Fallout 4 keep one level deeper for a stage.</summary>
    private static long? Number(DecodedNode node) =>
        DecodedTreeReader.Int(node) ?? DecodedTreeReader.Int(DecodedTreeReader.ChildByLabel(node, node.Label));

    /// <summary>The text, or null when there is none or the plugin's text tables do not hold it.</summary>
    private static string? Text(DecodedNode node)
    {
        var text = DecodedTreeReader.Str(node) ?? node.Value;
        return string.IsNullOrWhiteSpace(text) || text.StartsWith("<lstring #", StringComparison.Ordinal) ||
               text.StartsWith(LStringFieldKinds.NotFoundText, StringComparison.Ordinal)
            ? null
            : text;
    }
}
