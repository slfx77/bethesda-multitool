using BethesdaMultitool.Core.Formats.Daggerfall;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Daggerfall;

/// <summary>
///     A location's exterior layout as FALL.EXE lays it out (RE-30), over locations the MAPS.BSA parser reads from the
///     parser tests' own fixture (<see cref="DaggerfallMapsFixture" />), pinned against values worked out by hand: the grid
///     is the record header's bytes 103 x 104 (not the exterior data's +40/+41), slot = row x width + column with row 0
///     south, a block's origin is (X + 4,096 column, Z + 4,096 (row + 1)), and the automap cell row is height - 1 - row.
/// </summary>
public sealed class DaggerfallExteriorLayoutTests
{
    /// <summary>The six names of the 3 x 2 grid, in slot order.</summary>
    private static readonly string[] GridNames =
        ["TVRNAA00.RMB", "GENRAA01.RMB", "RESIBA02.RMB", "WEAPAL03.RMB", "TEMPAAD4.RMB", "WALLAA15.RMB"];

    /// <summary>
    ///     The parser exposes what the layout reads: the header's grid bytes 103 and 104 (3 x 2) and byte 105 (4) apart from
    ///     the exterior data's own 1 x 1, and the exterior byte +46 ('B').
    /// </summary>
    [Fact]
    public void Parser_ExposesTheHeaderGridAndTheLetter()
    {
        var location = Parse(Grid(3, 2));

        Assert.Equal(3, location.GridWidth);
        Assert.Equal(2, location.GridHeight);
        Assert.Equal(4, location.HeaderByte105);
        Assert.Equal((byte)'B', location.ExteriorLetter);
        Assert.Equal(1, location.BlocksWide);
        Assert.Equal(1, location.BlocksHigh);
        Assert.Equal(2, location.BlockIndices.Span[2]);
    }

    /// <summary>
    ///     A 3 x 2 grid lists six slots, row 0 first: slot 5 is column 2, row 1; the names follow the rule (slot 2 takes the
    ///     letter B through its bit-4 character, slot 4 is a temple); the origin is the header's X and Z; block (2, 1) starts
    ///     at (X + 8,192, Z + 8,192), block (0, 0) at (X, Z + 4,096); row 0 composes into the bottom automap cell row 1. A
    ///     rival reading the exterior data's 1 x 1 would list one slot; one placing Z0 at the near edge would give Z + 4,096
    ///     for block (2, 1).
    /// </summary>
    [Fact]
    public void Layout_UsesTheHeaderGrid_RowZeroSouth()
    {
        var location = Parse(Grid(3, 2));

        var layout = DaggerfallExteriorLayout.Create(location, new DaggerfallRmbBlockDirectory(GridNames));

        Assert.Null(layout.EmptyReason);
        Assert.Equal(3, layout.Width);
        Assert.Equal(2, layout.Height);
        Assert.Equal(GridNames, layout.Slots.Select(static slot => slot.Name));
        Assert.Equal(GridNames, layout.Slots.Select(static slot => slot.EntryName));
        Assert.Equal(6, layout.ResolvedCount);
        Assert.Equal(6, layout.DistinctEntries);
        var last = layout.SlotAt(2, 1);
        Assert.Equal(5, last.Slot);
        Assert.Equal((2, 1), (last.Column, last.Row));
        Assert.Equal((0, 1), (layout.Slots[3].Column, layout.Slots[3].Row));
        Assert.Equal(location.WorldX, layout.OriginX);
        Assert.Equal(location.WorldY, layout.OriginZ);
        Assert.Equal(1280 * 256, layout.OriginX);
        Assert.Equal(2560 * 256, layout.OriginZ);
        Assert.Equal((1280L * 256 + 8192, 2560L * 256 + 8192), layout.BlockOrigin(2, 1));
        Assert.Equal((1280L * 256, 2560L * 256 + 4096), layout.BlockOrigin(0, 0));
        Assert.Equal(1, layout.AutomapCellRow(0));
        Assert.Equal(0, layout.AutomapCellRow(1));
        Assert.Equal((byte)'B', layout.Letter);
    }

