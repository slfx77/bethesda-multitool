using BethesdaMultitool.Core.Ui;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Ui;

/// <summary>
///     Pins the persisted three-column layout of the asset browser: defaults, minima, clamping, the settings round trip,
///     and the preview column's default width (responsive workspace proportions until the user drags it).
/// </summary>
public sealed class AssetPaneLayoutTests
{
    /// <summary>
    ///     First launch shows a 220 DIP tree and a 420 DIP preview (the XAML width, replaced by the default once laid out),
    ///     both expanded and the preview width not chosen, over the documented minima.
    /// </summary>
    [Fact]
    public void Default_IsTheDocumentedLayout()
    {
        Assert.Equal(new AssetPaneLayout(220, 420, false, false), AssetPaneLayout.Default);
        Assert.Equal(220, AssetPaneLayout.Default.TreeWidth);
        Assert.Equal(420, AssetPaneLayout.Default.PreviewWidth);
        Assert.False(AssetPaneLayout.Default.TreeCollapsed);
        Assert.False(AssetPaneLayout.Default.PreviewCollapsed);
        Assert.False(AssetPaneLayout.Default.PreviewWidthChosen);
        Assert.Equal(180, AssetPaneLayout.TreeMinWidth);
        Assert.Equal(240, AssetPaneLayout.GalleryMinWidth);
        Assert.Equal(320, AssetPaneLayout.PreviewMinWidth);
        Assert.Equal(36, AssetPaneLayout.StripWidth);
        Assert.Equal(4096, AssetPaneLayout.MaxWidth);
        Assert.Equal(420, AssetPaneLayout.InitialPreviewWidth);
        Assert.Equal(1, AssetPaneLayout.ColumnGap);
        Assert.Equal(390, AssetPaneLayout.DetailsGalleryWidth);
        Assert.Equal(38, AssetPaneLayout.PreviewRailWidth);
        Assert.Equal("Browser.Assets.TreeWidth", AssetPaneLayout.TreeWidthKey);
        Assert.Equal("Browser.Assets.PreviewWidth", AssetPaneLayout.PreviewWidthKey);
        Assert.Equal("Browser.Assets.TreeCollapsed", AssetPaneLayout.TreeCollapsedKey);
        Assert.Equal("Browser.Assets.PreviewCollapsed", AssetPaneLayout.PreviewCollapsedKey);
        Assert.Equal("Browser.Assets.PreviewWidthChosen", AssetPaneLayout.PreviewWidthChosenKey);
    }

    /// <summary>
    ///     The default preview uses the workspace proportions, rounded down, at least the preview minimum and at most
    ///     what leaves the gallery its minimum beside the tree, visible dividers and section rail; the preview minimum wins on a window too
    ///     narrow for both.
    /// </summary>
    /// <param name="columns">The three-column grid's width.</param>
    /// <param name="tree">The tree column's width.</param>
    /// <param name="expected">The default preview width.</param>
    [Theory]
    [InlineData(1200, 280, 336)]
    [InlineData(1672, 280, 468)]
    [InlineData(2312, 280, 470)]
    [InlineData(900, 280, 320)]
    [InlineData(952, 280, 333)]
    [InlineData(951, 0, 332)]
    [InlineData(640, 0, 320)]
    [InlineData(700, 280, 320)]
    [InlineData(1201, 280, 336)]
    [InlineData(779, 0, 320)]
    [InlineData(1206, 220, 337)]
    public void DefaultPreviewWidth_UsesWorkspaceProportionsWithinTheGalleryAndPreviewMinima(double columns, double tree,
        double expected)
    {
        Assert.Equal(expected, AssetPaneLayout.DefaultPreviewWidth(columns, tree));
    }

    [Theory]
    [InlineData(false, false, 280, 1000)]
    [InlineData(true, true, 280, 1000)]
    [InlineData(true, false, 280, 1030)]
    [InlineData(true, false, 320, 1070)]
    [InlineData(true, false, 36, 1000)]
    public void TreeDockThreshold_PreservesDetailFieldsAndRetainedLayout(bool details, bool previewCollapsed,
        double treeWidth, double expected)
    {
        Assert.Equal(expected, AssetPaneLayout.TreeDockThreshold(details, previewCollapsed, treeWidth));
    }

