using BethesdaMultitool.Core.Analysis;
using BethesdaMultitool.Core.Formats.Esm.Inspection;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Records;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.Inspection;

public sealed class PlacementBrowserEntryTests
{
    [Fact]
    public void ConcurrentDetailReadsShareTheSameOccurrence()
    {
        var reads = 0;
        var path = Path.GetFullPath("Placement.esm");
        var occurrence = new PlacementOccurrence
        {
            SourcePath = path, SourceKind = "plugin-record", RecordType = "REFR",
            FormId = 0x200, Offset = 24, AssignmentSource = "physical-cell-child-GRUP", PayloadStatus = "readable"
        };
        var entry = Create(path, (_, _) =>
        {
            Interlocked.Increment(ref reads);
            return [occurrence];
        });
        Assert.Equal(0, reads);

        var results = new PlacementOccurrence?[32];
        Parallel.For(0, results.Length, i => results[i] = entry.Read());

        Assert.All(results, result => Assert.Same(occurrence, result));
        Assert.Equal(1, reads);
    }

    [Fact]
    public void MissingDetailIsCached()
    {
        var reads = 0;
        var entry = Create("Placement.esm", (_, _) =>
        {
            reads++;
            return [];
        });
        Assert.Equal(0, reads);

        Assert.Null(entry.Read());
        Assert.Null(entry.Read());
        Assert.Equal(1, reads);
    }

    [Fact]
    public void FailedDetailReadCachesTheOriginalException()
    {
        var reads = 0;
        var failure = new InvalidDataException("Unreadable placement data");
        var entry = Create("Placement.esm", (_, _) =>
        {
            reads++;
            throw failure;
        });
        Assert.Equal(0, reads);

        Assert.Same(failure, Assert.Throws<InvalidDataException>(() => entry.Read()));
        Assert.Same(failure, Assert.Throws<InvalidDataException>(() => entry.Read()));
        Assert.Equal(1, reads);
    }

    private static PlacementBrowserEntry Create(string path, Func<uint, long, IReadOnlyList<PlacementOccurrence>> read)
    {
        var header = new DetectedMainRecord("REFR", 0, 0, 0x200, 24, false);
        var source = new PlacementBrowserSource(path, AnalysisFileType.EsmFile,
            new EsmRecordScanResult { MainRecords = [header] }, read);
        return Assert.Single(PlacementBrowserCatalog.Create([source]));
    }
}
