using System.Globalization;
using System.Xml.Linq;
using BethesdaMultitool.Core.Localization;
using BethesdaMultitool.Core.Ui;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Ui;

/// <summary>
///     The F1 shortcuts reference.
///     <para>
///         Previously covered by asserting that particular <c>new("World Viewer — 3D", "R", …)</c>
///         literals still appeared in the dialog's source. That caught a deleted row and nothing
///         else: a chord listed twice with contradictory descriptions, a blank action, or a row
///         whose group heading had drifted by one character all read as fine.
///     </para>
/// </summary>
public class KeyboardShortcutRegistryTests
{
    [Fact]
    public void ForDisplay_UsesLocalizedGroupAndActionForEveryRowWithoutChangingChords()
    {
        var culture = CultureInfo.GetCultureInfo("en-US");
        var english = KeyboardShortcutRegistry.ForDisplay(ApplicationStrings.Create(culture));
        var pseudo = KeyboardShortcutRegistry.ForDisplay(ApplicationStrings.Create(culture, pseudoLocalize: true));

        Assert.Equal(KeyboardShortcutRegistry.All, english);
        Assert.Equal(english.Count, pseudo.Count);
        Assert.Equal(english.Select(row => row.Keys), pseudo.Select(row => row.Keys));
        Assert.Equal(english.Select(row => row.Group).Distinct().Count(), pseudo.Select(row => row.Group).Distinct().Count());
        for (int index = 0; index < english.Count; index++)
        {
            Assert.DoesNotContain("KeyboardShortcut_", english[index].Group, StringComparison.Ordinal);
            Assert.DoesNotContain("KeyboardShortcut_", english[index].Action, StringComparison.Ordinal);
            Assert.NotEqual(english[index].Group, pseudo[index].Group);
            Assert.NotEqual(english[index].Action, pseudo[index].Action);
        }
    }

    [Fact]
    public void All_IsNotEmpty()
    {
        Assert.NotEmpty(KeyboardShortcutRegistry.All);
    }

    /// <summary>
    ///     Two rows claiming the same chord in the same area is a contradiction the reader cannot
    ///     resolve — one of them is wrong.
    /// </summary>
    [Fact]
    public void All_HasNoDuplicateChordWithinAGroup()
    {
        var duplicates = KeyboardShortcutRegistry.All
            .GroupBy(s => (s.Group, s.Keys))
            .Where(g => g.Count() > 1)
            .Select(g => $"{g.Key.Group}: {g.Key.Keys} ×{g.Count()}")
            .ToList();

        Assert.True(duplicates.Count == 0,
            "Duplicate chords within a group:" + Environment.NewLine + "  "
            + string.Join(Environment.NewLine + "  ", duplicates));
    }

    [Fact]
    public void All_HaveNonBlankGroupKeysAndAction()
    {
        var blank = KeyboardShortcutRegistry.All
            .Where(s => string.IsNullOrWhiteSpace(s.Group)
                        || string.IsNullOrWhiteSpace(s.Keys)
                        || string.IsNullOrWhiteSpace(s.Action))
            .Select(s => $"({s.Group}|{s.Keys}|{s.Action})")
            .ToList();

        Assert.True(blank.Count == 0,
            "Rows with a blank field: " + string.Join(", ", blank));
    }

    /// <summary>
    ///     The dialog groups by heading and renders each group once, so a group's rows must be
    ///     contiguous — an interleaved row would silently vanish into the earlier group.
    /// </summary>
    [Fact]
    public void All_KeepsEachGroupsRowsContiguous()
    {
        var seen = new List<string>();
        string? current = null;
        foreach (var shortcut in KeyboardShortcutRegistry.All)
        {
            if (shortcut.Group == current)
            {
                continue;
            }

            Assert.False(seen.Contains(shortcut.Group),
                $"Group `{shortcut.Group}` resumes after another group's rows.");
            seen.Add(shortcut.Group);
            current = shortcut.Group;
        }
    }

    [Fact]
    public void ForGroup_ReturnsOnlyThatGroupsRows_InDisplayOrder()
    {
        var rows = KeyboardShortcutRegistry.ForGroup(KeyboardShortcutRegistry.WorldViewer3DGroup);

        Assert.NotEmpty(rows);
        Assert.All(rows, r => Assert.Equal(KeyboardShortcutRegistry.WorldViewer3DGroup, r.Group));
        Assert.Equal(
            KeyboardShortcutRegistry.All
                .Where(s => s.Group == KeyboardShortcutRegistry.WorldViewer3DGroup),
            rows);
    }

    [Fact]
    public void ForGroup_UnknownHeading_IsEmpty()
    {
        Assert.Empty(KeyboardShortcutRegistry.ForGroup("No Such Group"));
    }

