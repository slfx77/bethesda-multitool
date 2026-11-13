using System.Text.RegularExpressions;
using BethesdaMultitool.Core.Formats.Esm.Export.Comparison;
using BethesdaMultitool.Core.Formats.Esm.Export.Report;
using BethesdaMultitool.Core.Formats.Esm.Export.Support;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.Export;

/// <summary>
///     Bounds for the four page patterns of <see cref="ComparisonBlobReader" />: they run on the non-backtracking
///     engine with their pattern text unchanged, keep every result the old backtracking engine gave on the
///     writer's shapes and on the greedy edge cases, and stay linear on large malformed pages. Every expected
///     value is a hand walk of the old pattern; the differential check runs the old text on the old engine.
/// </summary>
public sealed class ComparisonBlobReaderBoundsTests
{
    private const string OldSingleText =
        "<script[^>]*id=\"record-data\"[^>]*>(?<payload>[^<]+)</script>";

    private const string OldChunkText =
        "<script[^>]*class=\"record-data-chunk\"[^>]*>(?<payload>[^<]+)</script>";

    private const string OldDataZText =
        "<script[^>]*id=\"chunk-\\d+\"[^>]*data-z=\"(?<payload>[^\"]+)\"[^>]*>";

    private const string OldMarkerText =
        "<script[^>]*id=\"chunk-\\d+\"[^>]*data-external-key=\"(?<key>[^\"]+)\"[^>]*data-src=\"(?<src>[^\"]+)\"[^>]*>";

    // The old fields were RegexOptions.Compiled only; without Compiled the oracle is the plain backtracking
    // interpreter. The timeout only stops a runaway oracle: the oracle never sees a large input.
    private static readonly TimeSpan OracleTimeout = TimeSpan.FromSeconds(1);

    // Catches: a field reverted to RegexOptions.Compiled, Compiled kept beside NonBacktracking, another option
    // added, or any edit to the pattern text (the language would no longer be the old one).
    [Theory]
    [InlineData("Single")]
    [InlineData("Chunk")]
    [InlineData("DataZ")]
    [InlineData("Marker")]
    public void Each_page_pattern_runs_non_backtracking_with_its_old_text(string pattern)
    {
        var regex = Production(pattern);

        Assert.Equal(RegexOptions.NonBacktracking, regex.Options);
        Assert.False(regex.Options.HasFlag(RegexOptions.Compiled));
        Assert.Equal(OldText(pattern), regex.ToString());
    }

    // Rows P1 to P5, C1, C2 and Z1 to Z4 of the design (section 2.1). Catches, per row: P3 and Z3 a payload
    // allowed to be empty; P4 a Single pattern that reads the hidden div's id; P5 a match that starts at the
    // second "<script" instead of the leftmost one; C2 a pattern that runs across tags (one match, not two);
    // Z2 a first-occurrence scan (it would give "AA"); Z4 a scan that ends a tag at its first '>' (it would
    // miss "A>B"). Every row also checks every group against the old engine.
    [Theory]
    [InlineData("Single", "<script type=\"application/octet-stream\" id=\"record-data\">QUJD</script>", 1, 0,
        "QUJD")] // P1, the writer's shape
    [InlineData("Single", "<script id=\"record-data\">\nQUJD\n</script>", 1, 0, "\nQUJD\n")] // P2
    [InlineData("Single", "<script id=\"record-data\"></script>", 0, -1, "")] // P3
    [InlineData("Single",
        "<div id=\"record-data\" hidden><script class=\"record-data-chunk\">QQ==</script></div>", 0, -1,
        "")] // P4
    [InlineData("Single", "<script <script id=\"record-data\">AB</script>", 1, 0, "AB")] // P5
    [InlineData("Chunk",
        "<div id=\"record-data\" hidden><script class=\"record-data-chunk\">QQ==</script></div>", 1, 29,
        "QQ==")] // C1: "<div id=\"record-data\" hidden>" is 29 characters
    [InlineData("Chunk",
        "<script type=\"application/octet-stream\" class=\"record-data-chunk\">QUJD</script>" +
        "<script type=\"application/octet-stream\" class=\"record-data-chunk\">RUZH</script>", 2, 0,
        "QUJD|RUZH")] // C2
    [InlineData("DataZ",
        "<script type=\"application/json\" id=\"chunk-3\" data-group=\"Goodsprings &amp; Co\" data-z=\"QUJD\"></script>",
        1, 0, "QUJD")] // Z1, the writer's shape
    [InlineData("DataZ", "<script id=\"chunk-1\" data-z=\"AA\" data-z=\"BB\">", 1, 0, "BB")] // Z2
    [InlineData("DataZ", "<script id=\"chunk-1\" data-z=\"\">", 0, -1, "")] // Z3
    [InlineData("DataZ", "<script id=\"chunk-1\" data-z=\"A>B\">", 1, 0, "A>B")] // Z4
    public void Payload_patterns_keep_the_old_results(
        string pattern,
        string input,
        int expectedCount,
        int expectedFirstIndex,
        string expectedPayloads)
    {
        var matches = Production(pattern).Matches(input);

        Assert.Equal(expectedCount, matches.Count);
        if (expectedCount > 0)
        {
            Assert.Equal(expectedFirstIndex, matches[0].Index);
            Assert.Equal(expectedPayloads, string.Join("|", matches.Select(m => m.Groups["payload"].Value)));
        }

        AssertAgreesWithOldEngine(pattern, input);
    }

