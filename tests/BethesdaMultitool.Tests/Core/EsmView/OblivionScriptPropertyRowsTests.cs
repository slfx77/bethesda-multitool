using BethesdaMultitool.Core.EsmView;
using BethesdaMultitool.Core.Formats.Esm.Export.Support;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Decoding;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Generated;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Schema;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Semantic;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.EsmView;

public sealed class OblivionScriptPropertyRowsTests
{
    private static readonly string[] HeaderNames = ["Type", "Variable Count", "Ref Count", "Compiled Size"];
    private static readonly string[] HeaderValues = ["Magic Effect", "2", "3", "65"];

    private static DecodedNode Raw(string signature, byte[] data) => new()
    {
        Label = signature,
        Signature = signature,
        Value = $"<{data.Length} bytes>",
        RawValue = data,
        IsRaw = true
    };

    [Theory]
    [InlineData("SCPT")]
    [InlineData("INFO")]
    [InlineData("QUST")]
    public void StoredHeaderAndReferenceSlotsStayBesideTheirSource(string type)
    {
        var record = new GenericEsmRecord { RecordType = type };
        var header = Raw("SCHR", [255, 255, 255, 255, 3, 0, 0, 0, 65, 0, 0, 0, 2, 0, 0, 0, 0, 1, 0, 0]);
        var reference = Raw("SCRO", [0x61, 0x39, 0, 0]);
        var group = new DecodedNode
        {
            Label = "Script",
            Children = [header, Raw("SCTX", "first\r\nsecond"u8.ToArray()),
                reference, Raw("SCRV", [1, 0, 0, 0]), Raw("SCRO", [0, 0, 0, 0]), reference]
        };
        var rows = DecodedTreePropertyAdapter.Convert(record, [group], null, game: BethesdaGame.Oblivion);
        var children = Assert.Single(rows, row => row.Name == "Script").SubItems!;
        var fields = Assert.Single(children, row => row.Name == "Basic Script Data").SubItems!;
        Assert.Equal(HeaderNames,
            fields.Select(row => row.Name));
        Assert.Equal(HeaderValues, fields.Select(row => row.Value));
        Assert.Equal("256", fields[0].CodeText);
        Assert.Equal("first\r\nsecond", children[1].Value);
        Assert.True(children[1].IsCode);
        Assert.Equal(new uint?[] { 0x3961, null, null, 0x3961 }, children.Skip(2).Select(row => row.LinkedFormId));
        Assert.Equal("0x00000000 (none)", children[4].Value);
    }

    [Theory]
    [InlineData("SCPT", false, false)]
    [InlineData("SCPT", true, false)]
    [InlineData("INFO", false, false)]
    [InlineData("INFO", true, false)]
    [InlineData("QUST", false, false)]
    [InlineData("QUST", true, false)]
    [InlineData("SCPT", false, true)]
    [InlineData("SCPT", true, true)]
    public void Other_records_link_only_script_refs_supplied_by_the_owning_plugin(string type, bool identity,
        bool generatedSchema)
    {
        // Each raw row goes through the ordinary lazy schema reader. A missing or invalid slot must keep its raw ID
        // even if that number happens to name a real record in the selected load order.
        var definitions = generatedSchema
            ? OblivionSchema.Records.ToDictionary(definition => definition.Signature)
            : new Dictionary<string, RecordDef> { [type] = new(type, []) };
        var (record, _) = VmadTestBytes.Record(type, 0x03000B00, false, definitions, "Example",
            ("SCRO", [0, 8, 0, 1]), ("SCRO", [0, 8, 0, 2]), ("SCRO", [0, 8, 0, 7]), ("SCRO", [0, 0, 0, 0]));
        var collection = new RecordCollection { Game = BethesdaGame.Oblivion };
        collection.GenericRecords.Add(record);
        static IReadOnlyList<string> Masters(string file) =>
            file == "Patch.esp" ? ["Base.esm", "Target.esm", "Missing.esm"] : [];
        var mapper = identity
            ? Tes4LoadOrderFormIdMapper.TryCreate(["Base.esm", "Target.esm", "Decoy.esm"], "Patch.esp", Masters)
            : Tes4LoadOrderFormIdMapper.TryCreate(["Base.esm", "Decoy.esm", "Target.esm", "Patch.esp"],
                mastersReader: Masters);
        var selected = mapper!.Namespaced(collection, "Patch.esp");
        var clone = Assert.Single(selected.GenericRecords);
        var target = identity ? 0x01000800u : 0x02000800u;
        var resolver = new FormIdResolver(new Dictionary<uint, string>
        {
            [0x01000800] = identity ? "Target" : "Decoy",
            [0x02000800] = identity ? "Decoy" : "Target",
            [0x03000800] = "Patch",
            [0x04000800] = "MissingMasterOverride",
            [0x07000800] = "WrongRawName"
        }, []);
        var fields = DecodedTreePropertyAdapter.Convert(clone, clone.DecodedTree!, resolver, game: selected.Game);
        var rows = generatedSchema
            ? Assert.Single(fields, row => row.Name == "References").SubItems!.ToArray()
            : fields.Where(row => row.Name == "Global Reference").ToArray();
        if (generatedSchema)
        {
            Assert.Equal(Enumerable.Range(0, 4).Select(index => $"Global Reference [{index}]"),
                rows.Select(row => row.Name));
        }
        Assert.Equal(new uint?[] { target, null, null, null }, rows.Select(row => row.LinkedFormId));
        Assert.Equal(new[] { $"Target (0x{target:X8})", "0x02000800", "0x07000800", "0x00000000 (none)" },
            rows.Select(row => row.Value));
    }

    [Fact]
    public void UnknownScriptTypeKeepsItsFullNumericValue()
    {
        var header = new byte[20];
        header[18] = 1;
        var record = new GenericEsmRecord { RecordType = "INFO" };
        var rows = DecodedTreePropertyAdapter.Convert(record, [Raw("SCHR", header)], null, game: BethesdaGame.Oblivion);
        var group = Assert.Single(rows, row => row.Name == "Basic Script Data");
        var type = Assert.Single(group.SubItems!, row => row.Name == "Type");
        Assert.Equal("65536", type.Value);
        Assert.Null(type.CodeMeaning);
    }

    [Theory]
    [InlineData(BethesdaGame.Oblivion, "INFO", true, 20, 4)]
    [InlineData(BethesdaGame.Oblivion, "WEAP", false, 20, 4)]
    [InlineData(BethesdaGame.FalloutNewVegas, "SCPT", false, 20, 4)]
    [InlineData(BethesdaGame.Oblivion, "QUST", false, 19, 3)]
    [InlineData(BethesdaGame.Oblivion, "INFO", false, 21, 5)]
    public void OtherDialectsAndUnexpectedSizesKeepRawRows(BethesdaGame game, string type, bool bigEndian,
        int headerLength, int referenceLength)
    {
        var record = new GenericEsmRecord { RecordType = type, IsBigEndian = bigEndian };
        var rows = DecodedTreePropertyAdapter.Convert(record,
            [Raw("SCHR", new byte[headerLength]), Raw("SCRO", new byte[referenceLength])], null, game: game);
        Assert.Equal($"<{headerLength} bytes>", Assert.Single(rows, row => row.Name == "SCHR").Value);
        var reference = Assert.Single(rows, row => row.Name == "SCRO");
        Assert.Equal($"<{referenceLength} bytes>", reference.Value);
        Assert.Null(reference.LinkedFormId);
    }
}