    /// <summary>
    ///     The 3D viewer's shortcuts are handled by a direct KeyDown switch rather than XAML
    ///     accelerators, so nothing structural links the two. This is what the registry's
    ///     "keep in sync with OnRenderPanelKeyDown" comment asks for, made checkable: every
    ///     single-letter chord the dialog advertises must appear as a key case in that handler.
    /// </summary>
    [Fact]
    public void WorldViewer3DShortcuts_AreHandledByTheRenderPanelKeyHandler()
    {
        var input = SourceContract.ReadAppSource("WorldView3DControl.Input.cs");

        var singleLetterChords = KeyboardShortcutRegistry
            .ForGroup(KeyboardShortcutRegistry.WorldViewer3DGroup)
            .Select(s => s.Keys)
            .Where(k => k.Length == 1 && char.IsAsciiLetterUpper(k[0]))
            .Distinct(StringComparer.Ordinal)
            .ToList();

        Assert.NotEmpty(singleLetterChords);

        var missing = singleLetterChords
            .Where(chord => !input.Contains($"VirtualKey.{chord}", StringComparison.Ordinal))
            .ToList();

        Assert.True(missing.Count == 0,
            "The F1 dialog advertises chords the 3D key handler never handles: "
            + string.Join(", ", missing));
    }

    /// <summary>
    ///     The R reset-view chord is documented in both viewers, and both handle it directly.
    ///     It has regressed before, which is why it is called out by name.
    /// </summary>
    [Theory]
    [InlineData("World Viewer — 3D")]
    [InlineData("World Viewer — 2D Map")]
    public void ResetViewChord_IsDocumentedForBothViewers(string group)
    {
        var reset = KeyboardShortcutRegistry.ForGroup(group)
            .SingleOrDefault(s => s.Keys == "R");

        Assert.True(reset is not null, $"`{group}` does not document the R reset-view chord.");
        Assert.Contains("Reset view", reset.Action, StringComparison.Ordinal);
    }

