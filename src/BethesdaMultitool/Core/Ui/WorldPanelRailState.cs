namespace BethesdaMultitool.Core.Ui;

/// <summary>A section of the Explore &gt; Maps right pane: one icon on its rail each, in this order top to bottom.</summary>
internal enum WorldPanelSection
{
    /// <summary>The active viewer's display settings (the palette icon).</summary>
    Settings,

    /// <summary>The map renderer’s performance controls.</summary>
    Performance,

    /// <summary>The clicked cell's or object's details (the pointer icon).</summary>
    Inspection,

    /// <summary>The active viewer's exports (the export arrow).</summary>
    Export
}

/// <summary>
///     The rule of the Maps right pane's icon rail (owner design of December 2, 2026, target 1), free of WinUI types
///     so it is tested for real: an icon opens the pane on its section; the open section's icon again, or the pane's
///     collapse arrow, collapses the pane to the rail alone; another icon switches section without collapsing. An icon
///     is drawn selected only while its section is on screen, so a collapsed pane selects none. The WinUI side is
///     <c>WorldPanelRailController</c>. Nothing is persisted: a new document starts open on Settings, as before.
/// </summary>
internal sealed class WorldPanelRailState
{
    /// <summary>The section the pane shows when open (kept while collapsed).</summary>
    public WorldPanelSection Section { get; private set; } = WorldPanelSection.Settings;

    /// <summary>Whether only the rail is on screen.</summary>
    public bool IsCollapsed { get; private set; }

    /// <summary>The icon drawn selected: the open section, or none while collapsed.</summary>
    public WorldPanelSection? Selected => IsCollapsed ? null : Section;

    /// <summary>Whether <paramref name="section" /> is on screen now (open and chosen).</summary>
    /// <param name="section">The section to test.</param>
    /// <returns>True only while the pane is open on that section.</returns>
    public bool IsShowing(WorldPanelSection section) => !IsCollapsed && Section == section;

    /// <summary>
    ///     A rail icon was invoked (click, Space or Enter): the open section's icon collapses the pane; any icon on a
    ///     collapsed pane opens it on that section; another icon switches section and keeps the pane open. Every call
    ///     changes the pane.
    /// </summary>
    /// <param name="section">The invoked icon's section.</param>
    /// <exception cref="ArgumentOutOfRangeException">The section is not defined.</exception>
    public void Activate(WorldPanelSection section)
    {
        Validate(section);
        if (IsShowing(section))
        {
            IsCollapsed = true;
            return;
        }

        Section = section;
        IsCollapsed = false;
    }

    /// <summary>The pane's collapse arrow: leaves the rail alone on screen, with no icon selected.</summary>
    /// <returns>True when the pane was open; false (no change) when it was already collapsed.</returns>
    public bool Collapse()
    {
        if (IsCollapsed)
        {
            return false;
        }

        IsCollapsed = true;
        return true;
    }

    /// <summary>
    ///     The app moved the pane to a section on its own (an inspected click goes to Inspection, a reset to
    ///     Settings): an open pane switches; a collapsed pane stays collapsed, the user's choice, with no icon
    ///     selected, and the next icon the user invokes opens it on that icon's section.
    /// </summary>
    /// <param name="section">The section to show.</param>
    /// <returns>True when the section changed; false when it already was <paramref name="section" />.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The section is not defined.</exception>
    public bool Reveal(WorldPanelSection section)
    {
        Validate(section);
        if (Section == section)
        {
            return false;
        }

        Section = section;
        return true;
    }

    /// <summary>
    ///     An inspected click moves the pane to Inspection as <see cref="Reveal" /> does, except while the open Export
    ///     section runs an export's Live preview: the pane then stays on Export, since the owner's design keeps it on the
    ///     chosen item until the user changes it, and the click's details wait in Inspection for the user to open it.
    /// </summary>
    /// <param name="exportPreviewRunning">Whether an export's Live preview is on in the view now.</param>
    /// <returns>True when the section changed.</returns>
    public bool RevealInspection(bool exportPreviewRunning)
    {
        if (exportPreviewRunning && IsShowing(WorldPanelSection.Export))
        {
            return false;
        }

        return Reveal(WorldPanelSection.Inspection);
    }

    /// <summary>Rejects a value outside the three sections.</summary>
    /// <param name="section">The requested section.</param>
    /// <exception cref="ArgumentOutOfRangeException">The section is not defined.</exception>
    private static void Validate(WorldPanelSection section)
    {
        if (!Enum.IsDefined(section))
        {
            throw new ArgumentOutOfRangeException(nameof(section), section, "Unknown world panel section.");
        }
    }
}
