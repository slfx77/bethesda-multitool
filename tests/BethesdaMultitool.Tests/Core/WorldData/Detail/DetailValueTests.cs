using BethesdaMultitool.Core.WorldData.Detail;
using Xunit;

namespace BethesdaMultitool.Tests.Core.WorldData.Detail;

/// <summary>
///     The value of a distance row and the values each row takes (design PERF-P3A 4.1), step P3a, test T30a. Every
///     expected value is a literal written from the design (the row range is 4 to 200 cells,
///     <c>RenderDistanceScale.MinCells</c> and <c>MaxCells</c>), never read back from the code under test.
/// </summary>
public sealed class DetailValueTests
{
    private static readonly DetailValueKind[] _groundDetailKinds = [DetailValueKind.Game, DetailValueKind.Number];

    private static readonly float[] _groundDetailNumbers = [8f, 16f, 32f, 64f];

    /// <summary>
    ///     T30a: <c>default(DetailValue)</c> is Unset with no number, and each named value carries its own kind and the
    ///     number 0. Catches a kind list that puts GameLow at zero (a missed initializer would then silently become
    ///     Performance's value) and a named value built with the wrong kind.
    /// </summary>
    [Fact]
    public void Default_IsUnset_AndEachNamedValueCarriesItsKind()
    {
        Assert.Equal(DetailValueKind.Unset, default(DetailValue).Kind);
        Assert.Equal(0f, default(DetailValue).Number);
        Assert.Equal(0, (int)DetailValueKind.Unset);

        Assert.Equal(DetailValueKind.GameLow, DetailValue.Low.Kind);
        Assert.Equal(DetailValueKind.GameBest, DetailValue.Best.Kind);
        Assert.Equal(DetailValueKind.Game, DetailValue.Game.Kind);
        Assert.Equal(DetailValueKind.Never, DetailValue.Never.Kind);
        Assert.Equal(0f, DetailValue.Low.Number);
        Assert.Equal(0f, DetailValue.Best.Number);
        Assert.Equal(0f, DetailValue.Game.Number);
        Assert.Equal(0f, DetailValue.Never.Number);

        Assert.Equal(DetailValueKind.Number, DetailValue.Of(40f).Kind);
        Assert.Equal(40f, DetailValue.Of(40f).Number);
    }

