using System.Globalization;
using BethesdaMultitool.Core.AssetBrowse;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     Pins the Details sort: natural names, quantities by value rather than by their display text, unknown values last
///     in both directions, deterministic ties, the header toggle, the persisted setting and the column-set fallback. Each
///     ordering test also scores the near miss a text sort or a null-first comparer would produce, so a regression to
///     either is caught rather than passing by coincidence.
/// </summary>
public sealed class AssetGallerySortTests
{
    private static readonly EnglishResourceCatalog English = new(CultureInfo.GetCultureInfo("en-US"));

    /// <summary>The texture names in natural order, ascending.</summary>
    private static readonly string[] TexturesNaturalAscending = ["texture.1", "TEXTURE.2", "TEXTURE.10"];

    /// <summary>The texture names in natural order, descending.</summary>
    private static readonly string[] TexturesNaturalDescending = ["TEXTURE.10", "TEXTURE.2", "texture.1"];

    /// <summary>The texture names in the builder's ordinal order, which puts 10 before 2.</summary>
    private static readonly string[] TexturesOrdinal = ["texture.1", "TEXTURE.10", "TEXTURE.2"];

    /// <summary>Rows b, d, a, c: sizes and dimensions ascending, and unknown values last descending.</summary>
    private static readonly string[] OrderBdac = ["b", "d", "a", "c"];

    /// <summary>Rows c, a, d, b: sizes and dimensions descending.</summary>
    private static readonly string[] OrderCadb = ["c", "a", "d", "b"];

    /// <summary>Rows d, a, c, b: the raw sizes sorted as text.</summary>
    private static readonly string[] OrderDacb = ["d", "a", "c", "b"];

    /// <summary>Rows c, d, a, b: the size cells sorted as text.</summary>
    private static readonly string[] OrderCdab = ["c", "d", "a", "b"];

    /// <summary>Rows a, b, d, c: the dimension cells sorted as text.</summary>
    private static readonly string[] OrderAbdc = ["a", "b", "d", "c"];

    /// <summary>Rows c, b, a: durations ascending.</summary>
    private static readonly string[] OrderCba = ["c", "b", "a"];

    /// <summary>Rows c, a, b: the duration cells sorted as text, and the size ties ascending.</summary>
    private static readonly string[] OrderCab = ["c", "a", "b"];

    /// <summary>Rows d, b, a, c: unknown values last ascending.</summary>
    private static readonly string[] OrderDbac = ["d", "b", "a", "c"];

    /// <summary>Rows a, c, d, b: the null-first near miss.</summary>
    private static readonly string[] OrderAcdb = ["a", "c", "d", "b"];

    /// <summary>The type rows by caption, extension and name, ascending.</summary>
    private static readonly string[] TypesAscending = ["a.cif", "c.cif", "b.img", "z.dds"];

    /// <summary>The type rows by caption and extension descending, then by name ascending.</summary>
    private static readonly string[] TypesDescending = ["z.dds", "b.img", "a.cif", "c.cif"];

    /// <summary>Rows a, b, c: the size ties descending, and a size sort ascending.</summary>
    private static readonly string[] OrderAbc = ["a", "b", "c"];

    /// <summary>The case-only twins in their source order.</summary>
    private static readonly string[] TwinsInSourceOrder = ["first", "second"];

    /// <summary>The case-only twins in their reversed source order.</summary>
    private static readonly string[] TwinsInReversedOrder = ["second", "first"];

    /// <summary>Rows b, a, c: the unsorted input's own order.</summary>
    private static readonly string[] OrderBac = ["b", "a", "c"];

    /// <summary>Digit runs compare by value, case is ignored; the builder's ordinal order puts 10 before 2.</summary>
    [Fact]
    public void Name_SortsNaturally()
    {
        AssetGalleryRowValues[] rows = [Row("TEXTURE.10"), Row("texture.1"), Row("TEXTURE.2")];

        var ascending = Names(new AssetGallerySort(AssetGalleryColumn.Name, true), rows);

        Assert.Equal(TexturesNaturalAscending, ascending);
        Assert.Equal(TexturesNaturalDescending, Names(new AssetGallerySort(AssetGalleryColumn.Name, false), rows));
        var ordinal = rows.Select(row => row.Name).Order(StringComparer.OrdinalIgnoreCase).ToArray();
        Assert.Equal(TexturesOrdinal, ordinal);
        Assert.NotEqual(ordinal, ascending);
    }

