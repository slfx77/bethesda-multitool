using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.Esm.Localization;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.World;
using BethesdaMultitool.Core.Formats.Esm.Parsing;
using BethesdaMultitool.Core.Formats.Esm.Records;
using BethesdaMultitool.Core.Formats.Esm.Runtime;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.Parsing;

/// <summary>
///     A localized plugin's map marker is named in every panel that links to it. The schema reader reads no placement,
///     so its name comes from the scan, resolved through the string tables.
/// </summary>
public sealed class PlacementNameTests
{
    private const uint Marker = 0x0001A2B3;
    private const uint NamesId = 0x000044AA;

    [Fact]
    public void AMapMarkerOfALocalizedPluginTakesItsNameFromTheStringTables()
    {
        var context = Context(new EsmRecordScanResult { RefrRecords = [Reference(Marker, Id(NamesId))] }, true);

        context.AddPlacementNames();

        Assert.Equal("Riverwood", context.FormIdToFullName[Marker]);
    }

    [Fact]
    public void ARecordTheSchemaReaderNamedKeepsItsName()
    {
        var context = Context(new EsmRecordScanResult { RefrRecords = [Reference(Marker, Id(NamesId))] }, true);
        context.FormIdToFullName[Marker] = "Read by the schema";

        context.AddPlacementNames();

        Assert.Equal("Read by the schema", context.FormIdToFullName[Marker]);
    }

    [Fact]
    public void ADefinitionsOnlyScanNamesTheSamePlacementsAsTheFullScan()
    {
        const uint withoutBase = 0x0001A2B4;
        var scan = new EsmRecordScanResult
        {
            PlacementBases = [new PlacementBase(Marker, 0x00000010, "REFR")],
            LeftOutNames =
            [
                new LeftOutName(Marker, "REFR", Id(NamesId)),
                new LeftOutName(withoutBase, "REFR", Id(NamesId))
            ]
        };
        var context = Context(scan, true);

        context.AddPlacementNames();

        Assert.Equal("Riverwood", context.FormIdToFullName[Marker]);
        Assert.False(context.FormIdToFullName.ContainsKey(withoutBase));
    }

    [Fact]
    public void APluginWithInlineNamesAlreadyTookThemFromTheScan()
    {
        var context = Context(new EsmRecordScanResult { RefrRecords = [Reference(Marker, "Goodsprings\0"u8.ToArray())] }, false);

        context.AddPlacementNames();

        Assert.False(context.FormIdToFullName.ContainsKey(Marker));
    }

    private static RecordParserContext Context(EsmRecordScanResult scan, bool localized) =>
        new(scan, null, (IMemoryAccessor?)null, 0, null,
            localized
                ? LocalizedStringTables.Create(new Dictionary<uint, string> { [NamesId] = "Riverwood" },
                    new Dictionary<uint, string>(), new Dictionary<uint, string>(), false)
                : null);

    private static ExtractedRefrRecord Reference(uint formId, byte[] fullName) => new()
    {
        Header = new DetectedMainRecord("REFR", 64, 0, formId, 0, false),
        BaseFormId = 0x00000010,
        IsMapMarker = true,
        MarkerNameRaw = fullName
    };

    private static byte[] Id(uint stringId)
    {
        var bytes = new byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(bytes, stringId);
        return bytes;
    }
}
