using BethesdaMultitool.Core.Ui;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Ui;

/// <summary>
///     The Maps right pane's icon rail (owner design of December 2, 2026, target 1): an icon opens the pane on its
///     section, the open section's icon again or the collapse arrow collapses it to the rail, another icon switches
///     without collapsing, and an icon is selected only while its section is on screen.
/// </summary>
public sealed class WorldPanelRailStateTests
{
    /// <summary>A new document opens on Settings with its icon selected, as the pane did before the rail.</summary>
    [Fact]
    public void Starts_open_on_settings()
    {
        var state = new WorldPanelRailState();

        Assert.False(state.IsCollapsed);
        Assert.Equal(WorldPanelSection.Settings, state.Section);
        Assert.Equal(WorldPanelSection.Settings, state.Selected);
        Assert.True(state.IsShowing(WorldPanelSection.Settings));
    }

    /// <summary>The open section's icon again collapses the pane to the rail; no icon stays selected.</summary>
    [Fact]
    public void The_open_sections_icon_again_collapses()
    {
        var sections = Enum.GetValues<WorldPanelSection>();
        Assert.Equal([WorldPanelSection.Settings, WorldPanelSection.Performance, WorldPanelSection.Inspection,
            WorldPanelSection.Export], sections);
        foreach (var section in sections)
        {
            var state = new WorldPanelRailState();
            if (!state.IsShowing(section))
            {
                state.Activate(section);
            }

            Assert.True(state.IsShowing(section));
            state.Activate(section);

            Assert.True(state.IsCollapsed);
            Assert.Null(state.Selected);
            Assert.False(state.IsShowing(section));
            Assert.Equal(section, state.Section);
        }
    }

    /// <summary>Another icon switches section and keeps the pane open.</summary>
    [Fact]
    public void Another_icon_switches_without_collapsing()
    {
        var state = new WorldPanelRailState();

        state.Activate(WorldPanelSection.Export);

        Assert.False(state.IsCollapsed);
        Assert.Equal(WorldPanelSection.Export, state.Selected);
        Assert.True(state.IsShowing(WorldPanelSection.Export));
        Assert.False(state.IsShowing(WorldPanelSection.Settings));
    }

    /// <summary>Any icon on a collapsed pane opens it on that icon's section, not on the one last open.</summary>
    [Fact]
    public void An_icon_on_a_collapsed_pane_opens_its_own_section()
    {
        var state = new WorldPanelRailState();
        state.Activate(WorldPanelSection.Inspection);
        state.Activate(WorldPanelSection.Inspection);
        Assert.True(state.IsCollapsed);

        state.Activate(WorldPanelSection.Export);

        Assert.False(state.IsCollapsed);
        Assert.Equal(WorldPanelSection.Export, state.Selected);
    }

    /// <summary>The collapse arrow collapses an open pane once; a second request changes nothing.</summary>
    [Fact]
    public void The_collapse_arrow_collapses_once()
    {
        var state = new WorldPanelRailState();
        state.Activate(WorldPanelSection.Export);

        Assert.True(state.Collapse());
        Assert.False(state.Collapse());

        Assert.True(state.IsCollapsed);
        Assert.Null(state.Selected);
        Assert.False(state.IsShowing(WorldPanelSection.Export));

        state.Activate(WorldPanelSection.Export);
        Assert.True(state.IsShowing(WorldPanelSection.Export));
    }

    /// <summary>An inspected click switches an open pane to Inspection; the same section again is no change.</summary>
    [Fact]
    public void Reveal_switches_an_open_pane()
    {
        var state = new WorldPanelRailState();

        Assert.True(state.Reveal(WorldPanelSection.Inspection));
        Assert.False(state.Reveal(WorldPanelSection.Inspection));

        Assert.False(state.IsCollapsed);
        Assert.Equal(WorldPanelSection.Inspection, state.Selected);
    }

    /// <summary>
    ///     An inspected click on a collapsed pane leaves it collapsed (the user's choice) with nothing selected, so
    ///     the Export section, and any preview that depends on it, is not on screen.
    /// </summary>
    [Fact]
    public void Reveal_keeps_a_collapsed_pane_collapsed()
    {
        var state = new WorldPanelRailState();
        state.Activate(WorldPanelSection.Export);
        state.Collapse();

        Assert.True(state.Reveal(WorldPanelSection.Inspection));

        Assert.True(state.IsCollapsed);
        Assert.Null(state.Selected);
        Assert.Equal(WorldPanelSection.Inspection, state.Section);
        Assert.False(state.IsShowing(WorldPanelSection.Inspection));
        Assert.False(state.IsShowing(WorldPanelSection.Export));
    }

    /// <summary>
    ///     While an export's Live preview runs on the open Export section, an inspected click leaves the pane on Export;
    ///     without a preview it switches to Inspection. Near miss: holding the pane whenever Export is open, which would
    ///     hide every click's details behind a section that previews nothing.
    /// </summary>
    [Fact]
    public void RevealInspection_keeps_Export_only_while_a_preview_runs()
    {
        var state = new WorldPanelRailState();
        state.Activate(WorldPanelSection.Export);

        Assert.False(state.RevealInspection(exportPreviewRunning: true));
        Assert.True(state.IsShowing(WorldPanelSection.Export));

        Assert.True(state.RevealInspection(exportPreviewRunning: false));
        Assert.True(state.IsShowing(WorldPanelSection.Inspection));
    }

    /// <summary>
    ///     A preview flag never holds a pane that is not on Export: from Settings, or collapsed, the click moves the
    ///     section to Inspection as Reveal does, and a collapsed pane stays collapsed.
    /// </summary>
    [Fact]
    public void RevealInspection_holds_only_an_open_Export_section()
    {
        var fromSettings = new WorldPanelRailState();
        Assert.True(fromSettings.RevealInspection(exportPreviewRunning: true));
        Assert.True(fromSettings.IsShowing(WorldPanelSection.Inspection));

        var collapsed = new WorldPanelRailState();
        collapsed.Activate(WorldPanelSection.Export);
        collapsed.Collapse();
        Assert.True(collapsed.RevealInspection(exportPreviewRunning: true));
        Assert.True(collapsed.IsCollapsed);
        Assert.Equal(WorldPanelSection.Inspection, collapsed.Section);
    }

    /// <summary>A value outside the three sections is rejected and changes nothing.</summary>
    [Fact]
    public void An_undefined_section_is_rejected()
    {
        var state = new WorldPanelRailState();

        Assert.Throws<ArgumentOutOfRangeException>(() => state.Activate((WorldPanelSection)4));
        Assert.Throws<ArgumentOutOfRangeException>(() => state.Reveal((WorldPanelSection)(-1)));

        Assert.False(state.IsCollapsed);
        Assert.Equal(WorldPanelSection.Settings, state.Selected);
    }
}