    /// <summary>Sizes compare as byte counts; both the raw numbers as text and the cells' text sort differently.</summary>
    [Fact]
    public void Size_SortsByByteCountNotByText()
    {
        AssetGalleryRowValues[] rows = [Row("a", 100), Row("b", 9), Row("c", 1536), Row("d", 10)];

        var ascending = Names(new AssetGallerySort(AssetGalleryColumn.Size, true), rows);

        Assert.Equal(OrderBdac, ascending);
        Assert.Equal(OrderCadb, Names(new AssetGallerySort(AssetGalleryColumn.Size, false), rows));
        var asNumbers = rows.OrderBy(row => row.Size.ToString(CultureInfo.InvariantCulture), StringComparer.Ordinal)
            .Select(row => row.Name).ToArray();
        var asCells = rows.OrderBy(row => AssetGalleryCells.Size(row.Size, English), StringComparer.Ordinal)
            .Select(row => row.Name).ToArray();
        Assert.Equal(OrderDacb, asNumbers);
        Assert.Equal(OrderCdab, asCells);
        Assert.NotEqual(asNumbers, ascending);
        Assert.NotEqual(asCells, ascending);
    }

    /// <summary>Dimensions compare by pixel area, then width; their text sorts by leading digits instead.</summary>
    [Fact]
    public void Dimensions_SortByPixelAreaThenWidthNotByText()
    {
        AssetGalleryRowValues[] rows =
        [
            Row("a", image: new AssetImageInfo(100, 10, 1)), Row("b", image: new AssetImageInfo(20, 20, 1)),
            Row("c", image: new AssetImageInfo(9, 200, 1)), Row("d", image: new AssetImageInfo(40, 10, 1))
        ];

        var ascending = Names(new AssetGallerySort(AssetGalleryColumn.Dimensions, true), rows);

        // Areas 1,000, 400, 1,800 and 400: b and d tie on area and part by width.
        Assert.Equal(OrderBdac, ascending);
        Assert.Equal(OrderCadb, Names(new AssetGallerySort(AssetGalleryColumn.Dimensions, false), rows));
        var asCells = rows.OrderBy(row => AssetGalleryCells.Dimensions(row.Image, English), StringComparer.Ordinal)
            .Select(row => row.Name).ToArray();
        Assert.Equal(OrderAbdc, asCells);
        Assert.NotEqual(asCells, ascending);
    }

    /// <summary>Durations compare by length; their text puts ten minutes before nine.</summary>
    [Fact]
    public void Duration_SortsByLengthNotByText()
    {
        AssetGalleryRowValues[] rows =
        [
            Row("a", duration: TimeSpan.FromMinutes(10)), Row("b", duration: TimeSpan.FromMinutes(9)),
            Row("c", duration: TimeSpan.FromSeconds(59))
        ];

        var ascending = Names(new AssetGallerySort(AssetGalleryColumn.Duration, true), rows);

        Assert.Equal(OrderCba, ascending);
        var asCells = rows.OrderBy(row => AssetGalleryCells.Duration(row.Duration, English.Culture), StringComparer.Ordinal)
            .Select(row => row.Name).ToArray();
        Assert.Equal(OrderCab, asCells);
        Assert.NotEqual(asCells, ascending);
    }

    /// <summary>
    ///     A value nothing has produced yet sorts after every known value whichever way the column is sorted, with the
    ///     unknown rows in name order. Rows a and c are unknown, b is the larger known value and d the smaller.
    /// </summary>
    [Theory]
    [InlineData("modified")]
    [InlineData("type")]
    [InlineData("dimensions")]
    [InlineData("frames")]
    [InlineData("duration")]
    [InlineData("source")]
    public void UnknownValues_SortLastInBothDirections(string id)
    {
        Assert.True(AssetGalleryColumns.TryParseId(id, out var column));
        var rows = UnknownLastRows(column);

        Assert.Equal(OrderDbac, Names(new AssetGallerySort(column, true), rows));
        Assert.Equal(OrderBdac, Names(new AssetGallerySort(column, false), rows));
    }

