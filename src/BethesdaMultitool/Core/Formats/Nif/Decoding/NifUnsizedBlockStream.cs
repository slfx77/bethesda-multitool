using System.Buffers.Binary;
using System.Globalization;
using BethesdaMultitool.Core.Formats.Nif.Conversion;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Schema;

namespace BethesdaMultitool.Core.Formats.Nif.Decoding;

/// <summary>
///     The Gamebryo 10.x stream (Oblivion's 10.0.1.0 to 10.2.0.0 meshes; cut-2 package K9), measured by the decoder's
///     own nif.xml walk. The header holds a block-type table and one type index per block but, at these versions, no
///     Block Size array (nif.xml: since 20.2.0.5) and no string table (since 20.1.0.1; every string is inline), read by
///     <see cref="NifHeaderLayout.ReadUnsizedTypeTable" />. A block's size is therefore what its nif.xml fields
///     consume: every block is walked with <see cref="NifBlockWalker" /> over the bytes left in the file, and the next
///     block starts exactly where that walk stops. Below 10.2.0.0 a 4-byte word precedes every block body; nif.xml does
///     not model it (NifParser skips it as well), so its value is recorded per block
///     (<see cref="NifHeaderLayout.BlockSeparators" />) and not interpreted. The footer must end exactly at EOF
///     (<see cref="NifBlockDecoder.ValidateLayout" />).
/// </summary>
/// <remarks>
///     <para>
///         The sizing walk is tolerant (a link to a block not measured yet cannot be type-checked, and links do not change
///         sizes); a data or schema fault refuses the whole layout, because no later block could be placed. The read then
///         decodes every block again, strictly, against the measured size, with every link checked. A mis-sized block puts
///         the next block (or its word) on unrelated bytes; nothing but the strict decode of every block and the footer
///         ending at EOF can catch that, which is why the reader admits these keys only with every block strict.
///     </para>
///     <para>
///         The measured table replaces the block list <see cref="NifParser" /> built (its measure walk is the schema
///         converter the renderer uses, which reads fields fail-open); whether the two agreed is recorded in
///         <see cref="NifHeaderLayout.ParserMeasure" />, exactly as for the 4.0.0.2 stream
///         (<see cref="NifInlineTypeStream" />). Retail: the 638 Oblivion 10.x scene graphs the reader admits tile exactly
///         under nif.xml by an independent walk, and every 4-byte word they store is 0
///         (TestOutput/cut2-k9-oblivion-10x-reader-20261013/receipts/k9-census.json, k9-oracle-sweep.json).
///     </para>
/// </remarks>
internal static class NifUnsizedBlockStream
{
    /// <summary>
    ///     The first version measured this way: 10.0.1.0, the first with a Collision Object and an Extra Data List.
    /// </summary>
    public const uint FirstVersion = NifVersions.Gamebryo10010;

    /// <summary>
    ///     The last version measured this way: 10.2.0.0 (20.0.0.4 and 20.0.0.5 keep NifParser's legacy measure).
    /// </summary>
    public const uint LastVersion = NifVersions.Gamebryo10200;

    /// <summary>
    ///     True for a parsed header the decoder measures with <see cref="Measure" />: 10.0.1.0 to 10.2.0.0, little-endian.
    /// </summary>
    public static bool Applies(NifInfo info)
    {
        ArgumentNullException.ThrowIfNull(info);
        return info.BinaryVersion is >= FirstVersion and <= LastVersion && !info.IsBigEndian;
    }

