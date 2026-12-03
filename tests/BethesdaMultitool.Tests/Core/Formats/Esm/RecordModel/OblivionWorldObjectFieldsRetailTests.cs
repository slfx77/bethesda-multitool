using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using BethesdaMultitool.CLI.Commands.Analysis;
using BethesdaMultitool.CLI.Shared;
using BethesdaMultitool.CLI.Show;
using BethesdaMultitool.Core.Formats.Esm.Export.Support;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Presentation;
using BethesdaMultitool.Core.Formats.Esm.Presentation.Profiles;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.RecordModel;

/// <summary>
///     Bucket-B pins for the Oblivion view of ACTI, DOOR, FURN, LIGH, STAT and TREE (OB-WORLDOBJ-SHOW, 2026-11-18).
///     Every expected value was read from the masters outside BMT, by the lane's bounded reader
///     (TestOutput/matrix-plan-20261116/OB-WORLDOBJ-SHOW/measure/tools: ow_census.py for the counts, ow_digest.py for
///     the digests): the view has to reproduce them through the real loader, the record's stored subrecords and the
///     resolver. A digest is SHA-256 over one line a record (FormID ascending, joined by "\n"), built by
///     <see cref="Line" /> from the model: "{TYPE} {FormID:X8}" and every row as "{section}/{label}={value}", a link as
///     its FormID, a list as its items joined by ";" (a linked item by its value, any other as "{label}={value}");
///     Editor ID and Name are left out (they are the loader's, not this view's).
///     <para>
///         The Steam master (SHA-256 a26e21ea...) holds 1,252 ACTI, 501 DOOR, 186 FURN, 1,625 LIGH, 6,014 STAT and
///         142 TREE; the Xbox 360 master of the 2006-2-13 build (SHA-256 ecaa3ad3..., little-endian: it starts
///         "TES4") 790, 415, 168, 1,451, 5,217 and 116. Every one sits in a group on both: of the records outside every
///         group (the Xbox 360 master's 14,397 INFO and 2 TOFT; its other 16,025 TOFT sit inside a group and are
///         empty: OB-X360-TOFT/measure/x360-context.txt) none is of these six types, so no FormID is counted
///         twice. Each fact runs only on the file whose SHA-256 the lane measured: another file is skipped, not failed.
///     </para>
///     <para>
///         The digests are expected values from ow_digest.py, written with the package's own formatting rules (xEdit's
///         names, flags as "0x{hex} ({names})", floats by OblivionActorProfileFields.AsStored (the shortest round-trip
///         text, ".0" on a whole number), the marker flags as their set markers and bits); what they pin independently
///         is the bytes: every field at its offset in every record. They were not computed by a run of this class: its
///         first run confirms them. RECORDS-POLISH-1 changed the marker flags' text: the two FURN digests are its
///         copy of ow_digest.py's (TestOutput/matrix-plan-20261116/RECORDS-POLISH-1/tools), whose --stored-bytes run
///         reproduced the earlier digests. The current FURN digests name bit 30 Sitting and bit 31 Sleeping.
///     </para>
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class OblivionWorldObjectFieldsRetailTests
{
    private const uint Gate = 0x0005A01A;
    private const uint CaveEntrance = 0x000519F1;
    private const uint TrapDoor = 0x000094B0;
    private const uint Torch = 0x0002CF9F;
    private const uint FireLight = 0x000C5562;
    private const uint Deodar = 0x00022C53;
    private const uint DoubleBed = 0x00086E66;
    private const uint SigilStone = 0x000C89BA;

    private const string SteamMasterSha256 = "a26e21ea8c3041f8737ffb3a266129dedb7f8a88590625ecfecd5eb7f66b4a70";
    private const string Xbox360MasterSha256 = "ecaa3ad3dce778936a4d1ecfd21c5707c9ad189d1dce4e5eca6ab65ff8d46221";

    private static readonly string[] Types = ["ACTI", "DOOR", "FURN", "LIGH", "STAT", "TREE"];

    private static readonly int[] SteamCounts = [1252, 501, 186, 1625, 6014, 142];

    private static readonly int[] Xbox360Counts = [790, 415, 168, 1451, 5217, 116];

    private static readonly string[] SteamDigests =
    [
        "640419723b9d097ad5867f234dfccb629a6a48a9989f7a2d12130a29cd727cb2",
        "71fe6eab37fe63b335a51c442deec8f6c70a6b31aa47468fc762ab9fb83b523f",
        "f0dabd21d8bf98ce538a8c8b7027cbb24cade9f7359627d4627f8db3012d2a5f",
        "d95c234bdff4c01cd6fd42eaf73a20a10aa94923823054f44b9d552c5ecc1dd6",
        "636a43171c3ef91025e141bccaefeb72e65962dae6a826e3bfcb5051a2833a66",
        "9d1a108f6ea5a2ce6a9a1d306dda49df100a8d0269804a4895928afffa2235bd"
    ];

    private static readonly string[] Xbox360Digests =
    [
        "9d1304fe24023c62098f6548b622290eb5e2d58c66adb1bff360a7281553ab45",
        "98b0d81ee9a4cbe44ebe20e2818bc3b0d82a45e7f0e5b7a921ce41e6ec1660af",
        "8fdd26fbcf47546e13004795d3dd4bc5ab633846a1b4bb073cd4600d00a7598b",
        "4c193aa12e12e62636b8143f01d40d1b9f87529a8067ff45295cd7cba4dcf9dc",
        "25233e6fa716fca0da3484e0debd161bd5465b200356b2ed9a953ab9298f2af7",
        "3d7974a78efd8b47d60c1b82feeae12630c38db76d19ae54b657142148ebb35d"
    ];

    // Rows of the typed (New Vegas) records and renderers that no field of these six Oblivion layouts backs.
    private static readonly string[] TypedOnlyRows =
        ["Duration", "Markers", "Activ Sound", "Radio", "Water Type", "Falloff", "Bounds", "Model Filename"];

    private static readonly string[] GateDestinations = ["0x0003F551", "0x0004A99F", "0x0002C5E4", "0x00099C15"];

    private static readonly string[] DeodarSeeds =
        ["[0]=293247", "[1]=387418", "[2]=552389", "[3]=588007", "[4]=713028", "[5]=723835", "[6]=773253"];

    [Fact]
    public async Task OblivionEsm_SixWorldObjectTypesReadOblivionsFields()
    {
        var ct = TestContext.Current.CancellationToken;
        var esm = RealAssetPaths.Masters.Oblivion();
        BucketBTestGuard.SkipUnlessEnabled();
        Assert.SkipUnless(esm is not null, RealAssetPaths.SkipMessage("Oblivion.esm"));
        Assert.SkipUnless(await Sha256OfAsync(esm, ct) == SteamMasterSha256,
            $"{esm} is not the measured Steam master (SHA-256 {SteamMasterSha256}).");

        // Never disposed: RealAssetEsmCache owns the result.
        var result = await RealAssetEsmCache.LoadAsync(esm, ct);
        var records = result.Records;
        Assert.Equal(BethesdaGame.Oblivion, records.Game);
        var resolver = new FormIdResolver(records.FormIdToEditorId, records.FormIdToDisplayName);

        var built = BuildAll(records, resolver);
        AssertCountsAndDigests(built, SteamCounts, SteamDigests);
        // ow_census.py: 24 Oblivion gates and 18 doors with destinations; 3 lights Can be Carried and 1,064 with a
        // 32-byte DATA (Value and Weight); 57 trees with more than one seed; 9 scripted furniture pieces.
        AssertMeasuredCounts(built, 1064, 9);
        AssertBaseGameRecords(built);
        // Steam only: 7 trees (Mbush16 among them) store xEdit's default 0xCDCDCDC0 as their Shadow Radius.
        Assert.Equal(7, built["TREE"].Count(b => Row(b.Model, "Tree Data", "Shadow Radius") == "-842150464"));
        AssertTypedRowsAndShow(records, resolver, built);
    }

    [Fact]
    public async Task OblivionXbox360Esm_TheSameSixTypesReadTheSameFields()
    {
        var ct = TestContext.Current.CancellationToken;
        var esm = RealAssetPaths.Consoles.OblivionX360Master();
        BucketBTestGuard.SkipUnlessEnabled();
        Assert.SkipUnless(esm is not null, RealAssetPaths.SkipMessage("Oblivion.esm (Xbox 360)"));
        Assert.SkipUnless(await Sha256OfAsync(esm, ct) == Xbox360MasterSha256,
            $"{esm} is not the measured Xbox 360 master (SHA-256 {Xbox360MasterSha256}).");

        // Never disposed: RealAssetEsmCache owns the result. Loaded alone: the Steam master may be resident.
        var result = await RealAssetEsmCache.LoadAloneAsync(esm, ct);
        var records = result.Records;
        Assert.Equal(BethesdaGame.Oblivion, records.Game);
        var resolver = new FormIdResolver(records.FormIdToEditorId, records.FormIdToDisplayName);

        var built = BuildAll(records, resolver);
        AssertCountsAndDigests(built, Xbox360Counts, Xbox360Digests);
        // ow_census.py: the same gates, destinations, carried lights and seeds; 870 lights with a 32-byte DATA and
        // 8 scripted furniture pieces; no tree stores 0xCDCDCDC0.
        AssertMeasuredCounts(built, 870, 8);
        AssertBaseGameRecords(built);
        Assert.DoesNotContain(built["TREE"], b => Row(b.Model, "Tree Data", "Shadow Radius") == "-842150464");
        AssertTypedRowsAndShow(records, resolver, built);
    }

    // Every record of the six types, built the way the Records panel builds a schema row (its stored subrecords).
    private static Dictionary<string, List<(uint FormId, RecordDetailModel Model)>> BuildAll(
        RecordCollection records, FormIdResolver resolver)
    {
        var built = Types.ToDictionary(type => type, _ => new List<(uint, RecordDetailModel)>(),
            StringComparer.Ordinal);
        foreach (var record in records.GenericRecords
                     .Where(record => OblivionWorldObjectFields.Handles(record.RecordType))
                     .OrderBy(record => record.FormId))
        {
            Assert.True(OblivionWorldObjectFields.TryBuildForRecord(record, records, resolver, out var model),
                $"{record.RecordType} 0x{record.FormId:X8} did not build.");
            built[record.RecordType].Add((record.FormId, model!));
        }

        return built;
    }

    private static void AssertCountsAndDigests(
        Dictionary<string, List<(uint FormId, RecordDetailModel Model)>> built, int[] counts, string[] digests)
    {
        for (var i = 0; i < Types.Length; i++)
        {
            var models = built[Types[i]];
            Assert.Equal(counts[i], models.Count);
            Assert.Equal(counts[i], models.Select(b => b.FormId).Distinct().Count());
            AssertDigest(digests[i], models, Types[i]);
            Assert.All(models, b => Assert.All(TypedOnlyRows, label => Assert.Null(AnyEntry(b.Model, label))));
        }
    }

    private static void AssertMeasuredCounts(
        Dictionary<string, List<(uint FormId, RecordDetailModel Model)>> built, int lightsWithValue,
        int scriptedFurniture)
    {
        Assert.Equal(24, built["DOOR"].Count(b => Row(b.Model, "Door", "Flags")?.Contains("Oblivion Gate",
            StringComparison.Ordinal) == true));
        Assert.Equal(18, built["DOOR"].Count(b =>
            b.Model.Sections.Any(section => section.Title == "Random Teleport Destinations")));
        Assert.Equal(3, built["LIGH"].Count(b => Row(b.Model, "Light", "Flags")?.Contains("Can be Carried",
            StringComparison.Ordinal) == true));
        Assert.Equal(lightsWithValue, built["LIGH"].Count(b => Row(b.Model, "Light", "Value") is not null));
        Assert.Equal(57, built["TREE"].Count(b => Items(b.Model, "SpeedTree Seeds").Count > 1));
        Assert.Equal(scriptedFurniture, built["FURN"].Count(b => Entry(b.Model, "References", "Script") is not null));
    }

    // Base-game records both masters store with the same bytes (measure/picks-steam.txt and picks-x360.txt).
    private static void AssertBaseGameRecords(Dictionary<string, List<(uint FormId, RecordDetailModel Model)>> built)
    {
        AssertModel(built["DOOR"], Gate, model =>
        {
            Assert.Equal("0x01 (Oblivion Gate)", Row(model, "Door", "Flags"));
            Assert.Equal(GateDestinations, Items(model, "Random Teleport Destinations").Select(i => i.Value));
            Assert.Equal(0x000912BBu, Entry(model, "References", "Loop Sound")?.LinkedFormId);
            Assert.Equal("4918.8677", Row(model, "Presentation", "Bound Radius"));
            Assert.Equal("12", Row(model, "Presentation", "Textures"));
        });
        AssertModel(built["DOOR"], CaveEntrance, model =>
        {
            Assert.Equal("0x00", Row(model, "Door", "Flags"));
            var cells = Items(model, "Random Teleport Destinations");
            Assert.Equal(14, cells.Count);
            Assert.Equal(0x0005203Cu, cells[0].LinkedFormId);
            Assert.Equal(0x00099D8Cu, cells[^1].LinkedFormId);
        });
        AssertModel(built["DOOR"], TrapDoor,
            model => Assert.Equal("0x0C (Hidden, Minimal Use)", Row(model, "Door", "Flags")));
        AssertModel(built["LIGH"], Torch, model =>
        {
            Assert.Equal("1000", Row(model, "Light", "Time"));
            Assert.Equal("768", Row(model, "Light", "Radius"));
            Assert.Equal("#B87B45 (184, 123, 69)", Row(model, "Light", "Color"));
            Assert.Equal("0x0000003B (Dynamic, Can be Carried, Flicker, Unused, Off By Default)",
                Row(model, "Light", "Flags"));
            Assert.Equal("1E-45", Row(model, "Light", "Falloff Exponent"));
            Assert.Equal("1.0", Row(model, "Light", "FOV"));
            Assert.Equal("0", Row(model, "Light", "Value"));
            Assert.Equal(0x00097FC9u, Entry(model, "References", "Sound")?.LinkedFormId);
            Assert.Equal(@"Lights\IconTorch02.dds", Row(model, "Presentation", "Icon Filename"));
        });
        AssertModel(built["LIGH"], FireLight, model =>
        {
            Assert.Equal("-1", Row(model, "Light", "Time"));
            Assert.Null(Row(model, "Light", "Value"));
            Assert.Null(Row(model, "Light", "Weight"));
        });
        AssertModel(built["TREE"], Deodar, model =>
        {
            Assert.Equal(DeodarSeeds, Items(model, "SpeedTree Seeds").Select(i => $"{i.Label}={i.Value}"));
            Assert.Equal("380", Row(model, "Tree Data", "Shadow Radius"));
            Assert.Equal("1.2", Row(model, "Tree Data", "Rustle Speed"));
            Assert.Equal("1500.0", Row(model, "Billboard Dimensions", "Height"));
        });
        AssertModel(built["FURN"], DoubleBed,
            model => Assert.Equal("0x80000002 (Marker 1, Sleeping)", Row(model, "Furniture", "Marker Flags")));
        AssertModel(built["ACTI"], SigilStone, model =>
        {
            Assert.Equal(0x000BF02Eu, Entry(model, "References", "Script")?.LinkedFormId);
            Assert.Equal(0x0018D89Bu, Entry(model, "References", "Sound")?.LinkedFormId);
        });
    }

    // The panel lists the typed records the load keeps for the world viewer: each reaches the same view as its schema
    // record. `show` takes the view through ShowCommand's own renderer chain, before the typed door renderer.
    private static void AssertTypedRowsAndShow(
        RecordCollection records, FormIdResolver resolver,
        Dictionary<string, List<(uint FormId, RecordDetailModel Model)>> built)
    {
        AssertSameView(records.Doors.Single(d => d.FormId == Gate), records, resolver, built["DOOR"], Gate, "DOOR");
        AssertSameView(records.Lights.Single(l => l.FormId == Torch), records, resolver, built["LIGH"], Torch, "LIGH");
        AssertSameView(records.Trees.Single(t => t.FormId == Deodar), records, resolver, built["TREE"], Deodar,
            "TREE");
        AssertSameView(records.Furniture.Single(f => f.FormId == DoubleBed), records, resolver, built["FURN"],
            DoubleBed, "FURN");
        AssertSameView(records.Activators.Single(a => a.FormId == SigilStone), records, resolver, built["ACTI"],
            SigilStone, "ACTI");

        var gate = Show(records, resolver, Gate);
        Assert.Contains("Flags: 0x01 (Oblivion Gate)", gate, StringComparison.Ordinal);
        Assert.Contains("Random Teleport Destinations:", gate, StringComparison.Ordinal);
        var tree = Show(records, resolver, Deodar);
        Assert.Contains("[6]: 773253", tree, StringComparison.Ordinal);
        var torch = Show(records, resolver, Torch);
        Assert.Contains("Time: 1000", torch, StringComparison.Ordinal);
        Assert.DoesNotContain("Duration:", torch, StringComparison.Ordinal);
    }

    private static void AssertSameView(
        object typedRow, RecordCollection records, FormIdResolver resolver,
        List<(uint FormId, RecordDetailModel Model)> built, uint formId, string type)
    {
        Assert.True(OblivionWorldObjectFields.TryBuildForRecord(typedRow, records, resolver, out var model));
        var expected = built.Single(b => b.FormId == formId).Model;
        Assert.Equal(Line(type, formId, expected), Line(type, formId, model!));
    }

    private static string Show(RecordCollection records, FormIdResolver resolver, uint formId)
    {
        var rendered = false;
        var output = CliHelpers.CaptureSpectreOutput(console =>
        {
            console.Profile.Width = 400;
            rendered = ShowCommand.TryRender(records, resolver, formId, null, new ShowRenderContext(console));
        });
        Assert.True(rendered, $"No show renderer claimed 0x{formId:X8}.");
        return output;
    }

    // The digest line of one model (the class summary gives the form).
    private static string Line(string recordType, uint formId, RecordDetailModel model)
    {
        var parts = new List<string> { $"{recordType} {formId:X8}" };
        foreach (var section in model.Sections)
        {
            foreach (var entry in section.Entries)
            {
                if (entry.Label is "Editor ID" or "Name")
                {
                    continue;
                }

                var value = entry.Kind == RecordDetailEntryKind.List
                    ? string.Join(";", (entry.Items ?? []).Select(item =>
                        item.LinkedFormId is null ? $"{item.Label}={item.Value}" : item.Value))
                    : LinkOrValue(entry);
                parts.Add($"{section.Title}/{entry.Label}={value}");
            }
        }

        return string.Join("|", parts);
    }

    private static string? LinkOrValue(RecordDetailEntry entry)
    {
        return entry.LinkedFormId is { } linked
            ? "0x" + linked.ToString("X8", CultureInfo.InvariantCulture)
            : entry.Value;
    }

    private static void AssertModel(
        List<(uint FormId, RecordDetailModel Model)> built, uint formId, Action<RecordDetailModel> check)
    {
        var match = built.Where(b => b.FormId == formId).ToList();
        Assert.True(match.Count == 1, $"Expected one record 0x{formId:X8}; found {match.Count}.");
        check(match[0].Model);
    }

    private static async Task<string> Sha256OfAsync(string path, CancellationToken ct)
    {
        await using var stream = new FileStream(path, new FileStreamOptions
        {
            Mode = FileMode.Open,
            Access = FileAccess.Read,
            Share = FileShare.Read,
            Options = FileOptions.Asynchronous | FileOptions.SequentialScan,
            BufferSize = 1 << 20
        });
        return Convert.ToHexStringLower(await SHA256.HashDataAsync(stream, ct));
    }

    private static void AssertDigest(
        string expected, List<(uint FormId, RecordDetailModel Model)> built, string recordType)
    {
        var lines = built.Select(b => Line(recordType, b.FormId, b.Model)).ToList();
        var actual = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join("\n", lines))));
        Assert.True(expected == actual,
            $"{recordType} digest {actual} is not {expected}; first lines:\n{string.Join("\n", lines.Take(5))}");
    }

    private static List<RecordDetailListItem> Items(RecordDetailModel model, string section)
    {
        return model.Sections.Where(candidate => candidate.Title == section)
            .SelectMany(candidate => candidate.Entries)
            .SelectMany(entry => entry.Items ?? [])
            .ToList();
    }

    private static RecordDetailEntry? AnyEntry(RecordDetailModel model, string label)
    {
        return model.Sections.SelectMany(section => section.Entries).FirstOrDefault(entry => entry.Label == label);
    }

    private static RecordDetailEntry? Entry(RecordDetailModel model, string section, string label)
    {
        return model.Sections.Where(candidate => candidate.Title == section)
            .SelectMany(candidate => candidate.Entries)
            .SingleOrDefault(entry => entry.Label == label);
    }

    private static string? Row(RecordDetailModel model, string section, string label)
    {
        return Entry(model, section, label)?.Value;
    }
}
