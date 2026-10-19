using System.Globalization;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Localization;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     The English strings the gallery's movie posters bind: the two duration captions and the ceiling refusal.
///     They are read by key at run time, so a missing key would otherwise only show in the running GUI.
/// </summary>
public sealed class VideoPosterResourceTests
{
    /// <summary>Each key exists, is not blank and uses no em or en dash.</summary>
    [Theory]
    [InlineData("AssetGallery_KindFramesDurationAndBytes")]
    [InlineData("AssetGallery_KindSizeDurationAndBytes")]
    [InlineData(VideoPosterProducer.TooLargeKey)]
    [InlineData("AssetGallery_ClearThumbnailCache.[using:Microsoft.UI.Xaml.Controls]ToolTipService.ToolTip")]
    public void PosterStringsExistInTheEnglishResources(string key)
    {
        Assert.True(EnglishResources.All.TryGetValue(key, out var text), key);
        Assert.False(string.IsNullOrWhiteSpace(text), key);
        Assert.DoesNotContain((char)0x2014, text);
        Assert.DoesNotContain((char)0x2013, text);
    }

    /// <summary>
    ///     KING.FLC's caption, formatted the way the gallery formats it: 90 frames of 114 ms run 10.26 s, which the
    ///     caption rounds up to 10.3 s and prints as a clock.
    /// </summary>
    [Fact]
    public void MovieCaptionFormatsTheRoundedDuration()
    {
        var text = string.Format(CultureInfo.GetCultureInfo("en-US"), EnglishResources.All["AssetGallery_KindFramesDurationAndBytes"],
            "Video", 320, 200, 90, AssetVideoPosterSource.CaptionDuration(TimeSpan.FromTicks(102_600_000)), 2_061_420);

        Assert.Equal("Video; 320 × 200 pixels; 90 frames; 0:00:10.3; 2,061,420 bytes", text);
    }

    /// <summary>The refusal names the ceiling as a whole number of MiB.</summary>
    [Fact]
    public void TooLargeMessageNamesTheCeiling()
    {
        var text = string.Format(CultureInfo.GetCultureInfo("en-US"), EnglishResources.All[VideoPosterProducer.TooLargeKey],
            VideoPosterProducer.MaximumSourceBytes / (1024.0 * 1024.0));

        Assert.Contains("256 MiB", text, StringComparison.Ordinal);
    }

    /// <summary>The clear-cache tooltip tells the user that movie posters are stored too.</summary>
    [Fact]
    public void ClearCacheTooltipMentionsMoviePosters()
    {
        Assert.Contains("movie posters",
            EnglishResources.All["AssetGallery_ClearThumbnailCache.[using:Microsoft.UI.Xaml.Controls]ToolTipService.ToolTip"],
            StringComparison.Ordinal);
    }
}
