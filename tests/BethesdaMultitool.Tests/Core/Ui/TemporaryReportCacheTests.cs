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

    [Fact]
    public void AFolderNobodyOwnsIsRemovedAndAnOwnedOrNewOneIsKept()
    {
        var temp = Directory.CreateTempSubdirectory("bmt-report-sweep-");
        try
        {
            var now = DateTime.UtcNow;
            var abandoned = temp.CreateSubdirectory(TemporaryReportCache.FolderPrefix + "abandoned");
            File.WriteAllText(Path.Combine(abandoned.FullName, TemporaryReportCache.OwnerFileName), string.Empty);
            File.WriteAllText(Path.Combine(abandoned.CreateSubdirectory("KEY").FullName, "summary.txt"), "left behind");
            var owned = temp.CreateSubdirectory(TemporaryReportCache.FolderPrefix + "owned");
            var ownerless = temp.CreateSubdirectory(TemporaryReportCache.FolderPrefix + "ownerless");
            var unrelated = temp.CreateSubdirectory("other-reports");
            using (new FileStream(Path.Combine(owned.FullName, TemporaryReportCache.OwnerFileName), FileMode.CreateNew,
                       FileAccess.ReadWrite, FileShare.None))
            {
                // The folder whose owner file nobody holds goes at once; a folder without one is still inside its grace.
                Assert.Equal(1, TemporaryReportCache.RemoveAbandoned(temp.FullName, now));
                Assert.False(Directory.Exists(abandoned.FullName));
                Assert.True(Directory.Exists(ownerless.FullName));
                Assert.True(Directory.Exists(owned.FullName));

                // Past the grace the ownerless folder goes too. The held one stays however old it is.
                var later = now + TemporaryReportCache.OwnerlessGrace + TimeSpan.FromMinutes(1);
                Assert.Equal(1, TemporaryReportCache.RemoveAbandoned(temp.FullName, later));
                Assert.False(Directory.Exists(ownerless.FullName));
                Assert.True(Directory.Exists(owned.FullName));
                Assert.True(Directory.Exists(unrelated.FullName));
            }

            // Once its owner has let go, the folder is abandoned like the first.
            Assert.Equal(1, TemporaryReportCache.RemoveAbandoned(temp.FullName, now));
            Assert.False(Directory.Exists(owned.FullName));
        }
        finally { temp.Delete(recursive: true); }
    }

    [Fact]
    public async Task AnOpenCacheHoldsItsFolderAgainstTheSweep()
    {
        var cache = new TemporaryReportCache();
        var key = TemporaryReportCache.SourceKey(["Synthetic.esm"], "plugin");
        try
        {
            var report = Assert.Single(await cache.GetAsync(key, directory =>
                File.WriteAllTextAsync(Path.Combine(directory, "summary.txt"), "kept"), default));
            var root = report.Directory!.Parent!;
            Assert.StartsWith(TemporaryReportCache.FolderPrefix, root.Name, StringComparison.Ordinal);

            TemporaryReportCache.RemoveAbandoned(root.Parent!.FullName, DateTime.UtcNow);

            Assert.True(File.Exists(report.FullName));
            Assert.Equal("summary.txt", Assert.Single(await cache.GetAsync(key, _ => Task.CompletedTask, default)).Name);
        }
        finally { await cache.CloseAsync(); }
    }
}
