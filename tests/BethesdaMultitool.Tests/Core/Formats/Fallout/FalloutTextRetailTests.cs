using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Fallout;
using BethesdaMultitool.Core.Formats.Fallout.Scripts;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Fallout;

/// <summary>
///     Opt-in (<c>RUN_BUCKET_B=1</c>): the Fallout builds' message text read as the games' font draws it (FalloutText).
///     Every pin was measured with a read-only Python reading of the installs with its own DAT readers and its own
///     reading of FONT1.AAF, never through this C# (TestOutput/matrix-plan-20261116/F12-TEXT-GLYPHS/measure/g8_pins.py,
///     its output g8_pins.out.txt): a mismatch on the first run is a pin to re-measure (and say so), never a test to
///     loosen. The texts and counts stand on the builds of Sample/Builds; the installed Steam games
///     (RealAssetPaths.Classics, MODDED: their rule is structure, never content) carry only the structure check.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class FalloutTextRetailTests
{
    private const string Fallout1Cd = @"Builds\Fallout (1997-9-30, PC - Final)";
    private const string Fallout1Steam = @"Builds\Fallout (2023-6-13, Steam - Final)";
    private const string Fallout2Cd = @"Builds\Fallout 2 (1998-10-22, PC - Final)";
    private const string Fallout2Steam = @"Builds\Fallout 2 (2022-7-1, Steam - Final)";
    private const string NcProsti = @"TEXT\ENGLISH\DIALOG\NCPROSTI.MSG";

    /// <summary>
    ///     The look of build 74 (Assets, the Fallout 2 CD's ncProsti.msg) showed these rows broken over two lines in
    ///     mid-sentence, where each stores 0x85 (g8: one copy of each number; the ellipsis at UTF-16 index 9, 5, 5, 21,
    ///     22). Read through the rows the Assets table and classic text show (FalloutMessageLine). Near miss: Latin-1
    ///     gives U+0085 NEXT LINE in each, which none of these equals. The installed game (modded) is not pinned here.
    /// </summary>
    [Theory]
    [InlineData("fallout2-cd")]
    [InlineData("fallout2-steam")]
    public void NcprostisRowsKeepTheirEllipses(string build)
    {
        var (game, root) = Locate(build);
        using var install = FalloutScriptInstall.Open(game, root);
        var bytes = install.Read(NcProsti);
        Assert.NotNull(bytes);

        var rows = FalloutMessageLine.Of(FalloutMessageFile.ReadEntries(bytes));

        Assert.Equal(
            "You see a\u2026lady of the evening. Her tattered clothes are draped seductively around her body.",
            Text(rows, "150"));
        Assert.Equal("Oh my\u2026it's him. .", Text(rows, "175"));
        Assert.Equal("Oh my\u2026it's her.", Text(rows, "181"));
        Assert.Equal(", you big hunk o' man\u2026what have you been up to?", Text(rows, "2865"));
        Assert.Equal(", you little temptress\u2026what have you been up to?", Text(rows, "2873"));
    }

    /// <summary>
    ///     Every text of every message file classic text and the records read (FalloutTextDump): the ellipses and the
    ///     apostrophes the font draws for 0x85 and 0x92, counted (g8: "texts hold U+2026", "U+2026 in all", "U+2019"),
    ///     no C0 or C1 control character but TAB, CR and LF, and no byte left unsettled. Near misses: the old Latin-1
    ///     read gives neither character and a control character in 227 Fallout and 4,860 Fallout 2 texts (g8, "OLD");
    ///     its trim alone cut the ellipsis off 42 and 916 texts (g5).
    /// </summary>
    [Theory]
    [InlineData("fallout1-cd", 86, 106, 202)]
    [InlineData("fallout1-steam", 86, 106, 202)]
    [InlineData("fallout2-cd", 2_350, 3_003, 5_083)]
    [InlineData("fallout2-steam", 2_350, 3_003, 5_083)]
    public void EveryMessageTextReadsAsTheFontDrawsIt(string build, int withEllipsis, int ellipses, int apostrophes)
    {
        var (game, root) = Locate(build);
        using var install = FalloutScriptInstall.Open(game, root);

        var texts = Texts(install);

        Assert.Equal(withEllipsis, texts.Count(static text => text.Contains('\u2026', StringComparison.Ordinal)));
        Assert.Equal(ellipses, texts.Sum(static text => text.Count(static c => c == '\u2026')));
        Assert.Equal(apostrophes, texts.Sum(static text => text.Count(static c => c == '\u2019')));
        Assert.DoesNotContain(texts, HasControl);
        Assert.DoesNotContain(texts, static text => text.Contains(FalloutText.EscapePrefix, StringComparison.Ordinal));
    }

    /// <summary>
    ///     The installed Steam games (modded): structure only. Every message file reads, and no text holds a C0 or C1
    ///     control character but TAB, CR and LF.
    /// </summary>
    [Theory]
    [InlineData(BethesdaGame.Fallout1)]
    [InlineData(BethesdaGame.Fallout2)]
    public void NoTextOfAnInstalledGameHoldsAControlCharacter(BethesdaGame installed)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var directory = installed == BethesdaGame.Fallout1
            ? RealAssetPaths.Classics.Fallout1()
            : RealAssetPaths.Classics.Fallout2();
        Assert.SkipWhen(directory is null, RealAssetPaths.SkipMessage(installed.ToString()));
        Assert.True(FalloutScriptInstall.TryLocate(directory, out var game, out var root), directory);
        Assert.Equal(installed, game);
        using var install = FalloutScriptInstall.Open(game, root);

        var texts = Texts(install);

        Assert.NotEmpty(texts);
        Assert.DoesNotContain(texts, HasControl);
    }

    private static List<string> Texts(FalloutScriptInstall install)
    {
        var files = FalloutTextDump.Files(install, TestContext.Current.CancellationToken).ToList();
        Assert.All(files, static file => Assert.NotNull(file.Lines));
        return [.. files.SelectMany(static file => file.Lines!).Select(static line => line.Text)];
    }

    private static string Text(IReadOnlyList<FalloutMessageLine> rows, string number)
    {
        return Assert.Single(rows, row => row.Number == number).Text;
    }

    private static bool HasControl(string text)
    {
        return text.Any(static c => char.IsControl(c) && c is not '\t' and not '\r' and not '\n');
    }

    private static (BethesdaGame Game, string Root) Locate(string build)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var directory = build switch
        {
            "fallout1-cd" => RealAssetPaths.SampleDirectory(Fallout1Cd),
            "fallout1-steam" => RealAssetPaths.SampleDirectory(Fallout1Steam),
            "fallout2-cd" => RealAssetPaths.SampleDirectory(Fallout2Cd),
            "fallout2-steam" => RealAssetPaths.SampleDirectory(Fallout2Steam),
            _ => throw new ArgumentOutOfRangeException(nameof(build), build, null)
        };
        Assert.SkipWhen(directory is null, RealAssetPaths.SkipMessage(build));
        Assert.True(FalloutScriptInstall.TryLocate(directory, out var game, out var root), directory);
        return (game, root);
    }
}
