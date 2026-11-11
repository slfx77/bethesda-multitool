using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using BethesdaMultitool.Core.Formats.Esm.Localization;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Parsing;
using BethesdaMultitool.Core.Formats.Esm.RecordModel;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Decoding;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Schema;
using BethesdaMultitool.Core.Formats.Esm.Records;
using BethesdaMultitool.Core.Formats.Esm.Runtime;
using BethesdaMultitool.Core.Games;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.Parsing;

/// <summary>
///     Pins that every production caller of <see cref="SchemaRecordDecoder" /> hands the decoder the plugin's string
///     tables (NG-LSTRINGS): the lazy <c>DecodedTreeSource</c> that serves the Records tab and CLI <c>show</c>, the
///     schema-primary <c>SchemaDrivenRecordParser</c> (whose records carry that lazy source), and the typed-primary
///     <c>SchemaTreeEnricher</c>. The synthetic decoder tests call <see cref="SchemaRecordDecoder.Decode" /> directly,
///     so without this file a caller that dropped <c>localizedStrings:</c> would still pass the default suite.
///     <para>
///         The record is a synthetic Fallout 4 <c>MESG</c> over the generated layout: FULL reads .STRINGS and DESC
///         reads .DLSTRINGS (<see cref="LStringFieldKinds" />). FULL's id is also held by the DL table with another
///         text, so a caller that picked the wrong table could not pass either. The near miss is the same file and
///         context without tables, which keeps the <c>&lt;lstring #N&gt;</c> placeholder on every path.
///     </para>
///     <para>
///         The parser's eager branch (taken only when the context has no accessor) is not driven here: with no
///         accessor <see cref="RecordParserContext.ReadRecordData" /> cannot read a payload, so that branch decodes
///         only empty records, which hold no string.
///     </para>
/// </summary>
public sealed class DecodedTreeSourceLocalizedStringTests
{
    private const int HeaderSize = 24;
    private const ushort FormVersion = 131;
    private const uint MessageFormId = 0x0024A41E;
    private const uint SharedId = 0x00036CB7; // Fallout4.esm MESG 0024A41E FULL; its DLSTRINGS copy is Japanese.
    private const uint MessageBodyId = 0x500;

    private static RecordDef MessageDef => EsmSchemas.IndexForGame(BethesdaGame.Fallout4)!["MESG"];

    private static RawSubrecord[] Subrecords =>
    [
        new("DESC", Le(MessageBodyId)),
        new("FULL", Le(SharedId))
    ];

    private static LocalizedStringTables MakeTables()
    {
        return LocalizedStringTables.Create(
            new Dictionary<uint, string> { [SharedId] = "Weapon Paint Job - Enclave" },
            new Dictionary<uint, string> { [SharedId] = "(Japanese)", [MessageBodyId] = "Message body" },
            new Dictionary<uint, string>(),
            false);
    }

    private static byte[] Le(uint value)
    {
        var bytes = new byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(bytes, value);
        return bytes;
    }