    [Theory]
    [InlineData(781, 0, 320)]
    [InlineData(760, 0, 320)]
    [InlineData(951, 0, 332)]
    [InlineData(952, 280, 320)]
    public void DetailsDefaultPreview_ReservesPrimaryFileColumnsWherePossible(double columns, double tree, double expected)
    {
        Assert.Equal(expected, AssetPaneLayout.DefaultPreviewWidth(columns, tree, details: true));
    }

    /// <summary>The default respects the available gallery space beside either the tree or its strip.</summary>
    [Fact]
    public void DefaultPreviewWidth_UsesTheTreeWidthItIsGiven()
    {
        Assert.Equal(320, AssetPaneLayout.DefaultPreviewWidth(900, 280));
        Assert.Equal(320, AssetPaneLayout.DefaultPreviewWidth(900, AssetPaneLayout.StripWidth));
        Assert.Throws<ArgumentOutOfRangeException>(() => AssetPaneLayout.DefaultPreviewWidth(double.NaN, 280));
        Assert.Throws<ArgumentOutOfRangeException>(() => AssetPaneLayout.DefaultPreviewWidth(1200, double.PositiveInfinity));
    }

    /// <summary>
    ///     A dragged preview width is shown narrowed so the gallery keeps three result tiles (Details: its primary
    ///     columns), never below the preview's minimum, and shown whole when the window has room. ⛔ Control: 1210 wide
    ///     beside a 220 tree, the old gallery minimum would leave 710 for a saved 749; the three-tile rule shows 470.
    /// </summary>
    /// <param name="chosen">The stored dragged width.</param>
    /// <param name="columns">The three-column grid's width.</param>
    /// <param name="details">Whether the gallery shows Details.</param>
    /// <param name="expected">The width shown.</param>
    [Theory]
    [InlineData(749, 1210, false, 470)]
    [InlineData(400, 1210, false, 400)]
    [InlineData(749, 1600, false, 749)]
    [InlineData(749, 900, false, 320)]
    [InlineData(749, 1210, true, 560)]
    public void ShownPreviewWidth_KeepsThreeResultTilesBesideAChosenWidth(double chosen, double columns, bool details,
        double expected)
    {
        Assert.Equal(expected, AssetPaneLayout.ShownPreviewWidth(chosen, columns, 220, details));
        Assert.Throws<ArgumentOutOfRangeException>(() => AssetPaneLayout.ShownPreviewWidth(double.NaN, columns, 220));
    }

    /// <summary>
    ///     A width more than half a DIP from the one the pane applied is the user's; layout rounding is not. ⛔ Control: the
    ///     same comparison either side of the threshold.
    /// </summary>
    /// <param name="newWidth">The column's new width.</param>
    /// <param name="appliedWidth">The width the pane applied.</param>
    /// <param name="expected">Whether the new width is the user's.</param>
    [Theory]
    [InlineData(600.3, 600, false)]
    [InlineData(600, 600, false)]
    [InlineData(599.6, 600, false)]
    [InlineData(620, 600, true)]
    [InlineData(599.4, 600, true)]
    public void IsUserWidth_ReadsOnlyAMoveOfMoreThanHalfADipAsAChoice(double newWidth, double appliedWidth, bool expected)
    {
        Assert.Equal(expected, AssetPaneLayout.IsUserWidth(newWidth, appliedWidth));
    }

    /// <summary>
    ///     A file from before the choice flag stored the preview width on every save, dragged or not: exactly the old
    ///     first-launch text 420 reads as not chosen, any other width as chosen. ⛔ Control: 420.5 is a choice, so the rule
    ///     is the exact value, not a range around it; an unparseable width was never restored and is no choice.
    /// </summary>
    /// <param name="stored">The stored preview width.</param>
    /// <param name="chosen">Whether it reads as the user's choice.</param>
    [Theory]
    [InlineData("420", false)]
    [InlineData("420.5", true)]
    [InlineData("419", true)]
    [InlineData("640", true)]
    [InlineData("abc", false)]
    public void Parse_WithoutTheChoiceFlag_ReadsTheOldDefaultAsNotChosen(string stored, bool chosen)
    {
        var layout = AssetPaneLayout.Parse(new Dictionary<string, string> { ["Browser.Assets.PreviewWidth"] = stored });

        Assert.Equal(chosen, layout.PreviewWidthChosen);
        Assert.False(AssetPaneLayout.Parse(new Dictionary<string, string>()).PreviewWidthChosen);
    }

