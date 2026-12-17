using BethesdaMultitool.Core.EsmView;
using BethesdaMultitool.Core.Formats.Esm.Export.Support;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.Presentation.Profiles;
using BethesdaMultitool.Core.Formats.Esm.RecordModel;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Decoding;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.EsmView;

/// <summary>
///     SF-SCHEMA SA-2: a Starfield record reaches no presentation profile but DIAL's, since no profile reads
///     Starfield's own layout. NPC_ and PACK decode since SF-VMAD-WALK, so their panel shows the decoded fields, as
///     every other gated type's does. Near miss: the same record in a Fallout 4 load takes the profile, which has no
///     field rows.
/// </summary>
public sealed class StarfieldRecordProfileTests
{
    [Theory]
    [InlineData("NPC_")]
    [InlineData("PACK")]
    public void AStarfieldActorOrPackage_ShowsItsDecodedFields_NotAnotherGamesProfile(string type)
    {
        Assert.Null(RecordProfiles.Get(type, BethesdaGame.Starfield));
        Assert.NotNull(RecordProfiles.Get(type, BethesdaGame.Fallout4));
        Assert.NotNull(RecordProfiles.Get("DIAL", BethesdaGame.Starfield));

        var tree = SchemaRecordDecoder.Decode(EsmSchemas.IndexForGame(BethesdaGame.Starfield)![type],
        [
            new RawSubrecord("EDID", "Probe\0"u8.ToArray()),
            new RawSubrecord("VMAD", new VmadTestBytes().Header(6, 2, 1).Script("S", 0, 0).ToArray())
        ], game: BethesdaGame.Starfield);
        var record = new GenericEsmRecord
        {
            FormId = 0x00001001,
            RecordType = type,
            EditorId = "Probe",
            DecodedTree = tree
        };

        var starfield = EsmBrowserTreeBuilder.BuildProperties(record,
            new RecordCollection { Game = BethesdaGame.Starfield, GenericRecords = [record] }, FormIdResolver.Empty);
        var fallout4 = EsmBrowserTreeBuilder.BuildProperties(record,
            new RecordCollection { Game = BethesdaGame.Fallout4, GenericRecords = [record] }, FormIdResolver.Empty);

        Assert.Contains(starfield, row => row.Category == "Fields" && row.Value == "1 script(s)");
        Assert.DoesNotContain(fallout4, row => row.Category == "Fields");
    }
}
