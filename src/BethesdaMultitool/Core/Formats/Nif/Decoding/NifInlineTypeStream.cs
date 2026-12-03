using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using BethesdaMultitool.Core.Formats.Nif.Conversion;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Schema;

namespace BethesdaMultitool.Core.Formats.Nif.Decoding;

/// <summary>
///     The NetImmerse 4.0.0.2 stream (Morrowind; cut-2 package K8), measured by the decoder's own nif.xml walk. The
///     header holds only the header line, the version and Num Blocks (<see cref="NifHeaderLayout.ReadInlineTypeIdentity" />);
///     each block is then written as its type name (a uint32 length and that many ASCII bytes) followed by its body, and
///     the footer (nif.xml Footer: Num Roots, Roots) follows the last block. With no Block Size array a block's size is
///     what its nif.xml fields consume, so every block is walked with <see cref="NifBlockWalker" /> over the bytes left in
///     the file, and the next block's type name must start exactly where that walk stops: a mis-sized block puts the
///     next name length on unrelated bytes, which the length bound, the printable-name check and nif.xml's type table
///     refuse, and the footer must still end exactly at EOF (<see cref="NifBlockDecoder.ValidateLayout" />).
/// </summary>
/// <remarks>
///     <para>
///         The sizing walk is tolerant (a link to a block not measured yet cannot be type-checked, and links do not change
///         sizes); a data or schema fault refuses the whole layout, because no later block could be placed. The read
///         then decodes every block again, strictly, against the measured size, with every link checked.
///     </para>
///     <para>
///         The measured table replaces the block list <see cref="NifParser" /> built (its own measure walk is the schema
///         converter the renderer uses, which reads fields fail-open), so the one decode path decides the layout. Whether
///         the parser's table agreed is recorded in <see cref="NifHeaderLayout.ParserMeasure" />. Retail: all 7,482
///         NIF-family entries of Morrowind.bsa, Tribunal.bsa and Bloodmoon.bsa tile exactly under nif.xml's 4.0.0.2 fields
///         by an independent walk (TestOutput/cut2-k8-morrowind-reader-20261013/receipts/k8-census.json).
///     </para>
/// </remarks>
internal static class NifInlineTypeStream
{
    /// <summary>The one version stored this way that the decoder reads.</summary>
    public const uint Version = NifVersions.NetImmerse4002;

    /// <summary>The longest type name accepted (nif.xml's longest type name is far shorter).</summary>
    public const int MaximumTypeNameLength = 256;

    /// <summary>True for a parsed header the decoder measures with <see cref="Measure" />.</summary>
    public static bool Applies(NifInfo info)
    {
        ArgumentNullException.ThrowIfNull(info);
        return info.BinaryVersion == Version;
    }

    /// <summary>
    ///     Measures every block, replaces <paramref name="info" />'s block list and type names with the measured ones, and
    ///     returns the checked layout.
    /// </summary>
    /// <param name="schema">The nif.xml definitions.</param>
    /// <param name="info">NifParser's header; its block list and type-name list are replaced.</param>
    /// <param name="file">The whole file.</param>
    /// <param name="version">The decoder's version context.</param>
    /// <param name="bulk">The decoder's bulk element table.</param>
    /// <param name="declaredNames">The decoder's declared-name cache.</param>
    /// <param name="typeRejection">
    ///     The caller's admission of a block type before it is walked: the reason a type is not admitted, or null. A
    ///     rejected type stops the measure with <see cref="NotSupportedException" /> carrying that reason, so a type outside
    ///     the caller's measured scope is declined, not reported as corrupt input. Null admits every nif.xml type.
    /// </param>
    /// <returns>The layout.</returns>
    /// <exception cref="NotSupportedException">The identity is not the 4.0.0.2 stream, or a type is not admitted.</exception>
    /// <exception cref="InvalidDataException">
    ///     A type name is truncated, empty, too long, not printable ASCII, not a nif.xml block type or abstract, or a block
    ///     does not walk.
    /// </exception>
    public static NifHeaderLayout Measure(NifSchema schema, NifInfo info, ReadOnlyMemory<byte> file,
        NifVersionContext version, IReadOnlyDictionary<string, NifBulkElement> bulk,
        Func<IReadOnlyList<NifFieldDef>, IReadOnlySet<string>> declaredNames, Func<string, string?>? typeRejection)
    {
        ArgumentNullException.ThrowIfNull(schema);
        ArgumentNullException.ThrowIfNull(info);
        ArgumentNullException.ThrowIfNull(version);
        ArgumentNullException.ThrowIfNull(bulk);
        ArgumentNullException.ThrowIfNull(declaredNames);
        var identity = NifHeaderLayout.ReadInlineTypeIdentity(file.Span, info);
        var count = identity.BlockCount;

        // The sizing walk sees only the blocks measured so far; links are not checked here (tolerant mode).
        var measuring = new NifInfo
        {
            HeaderString = info.HeaderString,
            BinaryVersion = info.BinaryVersion,
            IsBigEndian = false,
            UserVersion = 0,
            BsVersion = 0,
            BlockCount = count,
            HasInlineStrings = true
        };
        var names = new List<string>();
        var indexByName = new Dictionary<string, ushort>(StringComparer.Ordinal);
        var indices = new ushort[count];
        var sizes = new uint[count];
        var offsets = new int[count];
        var position = identity.HeaderEnd;
        for (var i = 0; i < count; i++)
        {
            offsets[i] = position;
            var type = ReadTypeName(file.Span, i, position, out var nameLength);
            if (typeRejection?.Invoke(type) is { } reason)
            {
                throw new NotSupportedException(reason);
            }

            var definition = schema.GetObject(type);
            if (definition is null || definition.IsAbstract)
            {
                throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                    $"NIF 4.0.0.2 block {i} at 0x{position:X} names type '{type}', which nif.xml " +
                    $"{(definition is null ? "does not define" : "declares abstract")}; the block cannot be sized."));
            }

