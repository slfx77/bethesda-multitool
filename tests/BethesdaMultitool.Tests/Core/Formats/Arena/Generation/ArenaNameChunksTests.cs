using BethesdaMultitool.Core.Formats.Arena.Generation;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Arena.Generation;

/// <summary>
///     NAMECHNK.DAT's reader (the list walk 1194:08DE / 1194:0901 follows) over the synthetic file: every list comes back in
///     file order, and a file that does not tile into whole lists, or holds something the name rules cannot carry, is
///     refused.
/// </summary>
public sealed class ArenaNameChunksTests
{
    [Fact]
    public void Parse_SyntheticFile_ReadsEveryListAndStringInFileOrder()
    {
        var chunks = ArenaSyntheticNames.Chunks();

        Assert.Equal(ArenaNameChunks.ListCount, chunks.Lists.Count);
        Assert.Equal(ArenaSyntheticNames.ListCounts, chunks.Lists.Select(static list => list.Count));
        Assert.Equal("[0:0]", chunks.Lists[0][0]);
        Assert.Equal("[6:50]", chunks.Lists[6][50]);
        Assert.Equal("[57:13]", chunks.Lists[57][^1]);
        Assert.Equal("NAMECHNK.DAT", chunks.Name);
    }

    [Theory]
    [InlineData("a trailing byte")]
    [InlineData("a size short of its strings")]
    [InlineData("a size past the end")]
    [InlineData("an empty string")]
    [InlineData("a percent sign")]
    [InlineData("a control character")]
    [InlineData("57 lists")]
    [InlineData("an empty list")]
    public void Parse_MalformedFile_IsRefused(string fault)
    {
        var bytes = Corrupt(fault);

        var error = Assert.Throws<InvalidDataException>(() => ArenaNameChunks.Parse(bytes, "NAMECHNK.DAT"));

        Assert.Contains("NAMECHNK.DAT", error.Message, StringComparison.Ordinal);
    }

    /// <summary>The synthetic file with one fault (the first list's first string is "[0:0]" at byte 3).</summary>
    private static byte[] Corrupt(string fault)
    {
        var bytes = ArenaSyntheticNames.CreateChunkFile();
        switch (fault)
        {
            case "a trailing byte":
                return [.. bytes, 0x41];
            case "a size short of its strings":
                bytes[0]--;
                return bytes;
            case "a size past the end":
                bytes[1] = 0xFF;
                return bytes;
            case "an empty string":
                bytes[3] = 0;
                return bytes;
            case "a percent sign":
                bytes[4] = (byte)'%';
                return bytes;
            case "a control character":
                bytes[4] = 0x09;
                return bytes;
            case "57 lists":
                return ArenaSyntheticNames.CreateChunkFile([.. ArenaSyntheticNames.ListCounts.Take(57)]);
            default:
                bytes[2] = 0;
                return bytes;
        }
    }
}
