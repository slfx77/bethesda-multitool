namespace BethesdaMultitool.Core.Formats.Esm.RecordModel.Decoding;

/// <summary>
///     What a schema decode left unexplained, counted by <see cref="SchemaDecodeDiagnostics" /> (SF-SCHEMA rule R-D8,
///     Starfield only). BMT's own bookkeeping: none of these is an engine rule.
/// </summary>
public enum SchemaDecodeIssue
{
    /// <summary>A subrecord no member of the record accepts; it is kept as a raw node under its own signature.</summary>
    Unmatched,

    /// <summary>
    ///     A subrecord no member at or after the walk's cursor accepts, bound by the record-level fallback to the first
    ///     member anywhere that accepts it (R-D5).
    /// </summary>
    OutOfOrder,

    /// <summary>A signed member whose decode stopped before the end of its subrecord (bytes left over).</summary>
    Leftover,

    /// <summary>
    ///     A struct whose data ended before a member it requires (below its <c>OptionalFromElement</c>, or any member
    ///     when it has none), a scalar, count or length prefix that did not fit, or an element cut by the end of data.
    /// </summary>
    Truncated,

    /// <summary>
    ///     A raw node by declaration: an opaque member, a byte array without a fixed size, a union with a decider BMT
    ///     does not implement, or a varint or terminator count.
    /// </summary>
    Opaque,

    /// <summary>
    ///     Informational: a group walk ended early on a subrecord that one of the group's own members (other than its
    ///     first) would accept before the cursor (R-D5).
    /// </summary>
    GroupEnded
}
