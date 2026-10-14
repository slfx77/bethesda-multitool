using System.Buffers.Binary;
using System.Text;

namespace BethesdaMultitool.Core.Modeling.Nif;

/// <summary>
///     The bounded header walk behind <see cref="NifModelReader.Probe" /> for the cut-1a key (20.2.0.7, user 11,
///     BS 14 to 34) and, since cut 2, the 20.0.0.4 <c>.kf</c> key. It starts after the BS version, reads the
///     BSStreamHeader fields (Author, Process Script, Export Script, and since cut-2 package K6 the Max Filepath
///     nif.xml stores from BS 103, the Fallout 4 key's fourth string; since cut-2 package K7, above BS 130, the uint
///     Unknown Int nif.xml stores after Author in place of Process Script, the Fallout 76 key's layout; since cut-2
///     package K10, from BS 170, the ExportDataSF Unknown Data in place of Max Filepath, the Starfield keys' layout:
///     <see cref="StreamHeaderLayout" />), the block-type table, the per-block type indices, then the sizes (20.2.0.5
///     and later), the string table (20.1.0.1 and later) and the groups, and reports exactly where a 64 KiB prefix ran
///     out. A 20.0.0.4 header has neither the Block Size array nor the string table, so its walk ends after the groups
///     with <see cref="HasBlockSizes" /> false and the footer out of the probe's reach; so do the Gamebryo 10.x headers
///     (cut-2 package K9), of which 10.0.1.0 stores no BSStreamHeader at all (the walk then starts at Num Block Types).
///     <c>NifParser.Parse</c> cannot be used on a prefix because it returns null both for a header that does not fit
///     and for a malformed one; this walk tells the two apart and keeps the type table it did read.
/// </summary>
/// <remarks>
///     Byte order follows NifParser and <c>NifHeaderLayout</c>: from Num Block Types on, everything is in the file's
///     body order. Plausibility limits mirror NifParser: at most 100,000 blocks, type names of at most 256 bytes,
///     strings of at most 65,536 bytes, type indices inside the type table, block sizes that fit an int.
/// </remarks>
internal sealed class NifModelProbeHeader
{
    private const uint MaximumBlockCount = 100000;
    private const uint MaximumTypeNameLength = 256;
    private const uint MaximumStringLength = 65536;

    /// <summary>
    ///     The first BS version whose BSStreamHeader stores Max Filepath after Export Script (nif.xml: BS 103 to 169;
    ///     cut-2 package K6, for the Fallout 4 key's BS 130).
    /// </summary>
    public const uint FirstBsVersionWithMaxFilepath = 103;

    /// <summary>
    ///     The first BS version whose BSStreamHeader stores the uint Unknown Int after Author and no Process Script
    ///     (nif.xml: "BS Version #GT# 130" and "BS Version #LT# 131"; cut-2 package K7, for the Fallout 76 key's BS 155).
    /// </summary>
    public const uint FirstBsVersionWithUnknownInt = 131;

    /// <summary>The name <see cref="StreamHeaderLayout" /> gives the uint Unknown Int; every other entry is an export string.</summary>
    public const string UnknownIntField = "unknownInt";

    /// <summary>
    ///     The first BS version whose BSStreamHeader stores the ExportDataSF Unknown Data after Export Script and no
    ///     Max Filepath (nif.xml: "BS Version #GTE# 170" and "BS Version #LT# 170"; cut-2 package K10, for the
    ///     Starfield keys).
    /// </summary>
    public const uint FirstBsVersionWithUnknownData = 170;

    /// <summary>
    ///     The name <see cref="StreamHeaderLayout" /> gives the ExportDataSF Unknown Data (cut-2 package K10): a length
    ///     byte and that many bytes, the shape of an export string, so the walk reads it as one; its bytes are not
    ///     text.
    /// </summary>
    public const string UnknownDataField = "unknownData";

    private NifModelProbeHeader()
    {
    }