    /// <summary>
    ///     The asset browser's two pane toggles are XAML accelerators scoped to the pane, so the
    ///     registry is the only place a reader learns them. Both chords must be listed under the
    ///     existing "Asset Browser" heading, each naming the pane it toggles.
    /// </summary>
    [Theory]
    [InlineData("Ctrl+Shift+T", "asset tree")]
    [InlineData("Ctrl+Shift+P", "preview")]
    public void AssetBrowserGroup_DocumentsThePaneToggles(string chord, string pane)
    {
        var rows = KeyboardShortcutRegistry.ForGroup("Asset Browser");

        var row = Assert.Single(rows, s => s.Keys == chord);
        Assert.Contains(pane, row.Action, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("hide", row.Action, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    ///     Open in Map Viewer has a chord, Ctrl+Shift+M, listed under the existing heading and wired to the pane's own
    ///     handler. ⛔ Control: the markup test below requires the accelerator and this row together.
    /// </summary>
    [Fact]
    public void AssetBrowserGroup_DocumentsOpenInMapViewer()
    {
        var row = Assert.Single(KeyboardShortcutRegistry.ForGroup("Asset Browser"), s => s.Keys == "Ctrl+Shift+M");

        Assert.Contains("Map Viewer", row.Action, StringComparison.Ordinal);
        var markup = XDocument.Parse(SourceContract.ReadAppSource("AssetBrowserTab.xaml"));
        var accelerator = Assert.Single(markup.Descendants(), element =>
            element.Name.LocalName == "KeyboardAccelerator" && (string?)element.Attribute("Key") == "M");
        Assert.Equal("OpenInMaps_Invoked", (string?)accelerator.Attribute("Invoked"));
        Assert.Contains("private void OpenInMaps_Invoked(", SourceContract.ReadAppSource("AssetBrowserTab.xaml.cs"),
            StringComparison.Ordinal);
    }

    /// <summary>
    ///     Back to quest has a chord, Alt+Left, listed under the existing heading (the Navigation group's own Alt+Left
    ///     is another area's) and wired to the pane's handler, which acts only while the button shows. ⛔ Control: the
    ///     markup test below requires the accelerator and this row together.
    /// </summary>
    [Fact]
    public void AssetBrowserGroup_DocumentsTheQuestReturn()
    {
        var row = Assert.Single(KeyboardShortcutRegistry.ForGroup("Asset Browser"), s => s.Keys == "Alt+Left");

        Assert.Contains("quest", row.Action, StringComparison.OrdinalIgnoreCase);
        var markup = XDocument.Parse(SourceContract.ReadAppSource("AssetBrowserTab.xaml"));
        var accelerator = Assert.Single(markup.Descendants(), element =>
            element.Name.LocalName == "KeyboardAccelerator" && (string?)element.Attribute("Key") == "Left");
        Assert.Equal("Menu", (string?)accelerator.Attribute("Modifiers"));
        Assert.Equal("QuestReturn_Invoked", (string?)accelerator.Attribute("Invoked"));
        Assert.Contains("private void QuestReturn_Invoked(", SourceContract.ReadAppSource("AssetBrowserTab.Explore.cs"),
            StringComparison.Ordinal);
    }

    /// <summary>
    ///     The asset browser's chords are XAML accelerators, so its rows must name exactly the
    ///     accelerators its markup declares. Explore owns source opening, so a leftover Ctrl+O row
    ///     advertises a chord nothing handles, and an accelerator without a row stays undocumented.
    /// </summary>
    [Fact]
    public void AssetBrowserGroup_MatchesItsMarkupAccelerators()
    {
        var markup = XDocument.Parse(SourceContract.ReadAppSource("AssetBrowserTab.xaml"));
        var declared = markup.Descendants()
            .Where(element => element.Name.LocalName == "KeyboardAccelerator")
            .Select(element => FormatChord((string?)element.Attribute("Modifiers"), (string?)element.Attribute("Key")))
            // Shared's layout and tree pane register these three (Ctrl+Shift+T, Ctrl+Shift+P and Alt+Up).
            .Concat(["Ctrl+Shift+T", "Ctrl+Shift+P", "Alt+Up"])
            .Order(StringComparer.Ordinal)
            .ToArray();
        var documented = KeyboardShortcutRegistry.ForGroup("Asset Browser")
            .Select(shortcut => shortcut.Keys)
            .Order(StringComparer.Ordinal)
            .ToArray();

        Assert.NotEmpty(declared);
        Assert.Equal(declared, documented);
    }

    /// <summary>
    ///     The Assets preview's legacy 3D viewer handles its pointer gestures and framing keys directly, so nothing
    ///     structural links them to the F1 rows: each row must name what its handler does. The only keys are R and Home,
    ///     both handled by OnRenderPanelKeyDown; the left button orbits, the middle and right buttons pan, the wheel zooms
    ///     and a double-click (OnRenderPanelDoubleTapped, attached to the render panel) frames the model as R does.
    ///     ⛔ Control: no other single-letter key is advertised.
    /// </summary>
    [Fact]
    public void AssetBrowser3DGroup_MatchesTheLegacyViewersHandlers()
    {
        var camera = SourceContract.ReadAppSource("BethesdaSceneViewerControl.Camera.cs");
        var keys = SourceContract.Extract(camera, "private void OnRenderPanelKeyDown(", "\n    }\n");
        var pointer = SourceContract.Extract(camera, "private void OnRenderPanelPointerPressed(", "\n    }\n");
        var wheel = SourceContract.Extract(camera, "private void OnRenderPanelPointerWheelChanged(", "\n    }\n");
        var doubleTap = SourceContract.Extract(camera, "private void OnRenderPanelDoubleTapped(", "\n    }\n");
        var rows = KeyboardShortcutRegistry.ForGroup(KeyboardShortcutRegistry.AssetBrowser3DGroup);

        var frame = Assert.Single(rows, row => !row.Keys.Contains("drag", StringComparison.OrdinalIgnoreCase) &&
                                                !row.Keys.Contains("wheel", StringComparison.OrdinalIgnoreCase) &&
                                                !row.Keys.Contains("click", StringComparison.OrdinalIgnoreCase));
        Assert.Equal("R / Home", frame.Keys);
        Assert.Contains("Frame", frame.Action, StringComparison.Ordinal);
        foreach (var key in frame.Keys.Split(" / "))
        {
            Assert.Contains("VirtualKey." + key, keys, StringComparison.Ordinal);
        }

        Assert.Equal("Orbit", Assert.Single(rows, row => row.Keys == "Mouse drag").Action);
        Assert.Equal("Pan", Assert.Single(rows, row => row.Keys == "Middle or right drag").Action);
        Assert.Equal("Zoom", Assert.Single(rows, row => row.Keys == "Mouse wheel").Action);
        Assert.Equal(frame.Action, Assert.Single(rows, row => row.Keys == "Double-click").Action);
        SourceContract.AssertOrder(pointer, "IsLeftButtonPressed: true } => BethesdaSceneViewerPointerGesture.Orbit",
            "IsMiddleButtonPressed: true } or { IsRightButtonPressed: true } =>", "BethesdaSceneViewerPointerGesture.Pan");
        Assert.Contains("_camera.Zoom(", wheel, StringComparison.Ordinal);
        Assert.Contains("FrameScene(", doubleTap, StringComparison.Ordinal);
        Assert.Contains("RenderPanel.DoubleTapped += OnRenderPanelDoubleTapped;",
            SourceContract.ReadAppSource("BethesdaSceneViewerControl.Lifecycle.cs"), StringComparison.Ordinal);
        Assert.Equal(5, rows.Count);
    }

    [Fact]
    public void HelpGroup_DocumentsF1Itself()
    {
        Assert.Contains(KeyboardShortcutRegistry.All,
            s => s.Keys == "F1" && s.Action.Contains("shortcut", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Spells a XAML accelerator the way the registry writes chords, for example Ctrl+Shift+T.</summary>
    /// <param name="modifiers">The accelerator's comma-separated VirtualKeyModifiers, if any.</param>
    /// <param name="key">The accelerator's VirtualKey name.</param>
    /// <returns>The chord in registry notation.</returns>
    private static string FormatChord(string? modifiers, string? key)
    {
        var parts = (modifiers ?? string.Empty)
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(modifier => modifier switch
            {
                "Control" => "Ctrl",
                "Menu" => "Alt",
                _ => modifier
            })
            .Append(key ?? string.Empty);
        return string.Join('+', parts);
    }
}