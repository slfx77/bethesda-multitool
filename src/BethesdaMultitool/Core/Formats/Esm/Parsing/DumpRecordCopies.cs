using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Utils;

namespace BethesdaMultitool.Core.Formats.Esm.Parsing;

/// <summary>
///     The copies a memory dump holds of one record. The game reads a plugin through buffers, so a stretch of it can be
///     in memory more than once: as read, read again into a second buffer, and turned into the machine's byte order. A
///     freed buffer keeps record headers while new data lies over the rest.
/// </summary>
/// <remarks>
///     Measured on December 15, 2026 over the 50 New Vegas dumps: the copies of a record have one size and one set
///     of flags, and every copy whose fields fill it exactly has the same fields. In 31 of the 47 cells with two
///     copies the first copy is torn and the second is whole.
/// </remarks>
internal sealed class DumpRecordCopies
{
    private readonly Dictionary<long, List<long>> _offsetsByKept;

    private DumpRecordCopies(List<DetectedMainRecord> kept, Dictionary<long, List<long>> offsetsByKept)
    {
        Kept = kept;
        _offsetsByKept = offsetsByKept;
    }

    /// <summary>The records with one copy of each, in file order.</summary>
    internal List<DetectedMainRecord> Kept { get; }

    /// <summary>Where every copy of a kept record starts, the kept one included.</summary>
    /// <param name="record">One of <see cref="Kept" />.</param>
    /// <returns>The offsets in file order.</returns>
    internal IReadOnlyList<long> Offsets(DetectedMainRecord record)
    {
        return _offsetsByKept.TryGetValue(record.Offset, out var offsets) ? offsets : [record.Offset];
    }

    /// <summary>
    ///     Keeps the first whole copy of each record, or the first when none is whole. Whole records of one id and size
    ///     with DIFFERENT fields are no copies (the halves of a split Xbox 360 INFO): each stays.
    /// </summary>
    /// <param name="records">The scan's records, in file order.</param>
    /// <param name="fields">A record's fields and their lengths; null when they do not fill it exactly.</param>
    /// <returns>The kept records and where their copies are.</returns>
    internal static DumpRecordCopies Find(IReadOnlyList<DetectedMainRecord> records,
        Func<DetectedMainRecord, string?> fields)
    {
        var dropped = new HashSet<long>();
        var offsetsByKept = new Dictionary<long, List<long>>();

        // A group header's "id" is its label, which every group of one parent shares.
        foreach (var copies in records.Where(static record => record.RecordType != "GRUP")
                     .GroupBy(static record => (record.RecordType, record.FormId, record.DataSize))
                     .Select(static group => group.ToList()).Where(static copies => copies.Count > 1))
        {
            var read = copies.ConvertAll(copy => (copy.Offset, Fields: fields(copy)));

            // A torn copy counts as one of the first whole record.
            var firstWhole = read.Find(static copy => copy.Fields is not null).Fields;
            foreach (var same in read.GroupBy(copy => copy.Fields ?? firstWhole))
            {
                var kept = same.FirstOrDefault(static copy => copy.Fields is not null, same.First()).Offset;
                offsetsByKept[kept] = same.Select(static copy => copy.Offset).ToList();
                dropped.UnionWith(offsetsByKept[kept].Where(offset => offset != kept));
            }
        }

        return new DumpRecordCopies(records.Where(record => !dropped.Contains(record.Offset)).ToList(), offsetsByKept);
    }
}