    // Rows E1 to E4 of the design (section 2.1). Catches: E2 a first-occurrence scan for data-src (it would give
    // "s1"); E3 a first-occurrence scan for the key (it would give "k1"); E4 a scan that accepts the two
    // attributes in either order. Every row also checks every group against the old engine.
    [Theory]
    [InlineData(
        "<script type=\"application/json\" id=\"chunk-0\" data-group=\"G\" data-external-key=\"chunk-0\" data-src=\"compare_cell_chunks/chunk-0.js\"></script>",
        1, "chunk-0", "compare_cell_chunks/chunk-0.js")] // E1, the writer's shape
    [InlineData("<script id=\"chunk-0\" data-external-key=\"k1\" data-src=\"s1\" data-src=\"s2\">", 1, "k1",
        "s2")] // E2
    [InlineData("<script id=\"chunk-0\" data-external-key=\"k1\" data-external-key=\"k2\" data-src=\"s\">", 1, "k2",
        "s")] // E3
    [InlineData("<script id=\"chunk-0\" data-src=\"s\" data-external-key=\"k\">", 0, "", "")] // E4
    public void Marker_pattern_keeps_the_old_results(
        string input,
        int expectedCount,
        string expectedKey,
        string expectedSrc)
    {
        var matches = ComparisonBlobReader.ExternalChunkMarkerRegex.Matches(input);

        Assert.Equal(expectedCount, matches.Count);
        if (expectedCount > 0)
        {
            Assert.Equal(0, matches[0].Index);
            Assert.Equal(expectedKey, matches[0].Groups["key"].Value);
            Assert.Equal(expectedSrc, matches[0].Groups["src"].Value);
        }

        AssertAgreesWithOldEngine("Marker", input);
    }

    // M1. Catches: SinglePayloadRegex back on the backtracking engine (the guard fails at once, before the input
    // exists, instead of the old pattern stalling the suite on this page) and a pattern that finds a payload
    // where no tag is closed.
    [Fact]
    public void Single_pattern_finds_nothing_in_a_large_page_of_unclosed_tags()
    {
        Assert.True(ComparisonBlobReader.SinglePayloadRegex.Options.HasFlag(RegexOptions.NonBacktracking));

        // 20,000 units of 25 characters: 500,000.
        var input = string.Concat(Enumerable.Repeat("<script id=\"record-data\" ", 20_000));
        Assert.Equal(500_000, input.Length);

        Assert.Empty(ComparisonBlobReader.SinglePayloadRegex.Matches(input));
        Assert.Null(ComparisonBlobReader.ExtractCompressedPayload(input));
    }