    /// <summary>
    ///     Measures every block, replaces <paramref name="info" />'s block list with the measured one, and returns the
    ///     checked layout.
    /// </summary>
    /// <param name="schema">The nif.xml definitions.</param>
    /// <param name="info">NifParser's header; its block list is replaced.</param>
    /// <param name="file">The whole file.</param>
    /// <param name="version">The decoder's version context.</param>
    /// <param name="bulk">The decoder's bulk element table.</param>
    /// <param name="declaredNames">The decoder's declared-name cache.</param>
    /// <returns>The layout.</returns>
    /// <exception cref="NotSupportedException">The identity is not a little-endian Gamebryo 10.x stream.</exception>
    /// <exception cref="InvalidDataException">
    ///     The header cannot be read or disagrees with NifParser's, a block's type is not a concrete nif.xml block type, a
    ///     block's word lies past the end of the file, or a block does not walk.
    /// </exception>
    public static NifHeaderLayout Measure(NifSchema schema, NifInfo info, ReadOnlyMemory<byte> file,
        NifVersionContext version, IReadOnlyDictionary<string, NifBulkElement> bulk,
        Func<IReadOnlyList<NifFieldDef>, IReadOnlySet<string>> declaredNames)
    {
        ArgumentNullException.ThrowIfNull(schema);
        ArgumentNullException.ThrowIfNull(info);
        ArgumentNullException.ThrowIfNull(version);
        ArgumentNullException.ThrowIfNull(bulk);
        ArgumentNullException.ThrowIfNull(declaredNames);
        var identity = NifHeaderLayout.ReadUnsizedTypeTable(file.Span, info);
        var count = identity.BlockCount;

        // The sizing walk sees only the blocks measured so far; links are not checked here (tolerant mode).
        var measuring = new NifInfo
        {
            HeaderString = info.HeaderString,
            BinaryVersion = info.BinaryVersion,
            IsBigEndian = false,
            UserVersion = info.UserVersion,
            BsVersion = info.BsVersion,
            BlockCount = count,
            HasInlineStrings = true
        };
        measuring.BlockTypeNames.AddRange(identity.BlockTypeNames);
        var sizes = new uint[count];
        uint[] separators = identity.HasBlockSeparators ? new uint[count] : [];
        var position = identity.HeaderEnd;
        for (var i = 0; i < count; i++)
        {
            var typeIndex = identity.BlockTypeIndices[i];
            var type = identity.BlockTypeNames[typeIndex];
            var definition = schema.GetObject(type);
            if (definition is null || definition.IsAbstract)
            {
                throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                    $"NIF {FormatVersion(info.BinaryVersion)} block {i} names type '{type}', which nif.xml " +
                    $"{(definition is null ? "does not define" : "declares abstract")}; the block cannot be sized."));
            }

            if (identity.HasBlockSeparators)
            {
                separators[i] = ReadSeparator(file.Span, info.BinaryVersion, i, position);
                position += 4;
            }

            var size = WalkSize(schema, measuring, identity, version, bulk, declaredNames, file, i, type, definition,
                position);
            sizes[i] = (uint)size;
            measuring.Blocks.Add(new BlockInfo
            {
                Index = i, TypeIndex = typeIndex, TypeName = type, Size = size, DataOffset = position
            });
            position += size;
        }

        var parserMeasure = NifInlineTypeStream.CompareParser(info, measuring);
        info.Blocks.Clear();
        info.Blocks.AddRange(measuring.Blocks);
        var layout = identity.WithMeasuredBlocks(sizes, separators, parserMeasure);
        layout.CheckUnsizedAgainst(info, file.Span);
        return layout;
    }

    /// <summary>The 4-byte word stored before block <paramref name="index" />, at <paramref name="position" />.</summary>
    private static uint ReadSeparator(ReadOnlySpan<byte> file, uint binaryVersion, int index, int position)
    {
        if (position < 0 || position > file.Length - 4)
        {
            throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                $"NIF {FormatVersion(binaryVersion)} block {index}'s 4-byte word at 0x{position:X} lies past the end of " +
                $"the {file.Length}-byte file."));
        }

        return BinaryPrimitives.ReadUInt32LittleEndian(file[position..]);
    }

    /// <summary>The bytes block <paramref name="index" />'s fields consume from <paramref name="dataOffset" />.</summary>
    private static int WalkSize(NifSchema schema, NifInfo measuring, NifHeaderLayout identity,
        NifVersionContext version, IReadOnlyDictionary<string, NifBulkElement> bulk,
        Func<IReadOnlyList<NifFieldDef>, IReadOnlySet<string>> declaredNames, ReadOnlyMemory<byte> file, int index,
        string type, NifObjectDef definition, int dataOffset)
    {
        var cursor = new NifByteCursor(file, dataOffset, file.Length, false);
        // A Gamebryo 10.x stream holds no BSVertexData, so the measure walk packs nothing.
        var walker = new NifBlockWalker(schema, measuring, identity, version, bulk, NifPackedStructAdmission.None,
            declaredNames, index, type, NifDecodeMode.Tolerant, cursor);
        try
        {
            walker.Walk(definition, []);
        }
        catch (NifDecodeFault fault)
        {
            throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                $"NIF {FormatVersion(measuring.BinaryVersion)} block {index} ({type}) at 0x{dataOffset:X} does not " +
                $"walk under its nif.xml fields" +
                $"{(fault.FieldPath is { Length: > 0 } path ? " (" + path + ")" : "")}: {fault.Reason}"), fault);
        }

        return walker.Position - dataOffset;
    }

    /// <summary>A binary version in dotted form, for example 0x0A01006A as <c>10.1.0.106</c>.</summary>
    private static string FormatVersion(uint version)
    {
        return string.Create(CultureInfo.InvariantCulture,
            $"{version >> 24}.{(version >> 16) & 0xFF}.{(version >> 8) & 0xFF}.{version & 0xFF}");
    }
}