    /// <summary>The near miss scored: a comparer that treats unknown as smallest floods the top of an ascending sort.</summary>
    [Fact]
    public void UnknownLast_IsNotTheNullFirstOrder()
    {
        var rows = UnknownLastRows(AssetGalleryColumn.Dimensions);
        var nullFirst = rows.Select((row, index) => (row, index))
            .OrderBy(pair => pair.row.Image is { } image ? (long)image.Width * image.Height : -1L)
            .ThenBy(pair => pair.index)
            .Select(pair => pair.row.Name).ToArray();

        Assert.Equal(OrderAcdb, nullFirst);
        Assert.NotEqual(nullFirst, Names(new AssetGallerySort(AssetGalleryColumn.Dimensions, true), rows));
    }

    /// <summary>Type compares by caption, then extension, then name ascending.</summary>
    [Fact]
    public void Type_SortsByCaptionThenExtensionThenName()
    {
        AssetGalleryRowValues[] rows =
        [
            Row("b.img", type: "Sprite"), Row("a.cif", type: "Sprite"), Row("z.dds", type: "Texture"),
            Row("c.cif", type: "Sprite")
        ];

        Assert.Equal(TypesAscending, Names(new AssetGallerySort(AssetGalleryColumn.Type, true), rows));
        Assert.Equal(TypesDescending, Names(new AssetGallerySort(AssetGalleryColumn.Type, false), rows));
    }

    /// <summary>Equal keys fall back to the name ascending in both directions; equal names keep the source order.</summary>
    [Fact]
    public void Ties_FallBackToTheNameThenToTheSourceOrder()
    {
        AssetGalleryRowValues[] rows = [Row("b", 5), Row("a", 5), Row("c", 1)];
        Assert.Equal(OrderCab, Names(new AssetGallerySort(AssetGalleryColumn.Size, true), rows));
        Assert.Equal(OrderAbc, Names(new AssetGallerySort(AssetGalleryColumn.Size, false), rows));

        // Names that differ only in case compare equal, so the source order decides, in both directions.
        (string Id, AssetGalleryRowValues Values)[] twins = [("first", Row("X.DDS", 1)), ("second", Row("x.dds", 1))];
        var reversed = new[] { twins[1], twins[0] };
        foreach (var ascending in new[] { true, false })
        {
            var sort = new AssetGallerySort(AssetGalleryColumn.Name, ascending);
            Assert.Equal(TwinsInSourceOrder, sort.Order(twins, twin => twin.Values).Select(twin => twin.Id));
            Assert.Equal(TwinsInReversedOrder, sort.Order(reversed, twin => twin.Values).Select(twin => twin.Id));
        }
    }

    /// <summary>No sort keeps the source order; ordering returns a copy and never reorders its input.</summary>
    [Fact]
    public void Order_ReturnsACopyAndNoSortKeepsTheSourceOrder()
    {
        AssetGalleryRowValues[] rows = [Row("b", 2), Row("a", 1), Row("c", 3)];
        var none = AssetGallerySort.None.Order(rows, row => row);
        Assert.Equal(rows, none);
        Assert.NotSame(rows, none);

        var sorted = new AssetGallerySort(AssetGalleryColumn.Size, true).Order(rows, row => row);
        Assert.Equal(OrderAbc, sorted.Select(row => row.Name));
        Assert.Equal(OrderBac, rows.Select(row => row.Name));
        Assert.Empty(new AssetGallerySort(AssetGalleryColumn.Size, true).Order(Array.Empty<AssetGalleryRowValues>(), row => row));
    }

    /// <summary>A header activation reverses its own column and starts another column ascending.</summary>
    [Fact]
    public void Toggle_ReversesTheSameColumnAndStartsAnotherAscending()
    {
        var size = AssetGallerySort.None.Toggle(AssetGalleryColumn.Size);
        Assert.Equal(new AssetGallerySort(AssetGalleryColumn.Size, true), size);
        Assert.Equal(new AssetGallerySort(AssetGalleryColumn.Size, false), size.Toggle(AssetGalleryColumn.Size));
        Assert.Equal(size, size.Toggle(AssetGalleryColumn.Size).Toggle(AssetGalleryColumn.Size));
        Assert.Equal(new AssetGallerySort(AssetGalleryColumn.Name, true),
            size.Toggle(AssetGalleryColumn.Size).Toggle(AssetGalleryColumn.Name));
    }