            if (!indexByName.TryGetValue(type, out var typeIndex))
            {
                if (names.Count > ushort.MaxValue)
                {
                    throw new InvalidDataException("NIF 4.0.0.2 stream names more block types than a type index holds.");
                }

                typeIndex = (ushort)names.Count;
                names.Add(type);
                indexByName.Add(type, typeIndex);
            }

            var dataOffset = position + 4 + nameLength;
            var size = WalkSize(schema, measuring, identity, version, bulk, declaredNames, file, i, type, definition,
                dataOffset);
            indices[i] = typeIndex;
            sizes[i] = (uint)size;
            measuring.Blocks.Add(new BlockInfo
            {
                Index = i, TypeIndex = typeIndex, TypeName = type, Size = size, DataOffset = dataOffset
            });
            position = dataOffset + size;
        }

        var parserMeasure = CompareParser(info, measuring);
        info.Blocks.Clear();
        info.Blocks.AddRange(measuring.Blocks);
        info.BlockTypeNames.Clear();
        info.BlockTypeNames.AddRange(names);
        var layout = identity.WithInlineBlocks(names.AsReadOnly(), indices, sizes, offsets, parserMeasure);
        layout.CheckInlineAgainst(info, file.Span);
        return layout;
    }

    /// <summary>Reads block <paramref name="index" />'s type name at <paramref name="position" />.</summary>
    private static string ReadTypeName(ReadOnlySpan<byte> file, int index, int position, out int length)
    {
        if (position < 0 || position > file.Length - 4)
        {
            throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                $"NIF 4.0.0.2 block {index}'s type name length at 0x{position:X} lies past the end of the " +
                $"{file.Length}-byte file."));
        }

        var stored = BinaryPrimitives.ReadUInt32LittleEndian(file[position..]);
        if (stored == 0 || stored > MaximumTypeNameLength || stored > (uint)(file.Length - position - 4))
        {
            throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                $"NIF 4.0.0.2 block {index}'s type name at 0x{position:X} declares {stored} bytes (1 to " +
                $"{MaximumTypeNameLength}, within the file): the previous block was mis-sized or the file is corrupt."));
        }

        length = (int)stored;
        var bytes = file.Slice(position + 4, length);
        foreach (var value in bytes)
        {
            if (value is < 0x21 or > 0x7E)
            {
                throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                    $"NIF 4.0.0.2 block {index}'s type name at 0x{position:X} holds byte 0x{value:X2}, which no nif.xml " +
                    $"type name contains."));
            }
        }

        return Encoding.ASCII.GetString(bytes);
    }

    /// <summary>The bytes block <paramref name="index" />'s fields consume from <paramref name="dataOffset" />.</summary>
    private static int WalkSize(NifSchema schema, NifInfo measuring, NifHeaderLayout identity,
        NifVersionContext version, IReadOnlyDictionary<string, NifBulkElement> bulk,
        Func<IReadOnlyList<NifFieldDef>, IReadOnlySet<string>> declaredNames, ReadOnlyMemory<byte> file, int index,
        string type, NifObjectDef definition, int dataOffset)
    {
        var cursor = new NifByteCursor(file, dataOffset, file.Length, false);
        // A 4.0.0.2 stream holds no BSVertexData, so the measure walk packs nothing.
        var walker = new NifBlockWalker(schema, measuring, identity, version, bulk, NifPackedStructAdmission.None,
            declaredNames, index, type, NifDecodeMode.Tolerant, cursor);
        try
        {
            walker.Walk(definition, []);
        }
        catch (NifDecodeFault fault)
        {
            throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                $"NIF 4.0.0.2 block {index} ({type}) at 0x{dataOffset:X} does not walk under its nif.xml fields" +
                $"{(fault.FieldPath is { Length: > 0 } path ? " (" + path + ")" : "")}: {fault.Reason}"), fault);
        }

        return walker.Position - dataOffset;
    }

    /// <summary>
    ///     How NifParser's measured table compares with the decoder's: <c>agreed</c>, or the first difference. Shared since
    ///     cut-2 package K9 with <see cref="NifUnsizedBlockStream" />, which measures the Gamebryo 10.x streams.
    /// </summary>
    internal static string CompareParser(NifInfo parser, NifInfo measured)
    {
        if (parser.Blocks.Count != measured.Blocks.Count)
        {
            return string.Create(CultureInfo.InvariantCulture,
                $"NifParser sized {parser.Blocks.Count} of {measured.Blocks.Count} blocks");
        }

        for (var i = 0; i < measured.Blocks.Count; i++)
        {
            var left = parser.Blocks[i];
            var right = measured.Blocks[i];
            if (left.DataOffset != right.DataOffset || left.Size != right.Size ||
                !string.Equals(left.TypeName, right.TypeName, StringComparison.Ordinal))
            {
                return string.Create(CultureInfo.InvariantCulture,
                    $"NifParser differs at block {i} ({left.TypeName} at 0x{left.DataOffset:X}, {left.Size} bytes; " +
                    $"decoder {right.TypeName} at 0x{right.DataOffset:X}, {right.Size} bytes)");
            }
        }

        return "agreed";
    }
}
