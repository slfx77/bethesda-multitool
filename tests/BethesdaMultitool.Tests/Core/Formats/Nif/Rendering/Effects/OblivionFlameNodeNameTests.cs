using System.Text.RegularExpressions;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Effects;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Effects;

/// <summary>
///     The FlameNode names Oblivion.exe 1.2.0416's walkers test (0x004E2712..0x004E276E, 0x004E27AB, 0x004E2875; design
///     OB-FIRE2 A-1, design review DR-01). Each test scores a near miss.
/// </summary>
public sealed class OblivionFlameNodeNameTests
{
    [Theory]
    [InlineData("FlameNode0", true)]
    [InlineData("FLAMENODE1", true)]
    [InlineData("flamenode2", true)]
    [InlineData("FlameNode0@#3", true)]
    [InlineData("FlameNode0\t", true)]
    [InlineData("FlameNode01", true)]
    [InlineData("FlameNode", true)] // the prefix alone passes; character 9 then names no form
    [InlineData("FlameNod1", false)]
    [InlineData("XFlameNode1", false)]
    [InlineData("Flame Node1", false)]
    [InlineData(null, false)]
    public void PrefixIsNineCharactersCaseInsensitive(string? name, bool expected)
    {
        Assert.Equal(expected, OblivionFlameNodeName.IsFlameNode(name));
    }

    // Near miss: an exact "FlameNode<d>" compare rejects @#3, the tab and 01 (72 of the 202 retail FlameNodes).
    [Fact]
    public void ExactCompare_RejectsNamesThePrefixAccepts()
    {
        string[] names = ["FlameNode0@#3", "FlameNode0\t", "FlameNode01"];

        Assert.All(names, static name => Assert.True(OblivionFlameNodeName.IsFlameNode(name)));
        Assert.All(names, static name => Assert.False(Regex.IsMatch(name, "^FlameNode[0-9]$")));
    }

    // DR-01: tolower(c) - 0x39 maps 'a' to 0x28 and 'l' to 0x33 (no record), 'm' to 0x34 (XMarkerHeading), 't' to
    // 0x3B (XMarker); digits c - 0x12.
    [Theory]
    [InlineData("FlameNode0", 0x1Eu)]
    [InlineData("FlameNode9", 0x27u)]
    [InlineData("FlameNodea", 0x28u)]
    [InlineData("FlameNodeK", 0x32u)]
    [InlineData("FlameNodel", 0x33u)]
    [InlineData("FlameNodem", 0x34u)]
    [InlineData("FlameNodet", 0x3Bu)]
    [InlineData("FlameNodez", 0x41u)]
    [InlineData("FlameNodeZ", 0x41u)]
    [InlineData("FlameNode07", 0x1Eu)] // only character 9 is read
    public void CharacterNineMapsDigitsAndLetters(string name, uint expected)
    {
        Assert.Equal(expected, OblivionFlameNodeName.FormIdOf(name));
    }

    [Theory]
    [InlineData("FlameNode")]
    [InlineData("FlameNode_")]
    [InlineData("FlameNode@")]
    [InlineData("FlameNodeé")]
    public void CharacterNineOtherwiseNamesNoForm(string name)
    {
        Assert.Null(OblivionFlameNodeName.FormIdOf(name));
    }

    // Near miss: parsing the whole number turns forgeopen01's FlameNode07 (0x1E, FireCandleFlame) into 0x25.
    [Fact]
    public void ParsingTheNumber_NamesAnotherFlame()
    {
        var parsed = (uint)(int.Parse("07", System.Globalization.CultureInfo.InvariantCulture) + 0x1E);

        Assert.Equal(0x25u, parsed);
        Assert.Equal(0x1Eu, OblivionFlameNodeName.FormIdOf("FlameNode07"));
        // The verifier's slip (DR-01): tolower(c) - 0x38 would give 'l' 0x34, and 'a' 0x29, off the built-in table.
        Assert.NotEqual((uint)('l' - 0x38), OblivionFlameNodeName.FormIdOf("FlameNodel"));
    }

    [Theory]
    [InlineData("FlameCap", true)]
    [InlineData("FLAMECAP", true)]
    [InlineData("flamecap", true)]
    [InlineData("FlameCap1", false)]
    [InlineData("Flame Cap", false)]
    public void FlameCapIsACaseInsensitiveEquality(string name, bool expected)
    {
        Assert.Equal(expected, OblivionFlameNodeName.IsFlameCap(name));
    }

    // Near miss: a case-insensitive BASE compare would also detach "Base01".
    [Theory]
    [InlineData("BASE01", true)]
    [InlineData("BASE", true)]
    [InlineData("Base01", false)]
    [InlineData("base01", false)]
    [InlineData("XBASE", false)]
    public void BaseChildIsACaseSensitivePrefix(string name, bool expected)
    {
        Assert.Equal(expected, OblivionFlameNodeName.IsBaseChild(name));
        Assert.True(name.StartsWith("BASE", StringComparison.OrdinalIgnoreCase) || !expected);
    }
}