    /// <summary>How far the walk got.</summary>
    public NifModelProbeHeaderStatus Status { get; private init; }

    /// <summary>What was being read when the prefix ran out, or what is implausible; null when complete.</summary>
    public string? Problem { get; private init; }

    /// <summary>The bytes examined from the start of the content (the header end when complete).</summary>
    public int ExaminedBytes { get; private init; }

    /// <summary>One past the header (valid when <see cref="Status" /> is Complete).</summary>
    public int HeaderEnd { get; private init; }

    /// <summary>The block-type names read so far, as Latin-1 text.</summary>
    public IReadOnlyList<string> BlockTypeNames { get; private init; } = [];

    /// <summary>The per-block type indices read so far (complete only when the walk passed them).</summary>
    public IReadOnlyList<ushort> BlockTypeIndices { get; private init; } = [];

    /// <summary>The per-block sizes (complete only when the walk passed them; empty when the header stores none).</summary>
    public IReadOnlyList<uint> BlockSizes { get; private init; } = [];

    /// <summary>True when the header stores a Block Size array (20.2.0.5 and later), so a complete walk locates the footer.</summary>
    public bool HasBlockSizes { get; private init; }

    /// <summary>Walks the header from <paramref name="start" /> (the first export string) through the groups.</summary>
    /// <param name="content">The bounded prefix, starting at file offset 0.</param>
    /// <param name="start">
    ///     The offset of the Author export string (one past the BS version), or of Num Block Types when
    ///     <paramref name="hasStreamHeader" /> is false.
    /// </param>
    /// <param name="blockCount">The header's Num Blocks.</param>
    /// <param name="bigEndian">Whether the body byte order is big-endian (endian byte 0).</param>
    /// <param name="hasBlockSizes">Whether the header stores the Block Size array (20.2.0.5 and later).</param>
    /// <param name="hasStringTable">Whether the header stores the string table (20.1.0.1 and later).</param>
    /// <param name="bsVersion">
    ///     The BS version (cut-2 package K6): from <see cref="FirstBsVersionWithMaxFilepath" /> the walk reads a fourth
    ///     export string, Max Filepath, and (cut-2 package K7) from <see cref="FirstBsVersionWithUnknownInt" /> the uint
    ///     Unknown Int in place of Process Script (<see cref="StreamHeaderLayout" />). The default, 0, is every key
    ///     admitted before K6.
    /// </param>
    /// <param name="hasStreamHeader">
    ///     False when the version stores no BSStreamHeader (cut-2 package K9: 10.0.1.0, nif.xml's
    ///     <c>#BSSTREAMHEADER#</c>), so the walk reads no export string. The default, true, is every other admitted key.
    /// </param>
    public static NifModelProbeHeader Read(ReadOnlySpan<byte> content, int start, uint blockCount, bool bigEndian,
        bool hasBlockSizes = true, bool hasStringTable = true, uint bsVersion = 0, bool hasStreamHeader = true)
    {
        var names = new List<string>();
        var indices = new List<ushort>();
        var sizes = new List<uint>();
        var cursor = new Cursor(content, start, bigEndian);

        if (blockCount > MaximumBlockCount)
        {
            return Malformed($"the header declares {blockCount} blocks (more than {MaximumBlockCount})",
                cursor.Position, names, indices, sizes);
        }

        string[] streamHeader = hasStreamHeader ? StreamHeaderLayout(bsVersion) : [];
        foreach (var field in streamHeader)
        {
            // The Unknown Int is skipped, never interpreted, by the walk (the header row records its bytes).
            var read = string.Equals(field, UnknownIntField, StringComparison.Ordinal)
                ? cursor.TrySkip(4)
                : cursor.TryU8(out var length) && cursor.TrySkip(length);
            if (!read)
            {
                return Exhausted("the BSStreamHeader export strings", content.Length, names, indices, sizes);
            }
        }

        if (!cursor.TryU16(out var typeCount))
        {
            return Exhausted("Num Block Types", content.Length, names, indices, sizes);
        }

        for (var i = 0; i < typeCount; i++)
        {
            if (!cursor.TryU32(out var length))
            {
                return Exhausted("the block-type table", content.Length, names, indices, sizes);
            }

            if (length > MaximumTypeNameLength)
            {
                return Malformed($"block type name {i} declares {length} bytes", cursor.Position, names, indices, sizes);
            }

            if (!cursor.TryBytes((int)length, out var name))
            {
                return Exhausted("the block-type table", content.Length, names, indices, sizes);
            }

            names.Add(Encoding.Latin1.GetString(name));
        }

        for (var i = 0; i < blockCount; i++)
        {
            if (!cursor.TryU16(out var index))
            {
                return Exhausted("the block type indices", content.Length, names, indices, sizes);
            }

            if (index >= typeCount)
            {
                return Malformed($"block {i} names type {index} of {typeCount}", cursor.Position, names, indices, sizes);
            }

            indices.Add(index);
        }

        for (var i = 0; hasBlockSizes && i < blockCount; i++)
        {
            if (!cursor.TryU32(out var size))
            {
                return Exhausted("the block sizes", content.Length, names, indices, sizes);
            }

            if (size > int.MaxValue)
            {
                return Malformed($"block {i} declares {size} bytes", cursor.Position, names, indices, sizes);
            }

            sizes.Add(size);
        }

        var stringCount = 0u;
        if (hasStringTable && (!cursor.TryU32(out stringCount) || !cursor.TryU32(out _)))
        {
            return Exhausted("the string table", content.Length, names, indices, sizes);
        }

        for (var i = 0u; i < stringCount; i++)
        {
            if (!cursor.TryU32(out var length))
            {
                return Exhausted("the string table", content.Length, names, indices, sizes);
            }

            if (length > MaximumStringLength)
            {
                return Malformed($"header string {i} declares {length} bytes", cursor.Position, names, indices, sizes);
            }

            if (!cursor.TrySkip((int)length))
            {
                return Exhausted("the string table", content.Length, names, indices, sizes);
            }
        }

        if (!cursor.TryU32(out var groupCount))
        {
            return Exhausted("the groups", content.Length, names, indices, sizes);
        }

        for (var i = 0u; i < groupCount; i++)
        {
            if (!cursor.TryU32(out _))
            {
                return Exhausted("the groups", content.Length, names, indices, sizes);
            }
        }

        return new NifModelProbeHeader
        {
            Status = NifModelProbeHeaderStatus.Complete,
            ExaminedBytes = cursor.Position,
            HeaderEnd = cursor.Position,
            BlockTypeNames = names,
            BlockTypeIndices = indices,
            BlockSizes = sizes,
            HasBlockSizes = hasBlockSizes
        };
    }

