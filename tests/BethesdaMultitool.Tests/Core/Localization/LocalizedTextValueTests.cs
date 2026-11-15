using System.Globalization;
using System.Text;
using System.Xml;
using BethesdaMultitool.Core.Localization;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Localization;

/// <summary>Protects live display-message ownership and the unchanged machine-culture boundary.</summary>
public sealed class LocalizedTextValueTests
{
    /// <summary>Rejects unsafe XML and ambiguous keys while leaving caller stream ownership intact.</summary>
    [Fact]
    public void ResourceReaderRejectsEntitiesAndDuplicateIdentifiers()
    {
        using var duplicate = new MemoryStream(Encoding.UTF8.GetBytes("<root><data name='Same'><value>A</value></data><data name='Same'><value>B</value></data></root>"));
        Assert.Throws<InvalidDataException>(() => EnglishResources.Read(duplicate));
        Assert.True(duplicate.CanRead);
        using var entities = new MemoryStream(Encoding.UTF8.GetBytes("<!DOCTYPE root [<!ENTITY x SYSTEM 'file:///private'>]><root><data name='Bad'><value>&x;</value></data></root>"));
        Assert.Throws<XmlException>(() => EnglishResources.Read(entities));
    }

    /// <summary>Checks the embedded fallback actually contains the live-settings and compound accessibility resources.</summary>
    [Fact]
    public void EmbeddedFallbackContainsRuntimeAndAccessibilityContracts()
    {
        Assert.Contains("layout", EnglishResources.All["Settings_Pseudo.Content"], StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("restart", EnglishResources.All["Settings_LanguageHelp.Text"], StringComparison.OrdinalIgnoreCase);
        Assert.NotEmpty(EnglishResources.All["Explore_SourcePath.[using:Microsoft.UI.Xaml.Automation]AutomationProperties.Name"]);
        Assert.NotEmpty(EnglishResources.All["Viewer_SelectNpc"]);
        Assert.NotEmpty(EnglishResources.All["ShadowkeyNative_CloseBlocked.Text"]);
        Assert.NotEmpty(EnglishResources.All["Shadowkey_Slots.[using:Microsoft.UI.Xaml.Automation]AutomationProperties.Name"]);
        Assert.NotEmpty(EnglishResources.All["Shadowkey_Frame.[using:Microsoft.UI.Xaml.Automation]AutomationProperties.Name"]);
        Assert.NotEmpty(EnglishResources.All["Shadowkey_Skin.[using:Microsoft.UI.Xaml.Automation]AutomationProperties.Name"]);
        Assert.NotEmpty(EnglishResources.All["NativeDocument_Status.[using:Microsoft.UI.Xaml.Automation]AutomationProperties.Name"]);
    }

    /// <summary>
    ///     The Diagnostics page's log row: the path line in both states and the two commands, each named for a screen reader,
    ///     authored without an em or en dash. ⛔ Control: the notes surfaces the log replaced left the catalog with them.
    /// </summary>
    /// <param name="key">The resource key.</param>
    [Theory]
    [InlineData("Diagnostics_LogFile")]
    [InlineData("Diagnostics_NoLogFile")]
    [InlineData("Diagnostics_LogPathCopied")]
    [InlineData("Button_DiagCopyLogPath.Content")]
    [InlineData("Button_DiagCopyLogPath.[using:Microsoft.UI.Xaml.Automation]AutomationProperties.Name")]
    [InlineData("Button_DiagOpenLog.Content")]
    [InlineData("Button_DiagOpenLog.[using:Microsoft.UI.Xaml.Automation]AutomationProperties.Name")]
    public void LogRowCaptionsAreAuthored(string key)
    {
        Assert.True(EnglishResources.All.TryGetValue(key, out var text), key);
        Assert.False(string.IsNullOrWhiteSpace(text), key);
        Assert.DoesNotContain((char)0x2014, text);
        Assert.DoesNotContain((char)0x2013, text);
        Assert.Contains("{0}", EnglishResources.All["Diagnostics_LogFile"], StringComparison.Ordinal);
        Assert.False(EnglishResources.All.ContainsKey("NativeDocument_Notes.[using:Microsoft.UI.Xaml.Automation]AutomationProperties.Name"));
        Assert.False(EnglishResources.All.ContainsKey("AssetPreview_MeshFormatNotes"));
    }

    /// <summary>
    ///     The map card, its Open in Map Viewer button, the status row's compact button and the gallery menu item: each is
    ///     authored, without an em or en dash, and formats with the arguments the pane passes; the short line under the
    ///     card (no 3D preview) takes none, so a placeholder in it throws here. ⛔ Control: the retired BoS level
    ///     preview's status texts left the catalog.
    /// </summary>
    /// <param name="key">The resource key.</param>
    /// <param name="arguments">How many format arguments the pane passes.</param>
    [Theory]
    [InlineData("AssetMapCard_Opens", 1)]
    [InlineData("AssetMapCard_Unavailable", 2)]
    [InlineData("AssetMapCard_UnavailableNoReason", 1)]
    [InlineData("AssetMapCard_NoModelPreview", 0)]
    [InlineData("AssetPreview_OpenInMaps.Content", 0)]
    [InlineData("AssetPreview_OpenInMaps.AutomationProperties.HelpText", 0)]
    [InlineData("AssetPreview_OpenInMaps.[using:Microsoft.UI.Xaml.Controls]ToolTipService.ToolTip", 0)]
    [InlineData("AssetPreview_OpenInMapsCompact.Content", 0)]
    [InlineData("AssetPreview_OpenInMapsCompact.AutomationProperties.HelpText", 0)]
    [InlineData("AssetPreview_OpenInMapsCompact.[using:Microsoft.UI.Xaml.Controls]ToolTipService.ToolTip", 0)]
    [InlineData("AssetGallery_OpenInMaps", 0)]
    public void MapCardCaptionsAreAuthoredAndFormat(string key, int arguments)
    {
        Assert.True(EnglishResources.All.TryGetValue(key, out var text), key);
        Assert.False(string.IsNullOrWhiteSpace(text), key);
        Assert.DoesNotContain((char)0x2014, text);
        Assert.DoesNotContain((char)0x2013, text);
        var values = Enumerable.Range(1, arguments).Select(static value => (object)("arg" + value)).ToArray();
        Assert.False(string.IsNullOrWhiteSpace(string.Format(CultureInfo.InvariantCulture, text, values)), key);
        Assert.DoesNotContain(EnglishResources.All.Keys, static candidate =>
            candidate.StartsWith("BosLevel_", StringComparison.Ordinal));
    }

    /// <summary>
    ///     SF-PLANTS-STILL: the Assets preview line and the Model Tools line that say a Starfield plant is drawn without
    ///     wind are authored, without an em or en dash, name the wind, and format with the arguments their callers pass
    ///     (the preview line the file name and the node count, the Model Tools line none), so a placeholder beyond them
    ///     throws here. ⛔ Control: the notes count the owner moved to the log stays out of the catalog.
    /// </summary>
    /// <param name="key">The resource key.</param>
    /// <param name="arguments">How many format arguments the caller passes.</param>
    [Theory]
    [InlineData("AssetPreview_MeshFormatNoWind", 2)]
    [InlineData("Viewer_StarfieldNoWind", 0)]
    public void StillPlantCaptionsAreAuthoredAndFormat(string key, int arguments)
    {
        Assert.True(EnglishResources.All.TryGetValue(key, out var text), key);
        Assert.False(string.IsNullOrWhiteSpace(text), key);
        Assert.DoesNotContain((char)0x2014, text);
        Assert.DoesNotContain((char)0x2013, text);
        Assert.Contains("wind", text, StringComparison.OrdinalIgnoreCase);
        var values = Enumerable.Range(1, arguments).Select(static value => (object)("arg" + value)).ToArray();
        Assert.False(string.IsNullOrWhiteSpace(string.Format(CultureInfo.InvariantCulture, text, values)), key);
        Assert.False(EnglishResources.All.ContainsKey("AssetPreview_MeshFormatNotes"));
    }

    /// <summary>
    ///     The two Open in Map Viewer buttons are captioned through RuntimeLocalization.Uid, whose binder (Shared's
    ///     LocalizationController.BindUid) binds every key under the prefix and resolves help text only as
    ///     "AutomationProperties.HelpText": a "[using:...]AutomationProperties.HelpText" key there would throw when the pane
    ///     loads. ⛔ Control: the shortcut button, bound explicitly and not by Uid, keeps the [using:] spelling.
    /// </summary>
    /// <param name="uid">The button's RuntimeLocalization.Uid.</param>
    [Theory]
    [InlineData("AssetPreview_OpenInMaps")]
    [InlineData("AssetPreview_OpenInMapsCompact")]
    public void OpenInMapsUidKeysUseTheSpellingsTheUidBinderResolves(string uid)
    {
        string[] expected =
            ["AutomationProperties.HelpText", "Content", "[using:Microsoft.UI.Xaml.Controls]ToolTipService.ToolTip"];

        var suffixes = EnglishResources.All.Keys
            .Where(key => key.StartsWith(uid + ".", StringComparison.Ordinal))
            .Select(key => key[(uid.Length + 1)..])
            .Order(StringComparer.Ordinal)
            .ToArray();

        Assert.Equal(expected, suffixes);
        Assert.True(EnglishResources.All.ContainsKey(
            "HelpShortcuts.[using:Microsoft.UI.Xaml.Automation]AutomationProperties.HelpText"));
    }

    /// <summary>
    ///     The "shown in the Maps view" line left the catalog with the owner's rule of 2026-10-27: outside an installed
    ///     game a map the Map Viewer opens is a card, and one it cannot open keeps its own preview. ⛔ Control: the status
    ///     row's compact button stays, for the Arena levels that keep their 3D preview (the owner's decision of
    ///     2026-10-28), and so do the card's captions.
    /// </summary>
    [Fact]
    public void TheRetiredMapLineLeftTheCatalog_AndTheCompactButtonStayed()
    {
        Assert.False(EnglishResources.All.ContainsKey("AssetPreview_ShownInMaps"));
        Assert.True(EnglishResources.All.ContainsKey("AssetPreview_OpenInMapsCompact.Content"));
        Assert.True(EnglishResources.All.ContainsKey("AssetPreview_OpenInMaps.Content"));
        Assert.True(EnglishResources.All.ContainsKey("AssetMapCard_Opens"));
        Assert.True(EnglishResources.All.ContainsKey("AssetMapCard_Unavailable"));
        Assert.True(EnglishResources.All.ContainsKey("AssetMapCard_UnavailableNoReason"));
    }

}
