using BethesdaMultitool.Core.Formats.Esm.RecordModel;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Decoding;
using BethesdaMultitool.Core.Games;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.Parsing;

public sealed class OblivionCellOwnershipTests
{
    [Fact]
    public void WeyeOwnerDecodesAsAResolvableFormId()
    {
        var cell = EsmSchemas.IndexForGame(BethesdaGame.Oblivion)!["CELL"];
        var observations = new List<SchemaFormIdObservation>();
        var fields = SchemaRecordDecoder.Decode(cell,
            [new RawSubrecord("XOWN", [0x56, 0x84, 0x06, 0x00])],
            resolveName: id => id == 0x00068456u ? "ChestnutHandy" : null,
            game: BethesdaGame.Oblivion,
            observeFormId: observations.Add);

        var owner = Assert.Single(fields, field => field.Signature == "XOWN");
        Assert.Equal("Owner", owner.Label);
        Assert.Equal("ChestnutHandy (0x00068456)", owner.Value);
        Assert.Equal(0x00068456u, owner.FormId);
        Assert.False(owner.IsRaw);
        Assert.Single(observations);
    }
}
