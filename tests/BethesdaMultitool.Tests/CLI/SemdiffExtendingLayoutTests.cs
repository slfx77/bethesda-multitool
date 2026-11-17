using System.Buffers.Binary;
using BethesdaMultitool.CLI.Formatters;
using Xunit;

namespace BethesdaMultitool.Tests.CLI;

/// <summary>
///     Semdiff's field rows do not depend on which file is named first. When the two sides of a subrecord have
///     different lengths and the longer length's registered layout begins with every field of the shorter one's, both
///     sides are decoded with the longer layout and the shorter side's decode stops at its own end, so a field only
///     the longer side stores is a row with no value on the shorter side. The rule is generic (PROJ DATA 68/84 is one
///     of 26 such registered pairs); this test uses a pair that is not a projectile: XCLC 8 bytes (X, Y) and 12 bytes
///     (X, Y, LandFlags, 3 padding bytes), both registered for any record type. Against HEAD `cfa1c38e5` the
///     A-shorter order lacks the LandFlags row (both sides were decoded with A's 8-byte layout) and gains a
///     "(bytes)" row instead; the A-longer order already listed it.
/// </summary>
public sealed class SemdiffExtendingLayoutTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void CellGrid_EightAgainstTwelveBytes_ListsLandFlagsWithNoValueOnTheShortSide(bool shortFirst)
    {
        var shortGrid = Grid(3, -2, null);
        var longGrid = Grid(3, -2, 1);
        var diff = (shortFirst
            ? new SemdiffTypes.FieldDiff("XCLC", shortGrid, longGrid, null, false, false, "CELL")
            : new SemdiffTypes.FieldDiff("XCLC", longGrid, shortGrid, null, false, false, "CELL"))
            with
        { FirstDifferingOffset = 8 };

        var rows = SemdiffFieldFormatter.BuildFieldRows(diff);

        Assert.True(Assert.Single(rows, row => row.Field == "X").Equal);
        Assert.True(Assert.Single(rows, row => row.Field == "Y").Equal);
        var landFlags = Assert.Single(rows, row => row.Field == "LandFlags");
        Assert.False(landFlags.Equal);
        Assert.Null(shortFirst ? landFlags.ValueA : landFlags.ValueB);
        Assert.NotNull(shortFirst ? landFlags.ValueB : landFlags.ValueA);
        Assert.DoesNotContain(rows, row => row.Field == "(bytes)");
    }

    /// <summary>
    ///     An XCLC payload: little-endian X and Y, then LandFlags when <paramref name="landFlags" /> is set.
    /// </summary>
    private static byte[] Grid(int x, int y, byte? landFlags)
    {
        var data = new byte[landFlags.HasValue ? 12 : 8];
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(0), x);
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(4), y);
        if (landFlags is { } flags)
        {
            data[8] = flags;
        }

        return data;
    }
}
