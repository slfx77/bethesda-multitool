using System.Globalization;
using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Localization;
using Slfx77.Multitool.Core.Localization;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Arena;

/// <summary>
///     TEMPLATE.DAT's % codes matched as ACD.EXE v1.07's expander matches them (2DA2:00EC to 2DA2:0178) and named by
///     the routine each reaches. The expected routines and spans are the program's, worked by hand from its matcher
///     and lists: a lookup by the whole code would give %ta no routine and %cn2 none.
/// </summary>
public sealed class ArenaTemplateCodesTests
{
    private static readonly IStringCatalog English = ApplicationStrings.Create(CultureInfo.GetCultureInfo("en-US"));

    /// <summary>
    ///     The text after a '%', the routine the matcher calls and how many characters after the '%' the expander
    ///     replaces. A letter alone takes the list's first entry; 'z' ends a code; with no third letter the first entry
    ///     whose second letter matches is taken (%ta is "tan"'s); a third letter that does not match moves on (%nhd
    ///     passes "h." for "hd"); a fourth letter is never read; the routine 103C writes no text and keeps the last
    ///     letter of a named entry, while the last entry takes a whole unknown run.
    /// </summary>
    [Theory]
    [InlineData("t ", 0x0D47, 1)]
    [InlineData("tz", 0x0D47, 1)]
    [InlineData("ta ", 0x0D68, 2)]
    [InlineData("tan", 0x0D68, 3)]
    [InlineData("tanx", 0x0D68, 3)]
    [InlineData("tex", 0x103C, 3)]
    [InlineData("nh.", 0x08D1, 2)]
    [InlineData("nhd", 0x08EE, 3)]
    [InlineData("nc", 0x0866, 2)]
    [InlineData("ncl", 0x088D, 3)]
    [InlineData("cn2", 0x02F1, 2)]
    [InlineData("g2", 0x06DA, 1)]
    [InlineData("s ", 0x103C, 0)]
    [InlineData("bz ", 0x103C, 0)]
    [InlineData("bxz.", 0x103C, 3)]
    public void Match_FollowsTheProgramsMatcher(string text, int routine, int replaced)
    {
        var match = ArenaTemplateCodes.Match(text);

        Assert.Equal((routine, replaced), ((int)match.Routine, match.Replaced));
    }

    /// <summary>
    ///     A code's label: its routine's, a digit's (%cn2, %g2, %g3) or, in the repair talk the game fills itself, the
    ///     printf field's. The same code in the entry before or after the repair entries keeps its routine's label.
    /// </summary>
    [Theory]
    [InlineData("%cn", null, "the current city's name (outside a city, the province's)")]
    [InlineData("%cn2", null, "the nearest place of the same kind")]
    [InlineData("%g", null, "he, she or it, for the person last named")]
    [InlineData("%g2", null, "him, her or it, for the person last named")]
    [InlineData("%g3", null, "his, her or its, for the person last named")]
    [InlineData("%ta", null, "the quest dungeon's name")]
    [InlineData("%ti", null, "the days the quest allows")]
    [InlineData("%oap", null, "the price of what the informant knows")]
    [InlineData("%t", 1423, "the ruler's title")]
    [InlineData("%t", 1424, "the days the repair takes")]
    [InlineData("%a", 1425, "the repair's cost in gold")]
    [InlineData("%i", 1426, "the item's name")]
    [InlineData("%a", 1427, "the quest's reward in gold")]
    [InlineData("%s", 1419, "the item's name")]
    [InlineData("%u", 1420, "the days until the repair is done")]
    [InlineData("%u", 1421, "the hours until the repair is done")]
    [InlineData("%s", 1418, "nothing: the game writes no text for it")]
    [InlineData("%Cn", null, "not read: the game reads codes that start with a to z")]
    public void MeaningKey_NamesWhatTheCodeStandsFor(string code, int? entry, string expected)
    {
        Assert.Equal(expected, English.GetString(ArenaTemplateCodes.MeaningKey(code, entry)));
    }

    /// <summary>Every label has its English text, and every routine the lists name has a label.</summary>
    [Fact]
    public void EveryLabelHasItsText()
    {
        var keys = ArenaTemplateCodes.MeaningKeys().ToList();

        Assert.Equal(84, keys.Count);
        Assert.All(keys, key => Assert.NotEqual(key, English.GetString(key)));
        var named = Enumerable.Range('a', 26).SelectMany(letter => ArenaTemplateCodes.StoredList((char)letter))
            .Select(entry => entry.Routine).ToHashSet();
        Assert.Equal(named.Order(), ArenaTemplateCodes.Routines.Order());
    }

    /// <summary>The 26 lists hold 124 entries, each list its letter alone first and the last entry last.</summary>
    [Fact]
    public void StoredLists_AreShapedAsTheProgramStoresThem()
    {
        var lists = Enumerable.Range('a', 26).Select(letter => ArenaTemplateCodes.StoredList((char)letter)).ToList();

        Assert.Equal(124, lists.Sum(list => list.Count));
        Assert.All(lists, list => Assert.Equal(('.', '.'), (list[0].Second, list[0].Third)));
        Assert.All(lists, list => Assert.Equal(('~', '~', ArenaTemplateCodes.NoTextRoutine),
            (list[^1].Second, list[^1].Third, list[^1].Routine)));
        Assert.Throws<ArgumentOutOfRangeException>(() => ArenaTemplateCodes.StoredList('A'));
    }
}