    /// <summary>
    ///     Resolution goes through the directory: a name it lacks stays unresolved with the reason; without a directory every
    ///     slot carries the caller's reason; a bit-4 slot whose letter byte is not printable names nothing.
    /// </summary>
    [Fact]
    public void Layout_SaysWhyASlotDoesNotResolve()
    {
        var location = Parse(Grid(3, 2));

        var partial = DaggerfallExteriorLayout.Create(location, new DaggerfallRmbBlockDirectory(GridNames.Take(5)));
        var none = DaggerfallExteriorLayout.Create(location, null, "the install holds no BLOCKS.BSA");

        Assert.Equal(5, partial.ResolvedCount);
        Assert.False(partial.Slots[5].IsResolved);
        Assert.Equal("WALLAA15.RMB", partial.Slots[5].Name);
        Assert.StartsWith("BLOCKS.BSA holds no entry whose first 8 characters are WALLAA15", partial.Slots[5].Reason,
            StringComparison.Ordinal);
        Assert.All(none.Slots, static slot => Assert.Equal("the install holds no BLOCKS.BSA", slot.Reason));
        Assert.Equal(0, none.ResolvedCount);

        var unprintable = Parse(new DaggerfallMapsFixture.Exterior(1, 1, 0,
            [new DaggerfallMapsFixture.ExteriorSlot(2, 7, 0x1F)]));
        var refused = Assert.Single(DaggerfallExteriorLayout.Create(unprintable, null).Slots);
        Assert.Null(refused.Name);
        Assert.Contains("not a printable character", refused.Reason, StringComparison.Ordinal);
    }

    /// <summary>
    ///     A header width of 0 (the two retail taverns') loads no block although the exterior data says 1 x 1; a grid past the
    ///     64-slot tables is refused too.
    /// </summary>
    [Fact]
    public void Layout_EmptyOrOversizedGrid_LoadsNothing()
    {
        var tavern = Parse(new DaggerfallMapsFixture.Exterior(0, 1, (byte)'I',
            [new DaggerfallMapsFixture.ExteriorSlot(0, 0, 0x2F)]));
        var oversized = Parse(new DaggerfallMapsFixture.Exterior(9, 8, (byte)'A', []));

        var empty = DaggerfallExteriorLayout.Create(tavern, new DaggerfallRmbBlockDirectory(["TVRNAL00.RMB"]));
        var large = DaggerfallExteriorLayout.Create(oversized, null);

        Assert.Empty(empty.Slots);
        Assert.Equal(0, empty.Width);
        Assert.StartsWith("the record header gives a 0 x 1 block grid", empty.EmptyReason, StringComparison.Ordinal);
        Assert.EndsWith("say 1 x 1", empty.EmptyReason, StringComparison.Ordinal);
        Assert.Empty(large.Slots);
        Assert.Contains("64-slot", large.EmptyReason, StringComparison.Ordinal);
    }

    /// <summary>The 3 x 2 grid of the tests above, letter B, header byte 105 = 4.</summary>
    private static DaggerfallMapsFixture.Exterior Grid(byte width, byte height)
    {
        return new DaggerfallMapsFixture.Exterior(width, height, (byte)'B',
        [
            new DaggerfallMapsFixture.ExteriorSlot(0, 0, 0x0F),
            new DaggerfallMapsFixture.ExteriorSlot(1, 1, 0x0F),
            new DaggerfallMapsFixture.ExteriorSlot(2, 2, 0x1F),
            new DaggerfallMapsFixture.ExteriorSlot(3, 3, 0x2F),
            new DaggerfallMapsFixture.ExteriorSlot(13, 4, 0x03),
            new DaggerfallMapsFixture.ExteriorSlot(41, 15, 0x0F)
        ], 4);
    }

    /// <summary>One location through the MAPS.BSA parser (region 0, longitude 1,280, latitude 2,560).</summary>
    private static DaggerfallLocation Parse(DaggerfallMapsFixture.Exterior exterior)
    {
        var locations = new[] { DaggerfallMapsFixture.Make("Gridville", 1280, 2560, exterior: exterior) };
        var region = DaggerfallMapsFile.ParseRegion(0, DaggerfallMapsFixture.Names(locations),
            DaggerfallMapsFixture.Table(locations), DaggerfallMapsFixture.Exteriors(locations),
            DaggerfallMapsFixture.Dungeons(locations));
        return Assert.Single(region.Locations);
    }
}