    /// <summary>
    ///     T30a: a number that is NaN or an infinity is refused. Catches an Of that stores NaN (it would never equal
    ///     itself, so every save would see a changed row) or an infinity (the store would write "Infinity").
    /// </summary>
    [Fact]
    public void Of_RefusesANumberThatIsNotFinite()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => DetailValue.Of(float.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => DetailValue.Of(float.PositiveInfinity));
        Assert.Throws<ArgumentOutOfRangeException>(() => DetailValue.Of(float.NegativeInfinity));
    }

    /// <summary>
    ///     T30a: a number is held rounded to two decimals, so 39.0625 cells is the 39.06 the store writes and equals
    ///     <c>Of(39.06f)</c>. Catches an Of that keeps the number as given (the used and the stored number would then
    ///     differ, and a value read back from the file would be a changed row against the one saved).
    /// </summary>
    [Fact]
    public void Of_RoundsToTwoDecimals()
    {
        Assert.Equal(39.06f, DetailValue.Of(39.0625f).Number);
        Assert.Equal(DetailValue.Of(39.06f), DetailValue.Of(39.0625f));
    }

    /// <summary>
    ///     T30a: equality is the kind and the number. Catches an equality on the number alone (every word's number is
    ///     0, so Best would equal Game and Low would equal Best) and a rounding to whole cells (4 would equal 4.01).
    /// </summary>
    [Fact]
    public void Equality_IsKindAndNumber()
    {
        Assert.NotEqual(DetailValue.Best, DetailValue.Game);
        Assert.NotEqual(DetailValue.Low, DetailValue.Best);
        Assert.NotEqual(DetailValue.Of(4f), DetailValue.Of(4.01f));
        Assert.Equal(DetailValue.Best, DetailValue.Best);
        Assert.Equal(DetailValue.Of(4f), DetailValue.Of(4f));
    }

    /// <summary>
    ///     T30a: Draw distance takes the game's Low or Best file value, or 4 to 200 cells, its kinds listed in that
    ///     order; it refuses Game, Never, Unset and a number outside the range. Catches a spec that takes Game (Draw
    ///     distance has no single game value), a range of 0 to 200 or 4 to 1000, and an Accepts that never checks the
    ///     range.
    /// </summary>
    [Fact]
    public void DrawDistanceSpec_TakesLowBestAndFourToTwoHundredCells()
    {
        var spec = DetailRowSpec.DrawDistance;
        Assert.Equal([DetailValueKind.GameLow, DetailValueKind.GameBest, DetailValueKind.Number], spec.Kinds.ToArray());
        Assert.Equal(4f, spec.MinCells);
        Assert.Equal(200f, spec.MaxCells);

        Assert.True(spec.Accepts(DetailValue.Low));
        Assert.True(spec.Accepts(DetailValue.Best));
        Assert.True(spec.Accepts(DetailValue.Of(4f)));
        Assert.True(spec.Accepts(DetailValue.Of(200f)));

        Assert.False(spec.Accepts(DetailValue.Game));
        Assert.False(spec.Accepts(DetailValue.Never));
        Assert.False(spec.Accepts(default));
        Assert.False(spec.Accepts(DetailValue.Of(3.99f)));
        Assert.False(spec.Accepts(DetailValue.Of(200.01f)));
    }

    /// <summary>
    ///     T30a: LOD distance takes the game's value, 4 to 200 cells, or Never, its kinds listed in that order; it
    ///     refuses Low, Best, Unset and a number outside the range. Catches the two specs swapped and a spec that takes
    ///     the game's Low or Best (LOD distance has no preset file value).
    /// </summary>
    [Fact]
    public void LodDistanceSpec_TakesGameNeverAndFourToTwoHundredCells()
    {
        var spec = DetailRowSpec.LodDistance;
        Assert.Equal([DetailValueKind.Game, DetailValueKind.Number, DetailValueKind.Never], spec.Kinds.ToArray());
        Assert.Equal(4f, spec.MinCells);
        Assert.Equal(200f, spec.MaxCells);

        Assert.True(spec.Accepts(DetailValue.Game));
        Assert.True(spec.Accepts(DetailValue.Never));
        Assert.True(spec.Accepts(DetailValue.Of(4f)));
        Assert.True(spec.Accepts(DetailValue.Of(200f)));

        Assert.False(spec.Accepts(DetailValue.Low));
        Assert.False(spec.Accepts(DetailValue.Best));
        Assert.False(spec.Accepts(default));
        Assert.False(spec.Accepts(DetailValue.Of(3.99f)));
        Assert.False(spec.Accepts(DetailValue.Of(200.01f)));
    }

    /// <summary>
    ///     Ground detail (FO76-CLIPMAP-DRAW r2 7.2, addendum C1) takes the game's width or exactly 8, 16, 32 or 64
    ///     cells, its kinds listed Game then Number; it refuses 12 cells (inside 8 to 64), 4 and 128 cells, 7.99, Never,
    ///     Low, Best and Unset. The distance rows have no exact numbers. Near misses: an Accepts by the range alone (12
    ///     cells accepted, addendum F1), the distance rows' range 4 to 200 (4 and 128 accepted), and an exact set given
    ///     to the distance rows (40 cells refused there).
    /// </summary>
    [Fact]
    public void GroundDetailSpec_TakesTheGameOrEightSixteenThirtyTwoOrSixtyFourCells()
    {
        var spec = DetailRowSpec.GroundDetail;
        Assert.Equal(_groundDetailKinds, spec.Kinds.ToArray());
        Assert.Equal(8f, spec.MinCells);
        Assert.Equal(64f, spec.MaxCells);
        Assert.Equal(_groundDetailNumbers, spec.Numbers!.ToArray());
        Assert.Null(DetailRowSpec.DrawDistance.Numbers);
        Assert.Null(DetailRowSpec.LodDistance.Numbers);
        Assert.True(DetailRowSpec.DrawDistance.Accepts(DetailValue.Of(40f)));

        Assert.True(spec.Accepts(DetailValue.Game));
        foreach (var cells in _groundDetailNumbers)
        {
            Assert.True(spec.Accepts(DetailValue.Of(cells)));
        }

        Assert.False(spec.Accepts(DetailValue.Of(12f)));
        Assert.False(spec.Accepts(DetailValue.Of(4f)));
        Assert.False(spec.Accepts(DetailValue.Of(128f)));
        Assert.False(spec.Accepts(DetailValue.Of(7.99f)));
        Assert.False(spec.Accepts(DetailValue.Never));
        Assert.False(spec.Accepts(DetailValue.Low));
        Assert.False(spec.Accepts(DetailValue.Best));
        Assert.False(spec.Accepts(default));
    }
}