    /// <summary>Every column and direction round-trips through the setting; no sort removes the setting.</summary>
    [Fact]
    public void Setting_RoundTripsEveryColumnAndDirection()
    {
        foreach (var column in AssetGalleryColumns.All)
        {
            foreach (var ascending in new[] { true, false })
            {
                var sort = new AssetGallerySort(column, ascending);
                var setting = sort.ToSetting();
                Assert.Equal(AssetGallerySort.SettingsKey, setting.Key);
                Assert.Equal(sort, AssetGallerySort.Parse(new Dictionary<string, string> { [setting.Key] = setting.Value! }));
            }
        }

        Assert.Equal("Browser.Assets.Images.Sort", AssetGallerySort.SettingsKey);
        Assert.Equal("size:descending", new AssetGallerySort(AssetGalleryColumn.Size, false).ToSetting().Value);
        Assert.Null(AssetGallerySort.None.ToSetting().Value);
        Assert.Equal(AssetGallerySort.None, AssetGallerySort.Parse(new Dictionary<string, string>
        {
            ["Browser.Assets.Images.ViewMode"] = "list"
        }));
    }

    /// <summary>Only the exact written spellings parse; anything else is no sort, never an exception.</summary>
    [Theory]
    [InlineData("")]
    [InlineData("size")]
    [InlineData("size:")]
    [InlineData(":ascending")]
    [InlineData("SIZE:ascending")]
    [InlineData("size:Ascending")]
    [InlineData("bogus:descending")]
    [InlineData("size:descending:extra")]
    public void Setting_RejectsMalformedValues(string value)
    {
        Assert.Equal(AssetGallerySort.None, AssetGallerySort.Parse(new Dictionary<string, string>
        {
            [AssetGallerySort.SettingsKey] = value
        }));
    }

    /// <summary>A sort whose column the source does not show is not applied, and is applied again once it is shown.</summary>
    [Fact]
    public void EffectiveFor_FallsBackToNoSortWhileTheColumnIsHidden()
    {
        var duration = new AssetGallerySort(AssetGalleryColumn.Duration, false);

        Assert.Same(AssetGallerySort.None, duration.EffectiveFor(AssetGalleryColumns.Always));
        Assert.Same(duration, duration.EffectiveFor(AssetGalleryColumns.All));
        Assert.Same(AssetGallerySort.None, AssetGallerySort.None.EffectiveFor(AssetGalleryColumns.Always));
    }

    /// <summary>Four rows for one column: a and c unknown, b the larger known value, d the smaller.</summary>
    private static AssetGalleryRowValues[] UnknownLastRows(AssetGalleryColumn column) => column switch
    {
        AssetGalleryColumn.Modified =>
        [
            Row("a"), Row("b", modified: new DateTime(2024, 5, 6, 0, 0, 0, DateTimeKind.Utc)), Row("c"),
            Row("d", modified: new DateTime(2020, 1, 2, 0, 0, 0, DateTimeKind.Utc))
        ],
        AssetGalleryColumn.Type => [Row("a", type: ""), Row("b", type: "Texture"), Row("c", type: ""), Row("d", type: "Sprite")],
        AssetGalleryColumn.Dimensions =>
        [
            Row("a"), Row("b", image: new AssetImageInfo(64, 64, 1)), Row("c"), Row("d", image: new AssetImageInfo(16, 16, 1))
        ],
        AssetGalleryColumn.Frames =>
        [
            Row("a"), Row("b", image: new AssetImageInfo(8, 8, 12)), Row("c"), Row("d", image: new AssetImageInfo(8, 8, 2))
        ],
        AssetGalleryColumn.Duration =>
        [
            Row("a"), Row("b", duration: TimeSpan.FromSeconds(90)), Row("c"), Row("d", duration: TimeSpan.FromSeconds(5))
        ],
        AssetGalleryColumn.Source => [Row("a"), Row("b", source: "Z.BSA"), Row("c"), Row("d", source: "A.BSA")],
        _ => throw new ArgumentOutOfRangeException(nameof(column), column, "No unknown value for this column.")
    };

    /// <summary>One row; every value not given is unknown, except the type caption and the size.</summary>
    private static AssetGalleryRowValues Row(string name, long size = 0, string type = "Texture", DateTime? modified = null,
        AssetImageInfo? image = null, TimeSpan? duration = null, string source = "") =>
        new(name, type, size, modified, image, duration, source);

    /// <summary>The rows' names in the order a sort puts them.</summary>
    private static string[] Names(AssetGallerySort sort, AssetGalleryRowValues[] rows) =>
        sort.Order(rows, row => row).Select(row => row.Name).ToArray();
}