    /// <summary>A stored choice flag decides by itself, whatever the stored width; a garbage flag falls back to the width rule.</summary>
    [Fact]
    public void Parse_WithTheChoiceFlag_FollowsTheFlag()
    {
        Assert.True(AssetPaneLayout.Parse(new Dictionary<string, string>
        {
            ["Browser.Assets.PreviewWidth"] = "420",
            ["Browser.Assets.PreviewWidthChosen"] = "true"
        }).PreviewWidthChosen);
        Assert.False(AssetPaneLayout.Parse(new Dictionary<string, string>
        {
            ["Browser.Assets.PreviewWidth"] = "640",
            ["Browser.Assets.PreviewWidthChosen"] = "false"
        }).PreviewWidthChosen);
        Assert.True(AssetPaneLayout.Parse(new Dictionary<string, string>
        {
            ["Browser.Assets.PreviewWidth"] = "640",
            ["Browser.Assets.PreviewWidthChosen"] = "maybe"
        }).PreviewWidthChosen);
    }

    /// <summary>A dragged preview width is clamped and kept from then on, and round-trips through the settings as chosen.</summary>
    [Fact]
    public void WithChosenPreviewWidth_KeepsTheDraggedWidth()
    {
        var chosen = AssetPaneLayout.Default.WithChosenPreviewWidth(512.5);

        Assert.True(chosen.PreviewWidthChosen);
        Assert.Equal(512.5, chosen.PreviewWidth);
        Assert.Equal(320, AssetPaneLayout.Default.WithChosenPreviewWidth(10).PreviewWidth);
        Assert.False(AssetPaneLayout.Default.WithPreviewWidth(512.5).PreviewWidthChosen);
        Assert.NotEqual(AssetPaneLayout.Default.WithPreviewWidth(512.5), chosen);
        Assert.Equal("true", chosen.ToSettings()["Browser.Assets.PreviewWidthChosen"]);
        Assert.Equal(chosen, AssetPaneLayout.Parse(chosen.ToSettings()));
    }

    /// <summary>Stored values override their defaults individually; the two that are absent keep theirs.</summary>
    [Fact]
    public void Parse_ReadsStoredValuesAndKeepsDefaultsForTheRest()
    {
        var layout = AssetPaneLayout.Parse(new Dictionary<string, string>
        {
            ["Browser.Assets.TreeWidth"] = "312.5",
            ["Browser.Assets.PreviewCollapsed"] = "true"
        });

        Assert.Equal(new AssetPaneLayout(312.5, 420, false, true), layout);
    }

    [Fact]
    public void Parse_PreservesAnExplicitEarlierDefaultTreeWidth()
    {
        Assert.Equal(280, AssetPaneLayout.Parse(new Dictionary<string, string>
        {
            [AssetPaneLayout.TreeWidthKey] = "280"
        }).TreeWidth);
    }

    /// <summary>A stored width below its minimum or above the ceiling is clamped, not ignored.</summary>
    [Theory]
    [InlineData("50", 180)]
    [InlineData("179.9", 180)]
    [InlineData("180", 180)]
    [InlineData("99999", 4096)]
    [InlineData("1e9", 4096)]
    public void Parse_ClampsNumericWidths(string stored, double expected)
    {
        var layout = AssetPaneLayout.Parse(new Dictionary<string, string> { ["Browser.Assets.TreeWidth"] = stored });

        Assert.Equal(expected, layout.TreeWidth);
        Assert.Equal(420, layout.PreviewWidth);
    }

    /// <summary>Text that is not an invariant positive number falls back to the default rather than throwing or clamping.</summary>
    [Theory]
    [InlineData("abc")]
    [InlineData("NaN")]
    [InlineData("Infinity")]
    [InlineData("-1")]
    [InlineData("0")]
    [InlineData("1,5")]
    [InlineData("")]
    public void Parse_IgnoresGarbageWidths(string stored)
    {
        var layout = AssetPaneLayout.Parse(new Dictionary<string, string>
        {
            ["Browser.Assets.TreeWidth"] = stored,
            ["Browser.Assets.PreviewWidth"] = stored
        });

        Assert.Equal(AssetPaneLayout.Default, layout);
    }