    /// <summary>Lays the record as the file holds it: a 24-byte header, then each subrecord and its header.</summary>
    private static (byte[] File, DetectedMainRecord Descriptor) BuildMessage()
    {
        var subrecords = Subrecords;
        var bodyLength = subrecords.Sum(sub => 6 + sub.Data.Length);
        var file = new byte[HeaderSize + bodyLength];
        Encoding.ASCII.GetBytes("MESG", file);
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(4), (uint)bodyLength);
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(12), MessageFormId);
        BinaryPrimitives.WriteUInt16LittleEndian(file.AsSpan(20), FormVersion);

        var cursor = HeaderSize;
        foreach (var sub in subrecords)
        {
            Encoding.ASCII.GetBytes(sub.Signature, file.AsSpan(cursor));
            BinaryPrimitives.WriteUInt16LittleEndian(file.AsSpan(cursor + 4), (ushort)sub.Data.Length);
            sub.Data.CopyTo(file, cursor + 6);
            cursor += 6 + sub.Data.Length;
        }

        var descriptor = new DetectedMainRecord("MESG", (uint)bodyLength, 0, MessageFormId, 0, false)
        {
            HeaderSize = HeaderSize,
            FormVersion = FormVersion
        };
        return (file, descriptor);
    }

    private static RecordParserContext Context(byte[] file, DetectedMainRecord descriptor,
        LocalizedStringTables? tables)
    {
        var scan = new EsmRecordScanResult
        {
            Game = BethesdaGame.Fallout4,
            MainRecords = [descriptor]
        };
        return new RecordParserContext(scan, null, new ByteArrayMemoryAccessor(file), file.Length, null,
            localizedStrings: tables);
    }

    private static Dictionary<string, RecordDef> Index()
    {
        return new Dictionary<string, RecordDef>(StringComparer.Ordinal) { ["MESG"] = MessageDef };
    }

    /// <summary>The tree one production caller builds for the record, over the same context.</summary>
    private static IReadOnlyList<DecodedNode> TreeFrom(string caller, LocalizedStringTables? tables)
    {
        var (file, descriptor) = BuildMessage();
        var context = Context(file, descriptor, tables);
        switch (caller)
        {
            case "lazy":
                return new DecodedTreeSource(context, Index()).GetTree(descriptor)
                       ?? throw new InvalidOperationException("the lazy source returned no tree");
            case "parser":
            {
                var parsed = new SchemaDrivenRecordParser(context, [MessageDef]).ParseAll();
                var record = Assert.Single(parsed.GenericRecords);

                // With an accessor the parser attaches its lazy source instead of decoding during the parse.
                Assert.True(record.TreeSource is not null,
                    "the parser decoded eagerly; this test expects its lazy source");
                return record.DecodedTree ?? throw new InvalidOperationException("the parsed record has no tree");
            }
            case "enricher":
                return Assert.Single(SchemaTreeEnricher.Enrich(
                    context, Index(), new HashSet<string>(StringComparer.Ordinal) { "MESG" })).Value;
            default:
                throw new ArgumentOutOfRangeException(nameof(caller), caller, "unknown caller");
        }
    }

    /// <summary>The tree the decoder builds when handed the subrecords and tables directly.</summary>
    private static IReadOnlyList<DecodedNode> Reference(LocalizedStringTables? tables)
    {
        return SchemaRecordDecoder.Decode(MessageDef, Subrecords, game: BethesdaGame.Fallout4,
            formVersion: FormVersion, localizedStrings: tables);
    }

    /// <summary>
    ///     Flattens to comparable text, the table and the raw id included (<c>DecodedNode.Children</c> is an
    ///     interface, so record equality would compare references).
    /// </summary>
    private static List<string> Flatten(IReadOnlyList<DecodedNode>? nodes, string prefix = "")
    {
        var result = new List<string>();
        if (nodes is null)
        {
            return result;
        }

        foreach (var node in nodes)
        {
            var raw = Convert.ToString(node.RawValue, CultureInfo.InvariantCulture);
            result.Add($"{prefix}{node.Label}={node.Value}|{node.Signature}|{node.IsRaw}|{node.StringTable}|{raw}");
            result.AddRange(Flatten(node.Children, prefix + "  "));
        }

        return result;
    }

    private static DecodedNode Signed(IReadOnlyList<DecodedNode> nodes, string signature)
    {
        return Assert.Single(nodes, node => string.Equals(node.Signature, signature, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("lazy")]
    [InlineData("parser")]
    [InlineData("enricher")]
    public void EveryDecoderCaller_PassesThePluginsTables(string caller)
    {
        var tree = TreeFrom(caller, MakeTables());

        var full = Signed(tree, "FULL");
        Assert.Equal("Weapon Paint Job - Enclave", full.Value);
        Assert.Equal(LStringKind.Strings, full.StringTable);
        Assert.Equal(SharedId, full.RawValue);

        var desc = Signed(tree, "DESC");
        Assert.Equal("Message body", desc.Value);
        Assert.Equal(LStringKind.DlStrings, desc.StringTable);
        Assert.Equal(MessageBodyId, desc.RawValue);

        // The caller's tree is the decoder's own, table and raw id included.
        Assert.Equal(Flatten(Reference(MakeTables())), Flatten(tree));
    }

    [Theory]
    [InlineData("lazy")]
    [InlineData("parser")]
    [InlineData("enricher")]
    public void WithoutTables_EveryCallerKeepsThePlaceholder(string caller)
    {
        // Near miss: the same file and context with no tables, which is what a caller that drops
        // localizedStrings: hands the decoder.
        var tree = TreeFrom(caller, null);

        var full = Signed(tree, "FULL");
        Assert.Equal("<lstring #224439>", full.Value);
        Assert.Null(full.StringTable);
        Assert.Equal("<lstring #1280>", Signed(tree, "DESC").Value);

        Assert.Equal(Flatten(Reference(null)), Flatten(tree));
        Assert.NotEqual(Flatten(Reference(MakeTables())), Flatten(tree));
    }
}
