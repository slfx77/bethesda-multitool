using System.Globalization;
using BethesdaMultitool.Core.Ui;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Ui;

/// <summary>
///     STORY-OB (DIALOGUE-STORY-ORDER B.2): the Details line's English ordinals, and which cultures have the rule.
/// </summary>
public sealed class OrdinalsTests
{
    /// <summary>English suffixes, 11 to 13 included. Near miss: "11st", "12nd", "13rd", "112nd".</summary>
    [Theory]
    [InlineData(1, "1st")]
    [InlineData(2, "2nd")]
    [InlineData(3, "3rd")]
    [InlineData(4, "4th")]
    [InlineData(10, "10th")]
    [InlineData(11, "11th")]
    [InlineData(12, "12th")]
    [InlineData(13, "13th")]
    [InlineData(21, "21st")]
    [InlineData(22, "22nd")]
    [InlineData(23, "23rd")]
    [InlineData(101, "101st")]
    [InlineData(111, "111th")]
    [InlineData(112, "112th")]
    [InlineData(3743, "3743rd")]
    public void English_ordinals(int number, string expected)
    {
        Assert.Equal(expected, Ordinals.En(number));
    }

    /// <summary>
    ///     English cultures have the rule; another culture does not (the plain number). Near miss: "de" too.
    /// </summary>
    [Theory]
    [InlineData("en-US", true)]
    [InlineData("en-GB", true)]
    [InlineData("de-DE", false)]
    [InlineData("fr-FR", false)]
    public void Only_english_has_the_rule(string culture, bool expected)
    {
        Assert.Equal(expected, Ordinals.HasRule(CultureInfo.GetCultureInfo(culture)));
    }
}