    // M2. Catches: ChunkRegex back on the backtracking engine (guard) and a match where no tag is closed.
    [Fact]
    public void Chunk_pattern_finds_nothing_in_a_large_page_of_unclosed_tags()
    {
        Assert.True(ComparisonBlobReader.ChunkRegex.Options.HasFlag(RegexOptions.NonBacktracking));

        // 20,000 units of 34 characters: 680,000.
        var input = string.Concat(Enumerable.Repeat("<script class=\"record-data-chunk\" ", 20_000));
        Assert.Equal(680_000, input.Length);

        Assert.Empty(ComparisonBlobReader.ChunkRegex.Matches(input));
        Assert.Null(ComparisonBlobReader.ExtractCompressedPayload(input));
    }

    // M3. Catches: ChunkDataZRegex back on the backtracking engine (guard) and a match where no tag is closed.
    [Fact]
    public void DataZ_pattern_finds_nothing_in_a_large_page_of_unclosed_tags()
    {
        Assert.True(ComparisonBlobReader.ChunkDataZRegex.Options.HasFlag(RegexOptions.NonBacktracking));

        // 20,000 units of 32 characters: 640,000.
        var input = string.Concat(Enumerable.Repeat("<script id=\"chunk-1\" data-z=\"x\" ", 20_000));
        Assert.Equal(640_000, input.Length);

        Assert.Empty(ComparisonBlobReader.ChunkDataZRegex.Matches(input));
    }

    // M4. Catches: ExternalChunkMarkerRegex back on the backtracking engine (guard) and a match where no tag is
    // closed.
    [Fact]
    public void Marker_pattern_finds_nothing_in_a_large_page_of_unclosed_tags()
    {
        Assert.True(ComparisonBlobReader.ExternalChunkMarkerRegex.Options.HasFlag(RegexOptions.NonBacktracking));

        // 10,000 units of 56 characters ("<script" 7, " " 1, "id=\"chunk-1\"" 12, " " 1,
        // "data-external-key=\"k\"" 21, " " 1, "data-src=\"s\"" 12, " " 1): 560,000.
        var input = string.Concat(
            Enumerable.Repeat("<script id=\"chunk-1\" data-external-key=\"k\" data-src=\"s\" ", 10_000));
        Assert.Equal(560_000, input.Length);

        Assert.Empty(ComparisonBlobReader.ExternalChunkMarkerRegex.Matches(input));
    }