    /// <summary>
    ///     The BSStreamHeader export strings a BS version stores: Author, Process Script and Export Script, then Max
    ///     Filepath from <see cref="FirstBsVersionWithMaxFilepath" />; from <see cref="FirstBsVersionWithUnknownInt" />
    ///     Process Script is gone (cut-2 package K7), so Author, Export Script and Max Filepath; from
    ///     <see cref="FirstBsVersionWithUnknownData" /> (cut-2 package K10) the ExportDataSF Unknown Data, which has an
    ///     export string's shape, takes Max Filepath's place.
    /// </summary>
    /// <param name="bsVersion">The BS version (at most 175 for every admitted key).</param>
    /// <returns>3 below BS 103, 4 from BS 103 to 130, 3 above BS 130.</returns>
    public static int ExportStringCount(uint bsVersion)
    {
        return StreamHeaderLayout(bsVersion).Count(field => !string.Equals(field, UnknownIntField,
            StringComparison.Ordinal));
    }

    /// <summary>
    ///     The BSStreamHeader fields after the BS version, in file order (nif.xml BSStreamHeader): <c>author</c>,
    ///     <c>processScript</c> and <c>exportScript</c>, each an export string (a length byte counting the terminator,
    ///     then that many bytes); from <see cref="FirstBsVersionWithMaxFilepath" /> <c>maxFilepath</c> after them; from
    ///     <see cref="FirstBsVersionWithUnknownInt" /> (cut-2 package K7) <see cref="UnknownIntField" />, a uint, after
    ///     <c>author</c>, and no <c>processScript</c>; from <see cref="FirstBsVersionWithUnknownData" /> (cut-2 package
    ///     K10, the Starfield keys) <see cref="UnknownDataField" /> (nif.xml's ExportDataSF: a length byte, then that
    ///     many bytes) in place of <c>maxFilepath</c>.
    /// </summary>
    /// <param name="bsVersion">The BS version (0 for every key admitted before cut-2 package K6).</param>
    /// <returns>The field names in file order.</returns>
    public static string[] StreamHeaderLayout(uint bsVersion)
    {
        if (bsVersion >= FirstBsVersionWithUnknownData)
        {
            return ["author", UnknownIntField, "exportScript", UnknownDataField];
        }

        if (bsVersion >= FirstBsVersionWithUnknownInt)
        {
            return ["author", UnknownIntField, "exportScript", "maxFilepath"];
        }

        return bsVersion >= FirstBsVersionWithMaxFilepath
            ? ["author", "processScript", "exportScript", "maxFilepath"]
            : ["author", "processScript", "exportScript"];
    }

