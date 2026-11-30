using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Ui;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Ui;

/// <summary>The classic actor list's search and count line, in the plugin games' words.</summary>
public sealed class ClassicActorListPolicyTests
{
    private static readonly int[] Rats = [0, 2];

    private static readonly int[] Everyone = [0, 1, 2];

    private static readonly ClassicActorList List = new("Daggerfall",
    [
        Actor("Rat"),
        Actor("Imp"),
        Actor("Giant RAT")
    ]);

    [Fact]
    public void SearchMatchesNamesIgnoringCaseAndABlankTextShowsEveryone()
    {
        Assert.Equal(Rats, ClassicActorListPolicy.Filter(List, " rat "));
        Assert.Equal(Everyone, ClassicActorListPolicy.Filter(List, "  "));
        Assert.Equal(Everyone, ClassicActorListPolicy.Filter(List, null));
        Assert.Empty(ClassicActorListPolicy.Filter(List, "dragon"));
    }

    [Theory]
    [InlineData(1, 1, "1 actor")]
    [InlineData(40, 40, "40 actors")]
    [InlineData(12, 40, "12 actors (of 40)")]
    [InlineData(1, 1234, "1 actor (of 1,234)")]
    public void CountLine(int shown, int total, string expected) =>
        Assert.Equal(expected, ClassicActorListPolicy.CountText(shown, total));

    [Fact]
    public void RefusesMoreShownThanThereAre() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => ClassicActorListPolicy.CountText(2, 1));

    private static ClassicActor Actor(string name) => new(0, name, string.Empty, "Creature", []);
}
