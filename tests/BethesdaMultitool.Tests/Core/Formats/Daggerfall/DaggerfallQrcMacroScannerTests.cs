using System.Text;
using BethesdaMultitool.Core.Formats.Daggerfall;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Daggerfall;

/// <summary>
///     The QRC macro scanner, every form the verifier counted in retail text: _x_, __x_, ___x_, ____x_, =x_, ==x_ and the
///     backtick form (absent from retail), plus the literal "_ _" of A0C00Y06 message 1011.
/// </summary>
public class DaggerfallQrcMacroScannerTests
{
    private static IReadOnlyList<DaggerfallQrcMacro> Scan(string text)
    {
        return DaggerfallQrcMacroScanner.Scan(Encoding.Latin1.GetBytes(text));
    }

    [Fact]
    public void Scan_UnderscoreRunsAdd0x10_EqualsRunsAdd1()
    {
        var macros = Scan("A _magicitem_ for __qgiver_ in ___city_ of ____realm_, =qgiver_ and ==qgiver_.");

        Assert.Equal(["magicitem", "qgiver", "city", "realm", "qgiver", "qgiver"], macros.Select(m => m.Name));
        Assert.Equal([0x00, 0x10, 0x20, 0x30, 0x01, 0x02], macros.Select(m => m.Mode));
        Assert.Equal([1, 2, 3, 4, 1, 2], macros.Select(m => m.RunLength));
        Assert.Equal(["_x_", "__x_", "___x_", "____x_", "=x_", "==x_"], macros.Select(m => m.Form));
        Assert.Equal([(byte)'_', (byte)'_', (byte)'_', (byte)'_', (byte)'=', (byte)'='], macros.Select(m => m.Opener));
        Assert.All(macros, m => Assert.True(m.IsTerminated));
        Assert.Equal(2, macros[0].Offset);
        Assert.Equal(DaggerfallQbnSymbolHash.Compute("qgiver"), macros[4].Hash);
    }

    [Fact]
    public void Scan_TheLiteralUnderscoreSpaceUnderscore_IsOneMacroNamedASpace()
    {
        // A0C00Y06 message 1011's only miss: '_' opens, the name runs to the next '_' and is the single byte ' '.
        var macro = Assert.Single(Scan("I _ _ am here."));

        Assert.Equal(" ", macro.Name);
        Assert.Equal((1, 0, 2), (macro.RunLength, macro.Mode, macro.Offset));
        Assert.Equal(0x20u, macro.Hash);

        // The near miss: two adjacent underscores are a run (mode 0x10), not an empty name.
        var run = Assert.Single(Scan("I __ am_ here."));
        Assert.Equal((2, 0x10, " am"), (run.RunLength, run.Mode, run.Name));
    }

    [Fact]
    public void Scan_BacktickTakesASecondName()
    {
        var macro = Assert.Single(Scan("_first`second_ rest"));

        Assert.Equal(("first", "second", "_x`y_"), (macro.Name, macro.SecondName, macro.Form));
        Assert.Equal(DaggerfallQbnSymbolHash.Compute("second"), macro.SecondHash);
        Assert.Null(Assert.Single(Scan("_first_")).SecondHash);
    }

    [Fact]
    public void Scan_StopsAtAnUnterminatedName_AndTreatsPercentAsText()
    {
        var unterminated = Assert.Single(Scan("text _dangling"));
        Assert.False(unterminated.IsTerminated);
        Assert.Equal("dangling", unterminated.Name);
        Assert.False(Assert.Single(Scan("_a`b")).IsTerminated);

        // % codes are not emulated: the '_' after "%n" still opens a macro here.
        Assert.Equal(["x"], Scan("%n_x_").Select(m => m.Name));
        Assert.Empty(Scan("no macros at all"));
    }
}
