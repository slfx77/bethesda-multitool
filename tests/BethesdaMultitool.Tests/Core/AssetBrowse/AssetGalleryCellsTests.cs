using System.Globalization;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Localization;
using Slfx77.Multitool.Core.Localization;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     Pins the Details cells' text through the application's own English resources: binary size units, the date in the
///     viewer's zone, dimensions, frame counts, durations rounded up like the tile caption, the source layer's name, and
///     empty text for every unknown value.
/// </summary>
public sealed class AssetGalleryCellsTests
{
    private static readonly CultureInfo UnitedStates = CultureInfo.GetCultureInfo("en-US");
    private static readonly CultureInfo Germany = CultureInfo.GetCultureInfo("de-DE");

    /// <summary>Whole bytes below one KiB, then one decimal of the largest binary unit not above the size.</summary>
    [Theory]
    [InlineData(0L, "0 B")]
    [InlineData(1023L, "1,023 B")]
    [InlineData(1024L, "1.0 KB")]
    [InlineData(1536L, "1.5 KB")]
    [InlineData(10485760L, "10.0 MB")]
    [InlineData(3221225472L, "3.0 GB")]
    public void Size_UsesBinaryUnits(long bytes, string expected)
    {
        Assert.Equal(expected, AssetGalleryCells.Size(bytes, new EnglishResourceCatalog(UnitedStates)));
    }

    /// <summary>The number follows the display culture: German groups with a period and separates decimals with a comma.</summary>
    [Fact]
    public void Size_FollowsTheDisplayCulture()
    {
        var german = new EnglishResourceCatalog(Germany);

        Assert.Equal("1,5 KB", AssetGalleryCells.Size(1536, german));
        Assert.Equal("1.023 B", AssetGalleryCells.Size(1023, german));
    }

    /// <summary>
    ///     A tile's line under the name is the kind and the abbreviated size. The exact byte count, which the line held
    ///     before ("Video; 353,264,108 bytes"), is the near miss: the tile cut it.
    /// </summary>
    [Theory]
    [InlineData("Video", 353264108L, "Video; 336.9 MB")]
    [InlineData("Texture", 87524L, "Texture; 85.5 KB")]
    [InlineData("Sound", 512L, "Sound; 512 B")]
    public void TileCaption_IsTheKindAndTheAbbreviatedSize(string kind, long bytes, string expected)
    {
        Assert.Equal(expected, AssetGalleryCells.TileCaption(kind, bytes, new EnglishResourceCatalog(UnitedStates)));
    }

    /// <summary>The stated UTC time is shown in the viewer's zone; the unconverted wall clock is the near miss.</summary>
    [Fact]
    public void Modified_ShowsTheStatedTimeInTheViewersZone()
    {
        var utc = new DateTime(2024, 1, 2, 15, 4, 0, DateTimeKind.Utc);
        var plusTwo = TimeZoneInfo.CreateCustomTimeZone("BMT+2", TimeSpan.FromHours(2), "BMT+2", "BMT+2");

        var shown = AssetGalleryCells.Modified(utc, UnitedStates, plusTwo);

        Assert.Equal(new DateTime(2024, 1, 2, 17, 4, 0, DateTimeKind.Unspecified).ToString("g", UnitedStates), shown);
        Assert.NotEqual(utc.ToString("g", UnitedStates), shown);
        Assert.Equal(shown, AssetGalleryCells.Modified(DateTime.SpecifyKind(utc, DateTimeKind.Unspecified), UnitedStates, plusTwo));
        Assert.Equal(string.Empty, AssetGalleryCells.Modified(null, UnitedStates, plusTwo));
    }

    /// <summary>Width by height and the frame count, grouped by the culture; unknown is empty.</summary>
    [Fact]
    public void DimensionsAndFrames_FormatTheDecodedValues()
    {
        var english = new EnglishResourceCatalog(UnitedStates);

        Assert.Equal("640 \u00d7 480", AssetGalleryCells.Dimensions(new AssetImageInfo(640, 480, 1), english));
        Assert.Equal("1,024 \u00d7 768", AssetGalleryCells.Dimensions(new AssetImageInfo(1024, 768, 1), english));
        Assert.Equal(string.Empty, AssetGalleryCells.Dimensions(null, english));
        Assert.Equal("12", AssetGalleryCells.Frames(new AssetImageInfo(8, 8, 12), UnitedStates));
        Assert.Equal("1,234", AssetGalleryCells.Frames(new AssetImageInfo(8, 8, 1234), UnitedStates));
        Assert.Equal(string.Empty, AssetGalleryCells.Frames(null, UnitedStates));
    }

    /// <summary>
    ///     Minutes, seconds and a tenth rounded UP, as the tile caption rounds them, with hours from one hour; TimeSpan's
    ///     own general format is the near miss.
    /// </summary>
    [Theory]
    [InlineData(50_100_000L, "0:05.1")]
    [InlineData(49_500_000L, "0:05.0")]
    [InlineData(599_500_000L, "1:00.0")]
    [InlineData(6_000_000_000L, "10:00.0")]
    [InlineData(37_250_000_000L, "1:02:05.0")]
    public void Duration_ShowsATenthRoundedUp(long ticks, string expected)
    {
        var duration = TimeSpan.FromTicks(ticks);

        Assert.Equal(expected, AssetGalleryCells.Duration(duration, UnitedStates));
        Assert.NotEqual(duration.ToString("g", UnitedStates), AssetGalleryCells.Duration(duration, UnitedStates));
    }

    /// <summary>The decimal separator follows the culture, and an unknown or negative duration is empty.</summary>
    [Fact]
    public void Duration_FollowsTheCultureAndLeavesUnknownEmpty()
    {
        Assert.Equal("0:05,1", AssetGalleryCells.Duration(TimeSpan.FromTicks(50_100_000), Germany));
        Assert.Equal(string.Empty, AssetGalleryCells.Duration(null, UnitedStates));
        Assert.Equal(string.Empty, AssetGalleryCells.Duration(TimeSpan.FromSeconds(-1), UnitedStates));
    }

    /// <summary>The layer is named by its archive's file name or its loose folder's name, with either separator.</summary>
    [Theory]
    [InlineData(@"C:\Games\ARENA\GLOBAL.BSA", "GLOBAL.BSA")]
    [InlineData(@"C:\Games\ARENA\", "ARENA")]
    [InlineData(@"C:\Games\ARENA", "ARENA")]
    [InlineData("/mnt/games/arena/global.bsa", "global.bsa")]
    [InlineData("GLOBAL.BSA", "GLOBAL.BSA")]
    [InlineData("", "")]
    public void Source_NamesTheLayer(string label, string expected)
    {
        Assert.Equal(expected, AssetGalleryCells.Source(label));
    }
}

/// <summary>The application's English resources formatted in a chosen culture, as the window's catalog formats them.</summary>
/// <param name="culture">The display culture whose number and date formats apply.</param>
internal sealed class EnglishResourceCatalog(CultureInfo culture) : IStringCatalog
{
    /// <inheritdoc />
    public CultureInfo Culture { get; } = culture;

    /// <inheritdoc />
    public string GetString(string key) => EnglishResources.All.TryGetValue(key, out var value) ? value : key;

    /// <inheritdoc />
    public string Format(string key, params object?[] arguments) => string.Format(Culture, GetString(key), arguments);
}
