using BethesdaMultitool.Core.Ui;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Ui;

public sealed class TemporaryReportCacheTests
{
    [Fact]
    public void PreviewReadsUtf8PagesAndSearchesAcrossTheEntireReport()
    {
        var path = Path.GetTempFileName();
        try
        {
            // Put CR and LF on opposite sides of the indexer's buffer boundary.
            var first = new string('x', 65535);
            File.WriteAllText(path, first + "\r\n" + "Café aaa\r漢字\nLast aaa\n");
            var preview = ReportPreviewDocument.Open(path, default);
            Assert.Equal(5, preview.LineCount);
            Assert.Equal(new[] { "漢字", "Last aaa", "" }, preview.ReadPage(2, 3));
            var hits = preview.Search("aa", default);
            Assert.Equal(4L, hits.Count);
            Assert.Equal(2, hits.MatchingLines);
            var coordinates = Enumerable.Range(0, 4).Select(index =>
            {
                var (line, ordinal, count) = hits.Locate(index);
                return (line, hits.FindColumn(preview.ReadPage(line, 1)[0], ordinal, count));
            });
            Assert.Equal(new[] { (1, 5), (1, 6), (3, 5), (3, 6) }, coordinates);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void RepeatedMatchesKeepOneEntryPerMatchingLineAndUseCaseInsensitiveOverlap()
    {
        var path = Path.GetTempFileName();
        try
        {
            var dense = string.Concat(Enumerable.Repeat("Aa", 50_000));
            File.WriteAllText(path, "none\n" + dense + "\n\nAaaA");
            var preview = ReportPreviewDocument.Open(path, default);
            var matches = preview.Search("aA", default);
            Assert.Equal(100_002L, matches.Count);
            Assert.Equal(2, matches.MatchingLines);
            foreach (var index in new[] { 0, 1, 49_999, 99_998, 99_999, 100_000, 100_001 })
            {
                var (line, ordinal, count) = matches.Locate(index);
                Assert.Equal(index < 99_999 ? 1 : 3, line);
                Assert.Equal(index < 99_999 ? index : index - 99_999,
                    matches.FindColumn(preview.ReadPage(line, 1)[0], ordinal, count));
            }
            Assert.Throws<ArgumentOutOfRangeException>(() => matches.Locate(matches.Count));
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public async Task ConcurrentVisitsReuseACompletedReportAndCloseRemovesItsFiles()
    {
        var cache = new TemporaryReportCache();
        var key = TemporaryReportCache.SourceKey(["FalloutNV.esm"], "plugin");
        var writes = 0;
        async Task Generate(string directory)
        {
            Interlocked.Increment(ref writes);
            await File.WriteAllTextAsync(Path.Combine(directory, "summary.txt"), "Fresh report");
        }
        FileInfo report;
        try
        {
            var visits = await Task.WhenAll(cache.GetAsync(key, Generate, default), cache.GetAsync(key, Generate, default));
            report = Assert.Single(visits[0]);
            Assert.Equal(report.FullName, Assert.Single(visits[1]).FullName);
            Assert.Equal(1, writes);
            Assert.Equal("Fresh report", await File.ReadAllTextAsync(report.FullName));
        }
        finally { await cache.CloseAsync(); }
        Assert.False(File.Exists(report.FullName));
    }

    [Fact]
    public async Task FailedSetIsDiscardedAndCanBeRegenerated()
    {
        var cache = new TemporaryReportCache();
        var key = TemporaryReportCache.SourceKey(["xex44.dmp"], "dump");
        try
        {
            await Assert.ThrowsAsync<InvalidDataException>(() => cache.GetAsync(key, async directory =>
            {
                await File.WriteAllTextAsync(Path.Combine(directory, "incomplete.csv"), "partial");
                throw new InvalidDataException();
            }, default));
            var retry = await cache.GetAsync(key, directory =>
                File.WriteAllTextAsync(Path.Combine(directory, "summary.txt"), "retry"), default);
            Assert.Equal("summary.txt", Assert.Single(retry).Name);
            Assert.NotEqual(key, TemporaryReportCache.SourceKey(["xex44.dmp", "FalloutNV.esm"], "dump"));
        }
        finally { await cache.CloseAsync(); }
    }
}