    private static NifModelProbeHeader Exhausted(string what, int contentLength, List<string> names,
        List<ushort> indices, List<uint> sizes)
    {
        return new NifModelProbeHeader
        {
            Status = NifModelProbeHeaderStatus.Exhausted,
            Problem = what,
            ExaminedBytes = contentLength,
            BlockTypeNames = names,
            BlockTypeIndices = indices,
            BlockSizes = sizes
        };
    }

    private static NifModelProbeHeader Malformed(string what, int position, List<string> names, List<ushort> indices,
        List<uint> sizes)
    {
        return new NifModelProbeHeader
        {
            Status = NifModelProbeHeaderStatus.Malformed,
            Problem = what,
            ExaminedBytes = Math.Max(1, position),
            BlockTypeNames = names,
            BlockTypeIndices = indices,
            BlockSizes = sizes
        };
    }

    /// <summary>A forward reader that reports exhaustion instead of throwing.</summary>
    private ref struct Cursor
    {
        private readonly ReadOnlySpan<byte> _data;
        private readonly bool _bigEndian;

        public Cursor(ReadOnlySpan<byte> data, int position, bool bigEndian)
        {
            _data = data;
            _bigEndian = bigEndian;
            Position = position;
        }

        public int Position { get; private set; }

        public bool TryU8(out byte value)
        {
            value = 0;
            if (Position >= _data.Length)
            {
                return false;
            }

            value = _data[Position];
            Position++;
            return true;
        }

        public bool TryU16(out ushort value)
        {
            value = 0;
            if (!TryBytes(2, out var bytes))
            {
                return false;
            }

            value = _bigEndian ? BinaryPrimitives.ReadUInt16BigEndian(bytes) : BinaryPrimitives.ReadUInt16LittleEndian(bytes);
            return true;
        }

        public bool TryU32(out uint value)
        {
            value = 0;
            if (!TryBytes(4, out var bytes))
            {
                return false;
            }

            value = _bigEndian ? BinaryPrimitives.ReadUInt32BigEndian(bytes) : BinaryPrimitives.ReadUInt32LittleEndian(bytes);
            return true;
        }

        public bool TrySkip(int count)
        {
            return TryBytes(count, out _);
        }

        public bool TryBytes(int count, out ReadOnlySpan<byte> bytes)
        {
            bytes = default;
            if (count < 0 || count > _data.Length - Position)
            {
                return false;
            }

            bytes = _data.Slice(Position, count);
            Position += count;
            return true;
        }
    }
}
