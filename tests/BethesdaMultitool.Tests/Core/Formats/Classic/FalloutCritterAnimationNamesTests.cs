using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Fallout;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Classic;

/// <summary>
///     The critter animation labels: the documented name with the game's own file letters, the r series named after
///     the b series it ends, a code with no documented name shown by number, and weapon codes by number and letter.
/// </summary>
public sealed class FalloutCritterAnimationNamesTests
{
    [Theory]
    [InlineData(0x00, "Stand (aa)")]
    [InlineData(0x01, "Walk (ab)")]
    [InlineData(0x14, "Fall back (ba)")]
    [InlineData(0x31, "Fall front, final picture (rb)")]
    [InlineData(0x40, "Called shot picture (na)")]
    public void LabelsCarryTheGamesFileLetters(int animation, string expected)
    {
        Assert.True(FalloutArtId.TryGetCodeLetters(animation, 0, out var first, out var second));
        Assert.Equal(expected, FalloutCritterAnimationNames.Label(animation, first, second));
    }

    [Fact]
    public void ACodeWithoutADocumentedNameShowsItsNumber()
    {
        Assert.Null(FalloutCritterAnimationNames.Name(0x41));
        Assert.Equal("Animation 0x41 (rr)", FalloutCritterAnimationNames.Label(0x41, 'r', 'r'));
    }

    [Theory]
    [InlineData(0, "Unarmed")]
    [InlineData(1, "Weapon code 1 (d)")]
    [InlineData(10, "Weapon code 10 (m)")]
    public void WeaponCodesShowTheirFileLetter(int weapon, string expected) =>
        Assert.Equal(expected, FalloutCritterAnimationNames.Weapon(weapon));

    [Fact]
    public void RefusesAWeaponCodeTheGameNamesNoFileFor() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => FalloutCritterAnimationNames.Weapon(11));
}
