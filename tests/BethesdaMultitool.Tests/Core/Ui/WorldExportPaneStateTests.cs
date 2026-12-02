using BethesdaMultitool.Core.Ui;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Ui;

/// <summary>
///     The Maps pane's Export section (owner design of December 2, 2026, targets 2 to 4): one "Export as …" button per
///     export the view supports, a type's panel open until the back arrow or until the view stops supporting it, and a
///     Live preview that runs only while Export is on screen with that panel open.
/// </summary>
public sealed class WorldExportPaneStateTests
{
    /// <summary>2D lists the map image, 3D the render; a selected cell with terrain adds its GLB in either view.</summary>
    [Fact]
    public void Each_view_lists_its_own_png_and_a_cells_terrain_glb_when_one_is_selected()
    {
        Assert.Equal(new[] { WorldExportKind.MapImagePng }, WorldExportCatalog.Supported(false, false));
        Assert.Equal(new[] { WorldExportKind.RenderPng }, WorldExportCatalog.Supported(true, false));
        Assert.Equal(new[] { WorldExportKind.MapImagePng, WorldExportKind.CellTerrainGlb },
            WorldExportCatalog.Supported(false, true));
        Assert.Equal(new[] { WorldExportKind.RenderPng, WorldExportKind.CellTerrainGlb },
            WorldExportCatalog.Supported(true, true));
        Assert.Equal(3, Enum.GetValues<WorldExportKind>().Length);
    }

    /// <summary>A new document shows the 2D list with no panel open and no preview.</summary>
    [Fact]
    public void Starts_on_the_2d_list_with_the_preview_off()
    {
        var state = new WorldExportPaneState();

        Assert.Equal(new[] { WorldExportKind.MapImagePng }, state.Supported);
        Assert.Null(state.Open);
        Assert.False(state.SectionShowing);
        Assert.False(state.PreviewActive);
    }

    /// <summary>Choosing opens the type's panel with its preview off; the back arrow returns to the list.</summary>
    [Fact]
    public void Choosing_opens_the_panel_and_back_returns_to_the_list()
    {
        var state = Showing();

        state.Choose(WorldExportKind.MapImagePng);
        Assert.Equal(WorldExportKind.MapImagePng, state.Open);
        Assert.False(state.PreviewChecked);

        Assert.True(state.RequestPreview(true));
        Assert.True(state.PreviewActive);

        state.Back();
        Assert.Null(state.Open);
        Assert.False(state.PreviewChecked);
        Assert.False(state.PreviewActive);
    }

    /// <summary>A type the view does not list cannot be chosen.</summary>
    [Fact]
    public void An_unlisted_type_cannot_be_chosen()
    {
        var state = Showing();

        Assert.Throws<ArgumentOutOfRangeException>(() => state.Choose(WorldExportKind.RenderPng));
        Assert.Throws<ArgumentOutOfRangeException>(() => state.Choose(WorldExportKind.CellTerrainGlb));
        Assert.Null(state.Open);
    }

    /// <summary>Leaving the Export section (another section, or the pane collapsed to the rail) turns the preview off.</summary>
    [Fact]
    public void Leaving_the_section_turns_the_preview_off_and_keeps_the_panel()
    {
        var state = Showing();
        state.Choose(WorldExportKind.MapImagePng);
        state.RequestPreview(true);

        state.SetSectionShowing(false);

        Assert.False(state.PreviewChecked);
        Assert.False(state.PreviewActive);
        Assert.Equal(WorldExportKind.MapImagePng, state.Open);

        // Coming back does not turn it on again: the user checks it again.
        state.SetSectionShowing(true);
        Assert.False(state.PreviewActive);
    }

    /// <summary>The preview cannot be checked while Export is not on screen or while the list shows.</summary>
    [Fact]
    public void A_preview_is_refused_off_screen_and_on_the_list()
    {
        var hidden = new WorldExportPaneState();
        hidden.Choose(WorldExportKind.MapImagePng);
        Assert.False(hidden.RequestPreview(true));
        Assert.False(hidden.PreviewChecked);

        var list = Showing();
        Assert.False(list.RequestPreview(true));
        Assert.False(list.PreviewActive);
    }

    /// <summary>Unchecking the box ends the preview and leaves the panel open.</summary>
    [Fact]
    public void Unchecking_ends_the_preview()
    {
        var state = Showing();
        state.Choose(WorldExportKind.MapImagePng);
        state.RequestPreview(true);

        Assert.False(state.RequestPreview(false));

        Assert.False(state.PreviewActive);
        Assert.Equal(WorldExportKind.MapImagePng, state.Open);
    }

    /// <summary>Switching to 3D closes the map image's panel back to the list with its preview off.</summary>
    [Fact]
    public void A_view_switch_closes_a_type_the_new_view_does_not_offer()
    {
        var state = Showing();
        state.Choose(WorldExportKind.MapImagePng);
        state.RequestPreview(true);

        state.SetSupported(WorldExportCatalog.Supported(show3D: true, cellTerrainAvailable: false));

        Assert.Null(state.Open);
        Assert.False(state.PreviewActive);
        Assert.Equal(new[] { WorldExportKind.RenderPng }, state.Supported);
    }

    /// <summary>A cell's terrain GLB stays open, preview included, across a view switch while the cell stays selected.</summary>
    [Fact]
    public void The_cell_terrain_glb_survives_a_view_switch_but_not_a_lost_selection()
    {
        var state = new WorldExportPaneState();
        state.SetSupported(WorldExportCatalog.Supported(false, true));
        state.SetSectionShowing(true);
        state.Choose(WorldExportKind.CellTerrainGlb);
        state.RequestPreview(true);

        state.SetSupported(WorldExportCatalog.Supported(true, true));
        Assert.Equal(WorldExportKind.CellTerrainGlb, state.Open);
        Assert.True(state.PreviewActive);

        state.SetSupported(WorldExportCatalog.Supported(true, false));
        Assert.Null(state.Open);
        Assert.False(state.PreviewActive);
    }

    /// <summary>A state open on the Export section's 2D list.</summary>
    private static WorldExportPaneState Showing()
    {
        var state = new WorldExportPaneState();
        state.SetSectionShowing(true);
        return state;
    }
}
