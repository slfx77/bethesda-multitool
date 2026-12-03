using BethesdaMultitool.Core.EsmView;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.RecordModel;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Decoding;
using BethesdaMultitool.Core.Games;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.RecordModel;

public sealed class StarfieldPlacementFlagsTests
{
    [Theory]
    [InlineData(0x00, "Max slope, Inside water height")]
    [InlineData(0x01, "Conform to slope, Max slope, Inside water height")]
    [InlineData(0x02, "0x02, Max slope, Inside water height")]
    [InlineData(0x04, "Rotate Z to slope, Max slope, Inside water height")]
    [InlineData(0x08, "Min slope, Inside water height")]
    [InlineData(0x10, "Max slope, Place as marker, Inside water height")]
    [InlineData(0x20, "Max slope, Outside water height")]
    [InlineData(0xC0, "Max slope, Inside water height, 0x40, 0x80")]
    [InlineData(0x2F, "Conform to slope, 0x02, Rotate Z to slope, Min slope, Outside water height")]
    public void NormalLeveledPackInViewReadsThePlacementControls(int flags, string meaning)
    {
        var payload = new byte[80];
        payload[0] = (byte)flags;
        payload[16] = 4; // The Creation Kit assigns no footprint choice this value.
        var schema = EsmSchemas.IndexForGame(BethesdaGame.Starfield)!;
        Assert.False(schema.ContainsKey("PACK"));
        var tree = SchemaRecordDecoder.Decode(schema["LVLP"], [new RawSubrecord("OPDS", payload)],
            game: BethesdaGame.Starfield);
        var record = new GenericEsmRecord { RecordType = "LVLP", DecodedTree = tree };
        var fields = Assert.Single(DecodedTreePropertyAdapter.Convert(record, tree, null),
            row => row.Name == "Object Palette Defaults").SubItems!;
        var field = Assert.Single(fields, row => row.Name == "Flags");
        Assert.Equal(meaning, field.CodeMeaning);
        Assert.Equal($"0x{flags:X2}", field.CodeText);
        Assert.Equal($"0x{flags:X2} [{meaning}]", field.Value);
        var footprint = Assert.Single(fields, row => row.Name == "Footprint (Meters)");
        Assert.Equal("4", footprint.Value);
        Assert.Null(footprint.CodeMeaning);
    }
}
