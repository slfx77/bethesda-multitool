using System.Buffers;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Utils;

namespace BethesdaMultitool.Core.Formats.Esm.Parsing;

/// <summary>
///     Reads the model and bounds of the placeable records that none of the typed parses cover, so that a reference to
///     one gets its model like every other. Without them the maps left out Oblivion's clothes and alchemy apparatus,
///     Skyrim's soul gems, scrolls and hazards, and Fallout 76's traps, caps, plants and ore veins.
/// </summary>
internal static class PlaceableModelReader
{
    private const int RentedBytes = 4096;

    private static readonly string[] ModelTypes = ["CLOT", "APPA", "SLGM", "SCRL", "HAZD", "TRAP", "CNCY"];

    private static readonly string[] ListTypes = ["LVLI", "LVLP"];

    /// <summary>Adds the models and bounds to the two indexes and returns what the placed leveled lists show.</summary>
    /// <param name="context">The load, whose records are read once more.</param>
    /// <param name="boundsIndex">The bounds by FormID; an entry already there stays.</param>
    /// <param name="modelIndex">The models by FormID; an entry already there stays.</param>
    internal static LeveledModelChoices? Read(
        RecordParserContext context,
        Dictionary<uint, ObjectBounds> boundsIndex,
        Dictionary<uint, string> modelIndex)
    {
        if (context.Accessor is null)
        {
            return null;
        }

        var lists = new Dictionary<uint, LeveledModelList>();
        var buffer = ArrayPool<byte>.Shared.Rent(RentedBytes);
        try
        {
            foreach (var record in ModelTypes.SelectMany(context.GetRecordsByType))
            {
                if (context.ReadRecordData(record, buffer) is not ({ } data, var size))
                {
                    continue;
                }

                var (path, bounds) = ReadRecord(data, size, record.IsBigEndian, null);
                if (bounds is not null)
                {
                    boundsIndex.TryAdd(record.FormId, bounds);
                }

                if (!string.IsNullOrEmpty(path))
                {
                    modelIndex.TryAdd(record.FormId, path);
                }
            }

            foreach (var record in ListTypes.SelectMany(context.GetRecordsByType))
            {
                if (context.ReadRecordData(record, buffer) is not ({ } data, var size))
                {
                    continue;
                }

                var entries = new List<uint>();
                var (path, bounds) = ReadRecord(data, size, record.IsBigEndian, entries);
                lists[record.FormId] = new LeveledModelList(
                    string.IsNullOrEmpty(path) ? null : new LeveledModel(path, bounds), entries);
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }

        return LeveledModelChoices.Build(lists, modelIndex, boundsIndex);
    }

    /// <summary>Reads one record's first model and its bounds, and the unconditional entries of a leveled list.</summary>
    private static (string? Path, ObjectBounds? Bounds) ReadRecord(
        byte[] data, int size, bool bigEndian, List<uint>? entries)
    {
        string? path = null;
        ObjectBounds? bounds = null;
        var entryIsOpen = false;
        foreach (var sub in EsmSubrecordUtils.IterateSubrecords(data, size, bigEndian))
        {
            var content = data.AsSpan(sub.DataOffset, sub.DataLength);
            switch (sub.Signature)
            {
                case "MODL" when path is null:
                    path = EsmStringUtils.ReadNullTermString(content);
                    break;
                case "OBND" when sub.DataLength == 12:
                    bounds = RecordParserContext.ReadObjectBounds(content, bigEndian);
                    break;
                // An entry is its FormID alone, or a level, the FormID and a count.
                case "LVLO" when entries is not null && sub.DataLength >= 4:
                    entries.Add(RecordParserContext.ReadFormId(sub.DataLength >= 8 ? content[4..] : content, bigEndian));
                    entryIsOpen = true;
                    break;
                // Conditions follow their entry: Fallout 76 lists its irradiated plants and its event ores so.
                case "CTDA" when entryIsOpen:
                    entries!.RemoveAt(entries.Count - 1);
                    entryIsOpen = false;
                    break;
            }
        }

        return (path, bounds);
    }
}
