using BethesdaMultitool.Core.Formats.Arena;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Arena;

/// <summary>
///     The raised-platform words as ACD.EXE loads them (investigator and verifier, 2026-10-09;
///     docs/formats/arena-texture-directions-20261009.md section 3), pinned against the verifier's own emulated platforms:
///     city h 2 t 7 spans 32..82, wilderness h 2 t 7 24..66, an interior with box scale 333 h 2 t 7 32..97. The reference's
///     rule (cities on words 40 + t, the wilderness a fixed 32 x 192 / 256, box scale on interior thicknesses only) gives
///     32..88, 32..56 and 25..90 there.
/// </summary>
public sealed class ArenaRaisedPlatformTableTests
{
    /// <summary>The verifier's three platforms, bottom and thickness, from the retail words.</summary>
    [Theory]
    [InlineData(ArenaMapKind.City, null, 32, 50)]
    [InlineData(ArenaMapKind.Wilderness, null, 24, 42)]
    [InlineData(ArenaMapKind.Interior, 333, 32, 65)]
    internal void Platforms_SpanWhatTheGameDraws(ArenaMapKind kind, int? boxScale, int bottom, int thickness)
    {
        var table = ArenaRaisedPlatformTable.Retail;

        Assert.Equal(bottom, table.Height(kind, 2, boxScale));
        Assert.Equal(thickness, table.Thickness(kind, 7, boxScale));
    }

    /// <summary>
    ///     A city takes the interior thickness row (t 3: 25, where the reference's city row gave 24); a box scale below 32
    ///     changes nothing and 32 or more scales heights and thicknesses alike, truncated (87 x 32 / 256 = 10.875 gives 10);
    ///     the wilderness scales by 192 first, then by the box scale (112 x 192 / 256 = 84, x 128 / 256 = 42).
    /// </summary>
    [Fact]
    public void Words_AreIndexedAndScaledAsTheGameLoadsThem()
    {
        var table = ArenaRaisedPlatformTable.Retail;

        Assert.Equal(25, table.Thickness(ArenaMapKind.City, 3, null));
        Assert.Equal(87, table.Height(ArenaMapKind.Interior, 7, 31));
        Assert.Equal(10, table.Height(ArenaMapKind.Interior, 7, 32));
        Assert.Equal(12, table.Thickness(ArenaMapKind.Interior, 15, 32));
        Assert.Equal(84, table.Height(ArenaMapKind.Wilderness, 7, null));
        Assert.Equal(42, table.Height(ArenaMapKind.Wilderness, 7, 128));
        Assert.Equal(90, table.Thickness(ArenaMapKind.Wilderness, 15, null));
        Assert.Equal(400, table.Height(ArenaMapKind.City, 7, null));
    }
}