    /// <summary>Unknown keys and unparseable flags are ignored; flags are read case-insensitively.</summary>
    [Fact]
    public void Parse_IgnoresUnknownKeysAndGarbageFlags()
    {
        var layout = AssetPaneLayout.Parse(new Dictionary<string, string>
        {
            ["Browser.Assets.Unknown"] = "500",
            ["Browser.Images.Zoom"] = "2",
            ["Browser.Assets.TreeCollapsed"] = "yes",
            ["Browser.Assets.PreviewCollapsed"] = "TRUE"
        });

        Assert.Equal(new AssetPaneLayout(220, 420, false, true), layout);
        Assert.Equal(AssetPaneLayout.Default, AssetPaneLayout.Parse(new Dictionary<string, string>()));
    }

    /// <summary>What is written is read back identically, in invariant text.</summary>
    [Fact]
    public void ToSettings_RoundTripsThroughParse()
    {
        var layout = new AssetPaneLayout(312.5, 640, true, false);

        var settings = layout.ToSettings();

        Assert.Equal("312.5", settings["Browser.Assets.TreeWidth"]);
        Assert.Equal("640", settings["Browser.Assets.PreviewWidth"]);
        Assert.Equal("true", settings["Browser.Assets.TreeCollapsed"]);
        Assert.Equal("false", settings["Browser.Assets.PreviewCollapsed"]);
        Assert.Equal("false", settings["Browser.Assets.PreviewWidthChosen"]);
        Assert.Equal(5, settings.Count);
        Assert.Equal(layout, AssetPaneLayout.Parse(settings));
        Assert.Equal(AssetPaneLayout.Default, AssetPaneLayout.Parse(AssetPaneLayout.Default.ToSettings()));
    }

    /// <summary>A dragged width is clamped into range; a non-finite one is a programming error.</summary>
    [Fact]
    public void WithWidths_ClampAndRejectNonFinite()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => AssetPaneLayout.Default.WithTreeWidth(double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => AssetPaneLayout.Default.WithTreeWidth(double.PositiveInfinity));
        Assert.Throws<ArgumentOutOfRangeException>(() => AssetPaneLayout.Default.WithPreviewWidth(double.NegativeInfinity));
        Assert.Throws<ArgumentOutOfRangeException>(() => new AssetPaneLayout(double.NaN, 420, false, false));

        Assert.Equal(180, AssetPaneLayout.Default.WithTreeWidth(100).TreeWidth);
        Assert.Equal(4096, AssetPaneLayout.Default.WithTreeWidth(10_000).TreeWidth);
        Assert.Equal(300.25, AssetPaneLayout.Default.WithTreeWidth(300.25).TreeWidth);
        Assert.Equal(320, AssetPaneLayout.Default.WithPreviewWidth(-5).PreviewWidth);
        Assert.Equal(500, AssetPaneLayout.Default.WithPreviewWidth(500).PreviewWidth);
        Assert.Equal(180, new AssetPaneLayout(1, 1, false, false).TreeWidth);
        Assert.Equal(320, new AssetPaneLayout(1, 1, false, false).PreviewWidth);

        var moved = AssetPaneLayout.Default.WithTreeWidth(300).WithPreviewWidth(500);
        Assert.Equal(new AssetPaneLayout(300, 500, false, false), moved);
        Assert.Equal(AssetPaneLayout.Default, AssetPaneLayout.Default.WithTreeWidth(220));
    }

    /// <summary>Collapsing one pane leaves the other pane and both widths alone.</summary>
    [Fact]
    public void WithCollapsed_TogglesOnePaneAtATime()
    {
        var treeCollapsed = AssetPaneLayout.Default.WithTreeCollapsed(true);
        Assert.Equal(new AssetPaneLayout(220, 420, true, false), treeCollapsed);

        var both = treeCollapsed.WithPreviewCollapsed(true);
        Assert.Equal(new AssetPaneLayout(220, 420, true, true), both);

        Assert.Equal(AssetPaneLayout.Default, both.WithTreeCollapsed(false).WithPreviewCollapsed(false));
        Assert.Equal(312.5, new AssetPaneLayout(312.5, 420, false, false).WithTreeCollapsed(true).TreeWidth);
    }
}