    // M5. Read runs SinglePayloadRegex, then ChunkRegex on a page that misses the first, so both guards come
    // first. Catches: either field back on the backtracking engine, and a Read that returns a page (or throws)
    // for a page with no record-data script instead of null (the caller's existing Skipping line).
    [Fact]
    public void Read_returns_null_for_a_large_page_of_unclosed_tags()
    {
        Assert.True(ComparisonBlobReader.SinglePayloadRegex.Options.HasFlag(RegexOptions.NonBacktracking));
        Assert.True(ComparisonBlobReader.ChunkRegex.Options.HasFlag(RegexOptions.NonBacktracking));

        var input = string.Concat(Enumerable.Repeat("<script id=\"record-data\" ", 20_000));
        var directory = CreateTempDirectory();
        try
        {
            var path = Path.Combine(directory, "compare_bad.html");
            File.WriteAllText(path, input);

            Assert.Null(ComparisonBlobReader.Read(path));
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }

    // M6, the one large MATCH input. Catches: ChunkDataZRegex back on the backtracking engine (guard), a match
    // that runs across tags (fewer matches), a lost or shifted match (count or index), and a payload that takes
    // the closing quote or more.
    [Fact]
    public void DataZ_pattern_finds_every_tag_of_a_large_well_formed_page()
    {
        Assert.True(ComparisonBlobReader.ChunkDataZRegex.Options.HasFlag(RegexOptions.NonBacktracking));

        // One tag is 35 characters: "<script" 7, " " 1, "id=\"chunk-1\"" 12, " " 1, "data-z=\"QQ==\"" 13, ">" 1.
        // 20,000 tags: 700,000 characters; the last tag starts at 19,999 x 35 = 699,965.
        var input = string.Concat(Enumerable.Repeat("<script id=\"chunk-1\" data-z=\"QQ==\">", 20_000));
        Assert.Equal(700_000, input.Length);

        var matches = ComparisonBlobReader.ChunkDataZRegex.Matches(input);

        Assert.Equal(20_000, matches.Count);
        Assert.Equal(0, matches[0].Index);
        Assert.Equal(699_965, matches[^1].Index);
        for (var i = 0; i < matches.Count; i++)
        {
            Assert.Equal(i * 35, matches[i].Index);
            Assert.Equal(35, matches[i].Length);
            Assert.Equal("QQ==", matches[i].Groups["payload"].Value);
        }
    }

    // The data-z round trip: the real writer's chunked page (GenerateChunkedPage writes the index in one
    // id="record-data" script and each group's records in a data-z chunk tag) read back by Read. The index blob
    // of a chunked page holds no "records", so both FormIDs can only come from the data-z chunk. Catches: a
    // ChunkDataZRegex that misses the writer's tag (page.Records empty), and a page that reaches its records
    // some other way than pattern 3 (the html holds no external marker).
    [Fact]
    public void Read_rehydrates_a_written_data_z_chunked_page()
    {
        var index = new CrossDumpRecordIndex();
        index.Dumps.Add(new DumpSnapshot(
            "build_01.dmp",
            new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc),
            "build_01",
            true));
        index.StructuredRecords["Cell"] = new Dictionary<uint, Dictionary<int, RecordReport>>
        {
            [0x00005000] = new()
            {
                [0] = new RecordReport(
                    "Cell",
                    0x00005000,
                    "GoodspringsA",
                    "Goodsprings A",
                    [new ReportSection("Environment", [new ReportField("Interior", ReportValue.Bool(false))])])
            },
            [0x00005001] = new()
            {
                [0] = new RecordReport(
                    "Cell",
                    0x00005001,
                    "GoodspringsB",
                    "Goodsprings B",
                    [new ReportSection("Environment", [new ReportField("Interior", ReportValue.Bool(false))])])
            }
        };
        index.RecordGroups["Cell"] = new Dictionary<uint, string>
        {
            [0x00005000] = "Goodsprings",
            [0x00005001] = "Goodsprings"
        };
        index.CellGridCoords[0x00005000] = (4, -2);
        index.CellGridCoords[0x00005001] = (5, -2);

        // A 1-character inline limit sends the grouped Cell page down the chunked (data-z) path.
        var files = CrossDumpJsonHtmlWriter.GenerateAll(index, 1);
        var html = files["compare_cell.html"];
        Assert.Single(ComparisonBlobReader.ChunkDataZRegex.Matches(html));
        Assert.DoesNotContain("data-external-key=", html, StringComparison.Ordinal);

        var directory = CreateTempDirectory();
        try
        {
            var path = Path.Combine(directory, "compare_cell.html");
            File.WriteAllText(path, html);

            var page = ComparisonBlobReader.Read(path);

            Assert.NotNull(page);
            Assert.Equal("Cell", page.RecordType);
            Assert.Equal(2, page.Records.Count);
            Assert.Contains(0x00005000u, page.Records.Keys);
            Assert.Contains(0x00005001u, page.Records.Keys);
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }

    // The production bounds-only path must preserve capture extraction, single precedence and per-chunk trim.
    // The independent old-engine oracle runs only these short inputs; expected values are literal.
    [Theory]
    [InlineData("", null)]
    [InlineData("<script id=\"record-data\"></script>", null)]
    [InlineData("<script id=\"record-data\"> \r\n\t</script>", "")]
    [InlineData("<p>ignored</p><script id=\"record-data\"> A>B </script>", "A>B")]
    [InlineData("<script <script id=\"record-data\" id=\"record-data\">AB</script>", "AB")]
    [InlineData("<script id=\"record-data\">A</script><script id=\"record-data\">B</script>", "A")]
    [InlineData("<script class=\"record-data-chunk\">chunk</script><script id=\"record-data\">single</script>", "single")]
    [InlineData("<script class=\"record-data-chunk\">chunk</script><script id=\"record-data\"> </script>", "")]
    [InlineData("<script id=\"record-data\"></script><script class=\"record-data-chunk\">chunk</script>", "chunk")]
    [InlineData("<div id=\"record-data\"><script class=\"record-data-chunk\">QQ==</script></div>", "QQ==")]
    [InlineData("<script class=\"record-data-chunk\">\u00A0A>\u2003</script><script class=\"record-data-chunk\">\tB\r\n</script>", "A>B")]
    [InlineData("<script <script class=\"record-data-chunk\" class=\"record-data-chunk\">AB</script>", "AB")]
    [InlineData("<script id=\"record-data\">A<em>B</em></script><script class=\"record-data-chunk\">fallback</script>", "fallback")]
    public void Payload_selection_keeps_the_old_capture_boundaries(string input, string? expected)
    {
        var single = new Regex(OldSingleText, RegexOptions.None, OracleTimeout).Match(input);
        var chunks = new Regex(OldChunkText, RegexOptions.None, OracleTimeout).Matches(input);
        var oldPayload = single.Success
            ? single.Groups["payload"].Value.Trim()
            : chunks.Count == 0
                ? null
                : string.Concat(chunks.Select(match => match.Groups["payload"].Value.Trim()));

        Assert.Equal(expected, oldPayload);
        Assert.Equal(oldPayload, ComparisonBlobReader.ExtractCompressedPayload(input));
    }

    [Fact]
    public void Payload_selection_preserves_long_chunk_bodies_and_individual_trim()
    {
        var first = new string('A', 524_288);
        var second = new string('B', 524_288);
        var input = "<script class=\"record-data-chunk\"> \n" + first + "\t</script>" +
                    "<script class=\"record-data-chunk\">\u00A0" + second + "\u2003</script>";

        Assert.Equal(first + second, ComparisonBlobReader.ExtractCompressedPayload(input));
    }

    private static Regex Production(string pattern)
    {
        return pattern switch
        {
            "Single" => ComparisonBlobReader.SinglePayloadRegex,
            "Chunk" => ComparisonBlobReader.ChunkRegex,
            "DataZ" => ComparisonBlobReader.ChunkDataZRegex,
            "Marker" => ComparisonBlobReader.ExternalChunkMarkerRegex,
            _ => throw new ArgumentOutOfRangeException(nameof(pattern), pattern, "Unknown pattern name.")
        };
    }

    private static string OldText(string pattern)
    {
        return pattern switch
        {
            "Single" => OldSingleText,
            "Chunk" => OldChunkText,
            "DataZ" => OldDataZText,
            "Marker" => OldMarkerText,
            _ => throw new ArgumentOutOfRangeException(nameof(pattern), pattern, "Unknown pattern name.")
        };
    }

    // The oracle is the old pattern text on the old (backtracking) engine, written here; it is never the
    // production field. Only the design's short rows reach it.
    private static void AssertAgreesWithOldEngine(string pattern, string input)
    {
        var oracle = new Regex(OldText(pattern), RegexOptions.None, OracleTimeout);
        var expected = oracle.Matches(input);
        var actual = Production(pattern).Matches(input);

        Assert.Equal(expected.Count, actual.Count);
        for (var i = 0; i < expected.Count; i++)
        {
            foreach (var name in oracle.GetGroupNames())
            {
                var expectedGroup = expected[i].Groups[name];
                var actualGroup = actual[i].Groups[name];
                Assert.Equal(expectedGroup.Success, actualGroup.Success);
                Assert.Equal(expectedGroup.Index, actualGroup.Index);
                Assert.Equal(expectedGroup.Length, actualGroup.Length);
                Assert.Equal(expectedGroup.Value, actualGroup.Value);
            }
        }
    }

    private static string CreateTempDirectory()
    {
        var directory = Path.Combine(Path.GetTempPath(), "BmtRegexBounds_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        return directory;
    }
}
