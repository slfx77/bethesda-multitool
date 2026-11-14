using System.Globalization;
using BethesdaMultitool.Core.WorldData.Detail;
using Xunit;

namespace BethesdaMultitool.Tests.Core.WorldData.Detail;

/// <summary>
///     T32 (design PERF-P3B 4.1, 7.1): the words of a View row value, the one source of the words the store writes in
///     <c>workflows.json</c> and the receipt prints. Every expected value is a literal written from the design, never
///     read back from the code under test: the words are a stored format, so a rename must fail here (the store's own
///     literals are pinned by <see cref="ViewerDetailSettingsStoreTests" />, unchanged).
/// </summary>
public sealed class DetailValueWordsTests
{
    /// <summary>
    ///     Each word kind is its lower-case word: Low "low", Best "best", Game "game", Never "never", through Text and
    ///     KindWord alike. Near misses: the member's name ("Low", "GameBest"), a capitalized word, and
    ///     Text and KindWord out of step.
    /// </summary>
    [Fact]
    public void Text_WritesTheStoredWords()
    {
        Assert.Equal("low", DetailValueWords.Text(DetailValue.Low));
        Assert.Equal("best", DetailValueWords.Text(DetailValue.Best));
        Assert.Equal("game", DetailValueWords.Text(DetailValue.Game));
        Assert.Equal("never", DetailValueWords.Text(DetailValue.Never));

        Assert.Equal("low", DetailValueWords.KindWord(DetailValueKind.GameLow));
        Assert.Equal("best", DetailValueWords.KindWord(DetailValueKind.GameBest));
        Assert.Equal("game", DetailValueWords.KindWord(DetailValueKind.Game));
        Assert.Equal("never", DetailValueWords.KindWord(DetailValueKind.Never));
    }

    /// <summary>
    ///     A number is its cells with up to two decimals: 40 cells is "40", 39.0625 cells (held as 39.06 by
    ///     <see cref="DetailValue.Of" />) is "39.06", 22.5 cells is "22.5". Near misses: "40.00" (a fixed two-decimal
    ///     format), "39.0625" (the unrounded input), "39.07", and units in place of the cells.
    /// </summary>
    [Fact]
    public void Text_WritesCellsWithUpToTwoDecimals()
    {
        Assert.Equal("40", DetailValueWords.Text(DetailValue.Of(40f)));
        Assert.Equal("39.06", DetailValueWords.Text(DetailValue.Of(39.0625f)));
        Assert.Equal("22.5", DetailValueWords.Text(DetailValue.Of(22.5f)));
        Assert.Equal("40", DetailValueWords.Cells(40f));
    }

    /// <summary>
    ///     The cells are written in the invariant culture whatever the thread's culture: under de-DE, 22.5 cells is
    ///     still "22.5" through Cells and Text (the culture is restored afterwards). Near miss: "22,5", the current
    ///     culture's decimal comma, which a stored file read back in another culture would refuse.
    /// </summary>
    [Fact]
    public void Cells_IgnoreTheThreadCulture()
    {
        var previous = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
        try
        {
            Assert.Equal("22.5", DetailValueWords.Cells(22.5f));
            Assert.Equal("22.5", DetailValueWords.Text(DetailValue.Of(22.5f)));
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    /// <summary>
    ///     A value or a kind with no word is refused, never written: Text of <c>default(DetailValue)</c> (Unset), and
    ///     KindWord of Number and of Unset. Near misses: an Unset written as "" or "unset" (a missed initializer would
    ///     then be stored), and a Number written as its kind's name.
    /// </summary>
    [Fact]
    public void ValuesWithoutAWord_AreRefused()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => DetailValueWords.Text(default));
        Assert.Throws<ArgumentOutOfRangeException>(() => DetailValueWords.KindWord(DetailValueKind.Number));
        Assert.Throws<ArgumentOutOfRangeException>(() => DetailValueWords.KindWord(DetailValueKind.Unset));
    }
}
