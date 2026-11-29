using BethesdaMultitool.Core.Formats.Esm.Runtime;

namespace BethesdaMultitool.Core.Formats.Esm.Parsing;

/// <summary>Walks TES4 records in file order, including nested groups and Xbox TOFT blocks.</summary>
internal readonly ref struct EsmTes4RecordWalker
{
    // Full analysis receives the record's bytes. Mapped header scans read only the framing and use offsets for payloads.
    internal delegate void RecordVisitor(ReadOnlySpan<byte> bytes, long offset, MainRecordHeader header);

    private readonly ReadOnlySpan<byte> _data;
    private readonly IMemoryAccessor? _accessor;
    private readonly byte[]? _header;
    private readonly long _length;
    private readonly PluginFormat _format;
    private readonly bool _bigEndian;

    internal EsmTes4RecordWalker(ReadOnlySpan<byte> data, PluginFormat format, bool bigEndian)
    {
        _data = data;
        _length = data.Length;
        _format = format;
        _bigEndian = bigEndian;
    }

    internal EsmTes4RecordWalker(IMemoryAccessor accessor, long length, PluginFormat format, bool bigEndian)
    {
        _accessor = accessor;
        _length = length;
        _format = format;
        _bigEndian = bigEndian;
        _header = new byte[Math.Max(format.RecordHeaderSize, format.GroupHeaderSize)];
    }

    /// <summary>
    ///     Reports top-level progress and visits each physical record after the TES4 file header. An empty TOFT record
    ///     outside TOFT data is never visited; <paramref name="toftMarkers" />, when given, receives each one in file
    ///     order (its offset and FormID word: <see cref="OblivionConsoleWorldRegions" />).
    /// </summary>
    internal void Walk(RecordVisitor visit, List<GrupHeaderInfo>? groups, List<ToftMarker>? toftMarkers,
        Action<long>? progress, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var header = EsmParser.ParseRecordHeader(BytesAt(0), _bigEndian, _format);
        if (header?.Signature == "TES4")
        {
            WalkRange((long)_format.RecordHeaderSize + header.DataSize, _length, false, visit, groups, toftMarkers,
                progress, token);
        }
        token.ThrowIfCancellationRequested();
    }

    private long WalkRange(long offset, long end, bool inToft, RecordVisitor visit, List<GrupHeaderInfo>? groups,
        List<ToftMarker>? toftMarkers, Action<long>? progress, CancellationToken token)
    {
        while (offset <= _length - _format.RecordHeaderSize && offset < end)
        {
            progress?.Invoke(offset);
            token.ThrowIfCancellationRequested();
            if (inToft && end - offset < _format.RecordHeaderSize)
            {
                break;
            }
            var bytes = BytesAt(offset);
            if (bytes.StartsWith(_bigEndian ? "PURG"u8 : "GRUP"u8))
            {
                if (inToft)
                {
                    break;
                }
                var group = EsmParser.ParseGroupHeader(bytes, _bigEndian, _format);
                if (group is null || group.GroupSize < _format.GroupHeaderSize)
                {
                    break;
                }
                groups?.Add(new GrupHeaderInfo
                {
                    Offset = offset, GroupSize = group.GroupSize, GroupType = group.GroupType,
                    Label = group.Label, Stamp = group.Stamp
                });
                var declaredEnd = offset + group.GroupSize;
                var actualEnd = WalkRange(offset + _format.GroupHeaderSize, declaredEnd, false, visit, groups,
                    toftMarkers, null, token);
                offset = Math.Max(actualEnd, declaredEnd);
                continue;
            }

            var header = EsmParser.ParseRecordHeader(bytes, _bigEndian, _format);
            if (header is null)
            {
                break;
            }
            var payload = offset + _format.RecordHeaderSize;
            var next = payload + header.DataSize;
            if (inToft && next > end)
            {
                break;
            }
            if (header.Signature == "TOFT")
            {
                if (header.DataSize > 0)
                {
                    WalkRange(payload, next, true, visit, groups, toftMarkers, null, token);
                }
                else if (!inToft)
                {
                    toftMarkers?.Add(new ToftMarker(offset, header.FormId));
                }
            }
            else
            {
                visit(bytes, offset, header);
            }
            offset = next;
        }
        return offset;
    }

    private ReadOnlySpan<byte> BytesAt(long offset)
    {
        if (_accessor is null)
        {
            return _data[(int)offset..];
        }
        var buffer = _header!;
        var count = (int)Math.Min(buffer.Length, _length - offset);
        if (_accessor.ReadArray(offset, buffer, 0, count) != count)
        {
            throw new EndOfStreamException("The plugin ended while reading a record header.");
        }
        return buffer.AsSpan(0, count);
    }
}
