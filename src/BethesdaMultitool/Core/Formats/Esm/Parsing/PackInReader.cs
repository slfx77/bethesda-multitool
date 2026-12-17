using System.Buffers;
using BethesdaMultitool.Core.Utils;

namespace BethesdaMultitool.Core.Formats.Esm.Parsing;

/// <summary>
///     Reads which cell stores the objects of each pack-in (PKIN). Starfield places such a group as one reference; its
///     wall panels, pipes and rocks stand in a storage cell of their own, about the group's origin.
/// </summary>
internal static class PackInReader
{
    private const int RentedBytes = 1024;

    /// <summary>The storage cell of every pack-in in the load, by the pack-in's FormID.</summary>
    /// <param name="context">The load.</param>
    internal static Dictionary<uint, uint> Read(RecordParserContext context)
    {
        var cells = new Dictionary<uint, uint>();
        if (context.Accessor is null)
        {
            return cells;
        }

        var buffer = ArrayPool<byte>.Shared.Rent(RentedBytes);
        try
        {
            foreach (var record in context.GetRecordsByType("PKIN"))
            {
                if (context.ReadRecordData(record, buffer) is not ({ } data, var size))
                {
                    continue;
                }

                foreach (var sub in EsmSubrecordUtils.IterateSubrecords(data, size, record.IsBigEndian))
                {
                    if (sub is { Signature: "CNAM", DataLength: 4 })
                    {
                        cells.TryAdd(record.FormId,
                            RecordParserContext.ReadFormId(data.AsSpan(sub.DataOffset, 4), record.IsBigEndian));
                    }
                }
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }

        return cells;
    }
}
