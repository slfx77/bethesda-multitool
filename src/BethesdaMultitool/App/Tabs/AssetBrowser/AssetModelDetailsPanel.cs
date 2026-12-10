using System.Text;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.Formats.Nif.Materials;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Vfs;
using BethesdaMultitool.Localization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Slfx77.Multitool.Core.Localization;
using Windows.Storage.Pickers;
using WinRT.Interop;

namespace BethesdaMultitool;

/// <summary>
///     The Model details expander under the Assets preview's 3D view (<see cref="AssetNifPreview" />): the model's form,
///     blocks, versions and size, its block types, the texture sources the preview read, and texture sources of the
///     person's choosing.
///     <para>
///         Shown only for a NIF whose scene the preview published, never for a mesh recovered from a memory dump (read as
///         geometry, with no NIF header): the tab hands it the published preview (<see cref="Show" />) and hides it with
///         the mesh (<see cref="Hide" />). The form is the Format column's text when the source's header census knows the
///         model (<see cref="AssetConsoleFormats.Text" />), else the same rule over the header read for the preview. Every
///         texture source is named inside the opened source (<see cref="SourcePathDisplay" />, look 111's D6), the whole
///         list in the line's tooltip.
///     </para>
///     <para>
///         Texture sources of the person's choosing (archives or folders, separated by semicolons; Archive… and Folder…
///         append one) take effect on Apply, which parses the box here, on the window's thread
///         (<see cref="NifTextureSourcePathText.ParseOverride" />), into <see cref="AppliedOverride" /> and asks the tab to
///         load the preview again; the tab reads <see cref="AppliedOverride" /> before its load leaves the thread. Use
///         automatic textures empties both. The choice is the preview's only: tiles, stored model thumbnails and
///         <c>render model</c> keep the automatic sources. It lasts while the source is open; a new source clears it
///         (<see cref="ClearOverride" />). A model read inside a disc or installer image refuses it, and the panel's line
///         says so. Its one status setter is <see cref="SetModelStatus" />. Use on the UI thread.
///     </para>
/// </summary>
internal sealed class AssetModelDetailsPanel
{
    private const string FormatKey = "AssetModel_Format";
    private const string BlocksKey = "AssetModel_Blocks";
    private const string VersionsKey = "AssetModel_Versions";
    private const string SizeKey = "AssetModel_Size";
    private const string StillPlantKey = "Viewer_StarfieldNoWind";
    private const string TextureSourcesKey = "AssetModel_TextureSources";
    private const string NoTextureSourcesKey = "AssetModel_TextureSourcesNone";
    private const string RefusedKey = "AssetModel_TextureOverrideRefused";

    /// <summary>What separates the sources in the box and on the line, as NifTextureSourcePathText writes them.</summary>
    private const string Separator = "; ";

    private readonly Func<string?> _sourcePath;
    private readonly Func<AssetNode, AssetConsoleFormat> _censusFormat;
    private readonly Action _reload;
    private readonly Func<Task<string?>> _pickFolder;

    /// <summary>Shows nothing until <see cref="Show" />; applies no texture source of its own.</summary>
    /// <param name="sourcePath">The opened source's full path, or null when none is open.</param>
    /// <param name="censusFormat">The Format column's value of a node, <see cref="AssetConsoleFormat.None" /> when unknown.</param>
    /// <param name="reload">Loads the previewed model again with <see cref="AppliedOverride" />.</param>
    /// <param name="pickFolder">The pane's folder picker; null when it was dismissed.</param>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    internal AssetModelDetailsPanel(Func<string?> sourcePath, Func<AssetNode, AssetConsoleFormat> censusFormat,
        Action reload, Func<Task<string?>> pickFolder)
    {
        ArgumentNullException.ThrowIfNull(sourcePath);
        ArgumentNullException.ThrowIfNull(censusFormat);
        ArgumentNullException.ThrowIfNull(reload);
        ArgumentNullException.ThrowIfNull(pickFolder);
        _sourcePath = sourcePath;
        _censusFormat = censusFormat;
        _reload = reload;
        _pickFolder = pickFolder;
    }

    // The pane's named controls, each under its name in AssetBrowserTab.xaml and required at creation.
    internal required Expander ModelDetails { get; init; }
    internal required TextBlock ModelInfoText { get; init; }
    internal required TextBlock ModelBlockTypesText { get; init; }
    internal required TextBlock ModelTextureSourcesText { get; init; }
    internal required TextBox TextureOverrideBox { get; init; }
    internal required TextBlock ModelStatusText { get; init; }

    /// <summary>
    ///     The texture sources Apply parsed from the box, looked in before the automatic ones by the next preview load;
    ///     null for the automatic sources alone.
    /// </summary>
    internal string[]? AppliedOverride { get; private set; }

    /// <summary>
    ///     Fills the expander from a published preview and shows it; hides it for no details, a model without a scene or a
    ///     mesh recovered from a memory dump.
    /// </summary>
    /// <param name="node">The node whose scene was published.</param>
    /// <param name="details">Its preview's details; null for any preview but a NIF's.</param>
    internal void Show(AssetNode node, AssetNifPreview? details)
    {
        ArgumentNullException.ThrowIfNull(node);
        if (details is null || node.IsRecoveredRuntimeMesh || details.Build.Scene is not { } scene)
        {
            Hide();
            return;
        }

        var census = _censusFormat(node);
        var format = census != AssetConsoleFormat.None ? census : details.HeaderFormat;
        var info = details.Info;
        var stillPlant = StarfieldBlenderParameterMap.HasStillPlant(scene.MeshParts.Select(static part => part.Submesh));
        RuntimeLocalization.Bind(ModelInfoText, TextBlock.TextProperty,
            catalog => InfoText(catalog, format, info, stillPlant));
        RuntimeLocalization.SetRaw(ModelBlockTypesText, TextBlock.TextProperty,
            info is null ? string.Empty : string.Join(", ", info.BlockTypeNames));

        var root = _sourcePath();
        var sources = details.TextureSources.Select(source => SourcePathDisplay.Shorten(source, root)).ToArray();
        if (sources.Length == 0)
        {
            RuntimeLocalization.SetText(ModelTextureSourcesText, NoTextureSourcesKey);
            ToolTipService.SetToolTip(ModelTextureSourcesText, null);
        }
        else
        {
            var line = string.Join(Separator, sources);
            RuntimeLocalization.Bind(ModelTextureSourcesText, TextBlock.TextProperty,
                catalog => catalog.Format(TextureSourcesKey, line));
            ToolTipService.SetToolTip(ModelTextureSourcesText, string.Join(Environment.NewLine, sources));
        }

        if (details.TextureOverrideRefused)
        {
            SetModelStatus(static catalog => catalog.GetString(RefusedKey));
        }
        else
        {
            SetModelStatus(static _ => string.Empty);
        }

        ModelDetails.Visibility = Visibility.Visible;
    }

    /// <summary>Collapses the expander and empties its lines; the texture sources of the person's choosing stay.</summary>
    internal void Hide()
    {
        ModelDetails.Visibility = Visibility.Collapsed;
        RuntimeLocalization.SetRaw(ModelInfoText, TextBlock.TextProperty, string.Empty);
        RuntimeLocalization.SetRaw(ModelBlockTypesText, TextBlock.TextProperty, string.Empty);
        RuntimeLocalization.SetRaw(ModelTextureSourcesText, TextBlock.TextProperty, string.Empty);
        ToolTipService.SetToolTip(ModelTextureSourcesText, null);
        SetModelStatus(static _ => string.Empty);
    }

    /// <summary>A new source: the texture sources of the person's choosing are dropped and the box emptied.</summary>
    internal void ClearOverride()
    {
        AppliedOverride = null;
        TextureOverrideBox.Text = string.Empty;
        SetModelStatus(static _ => string.Empty);
    }

    /// <summary>Apply: parses the box here, on the window's thread, and loads the preview again with what it holds.</summary>
    internal void Apply()
    {
        AppliedOverride = NifTextureSourcePathText.ParseOverride(TextureOverrideBox.Text);
        _reload();
    }

    /// <summary>Use automatic textures: empties the box and loads the preview again with the automatic sources.</summary>
    internal void UseAutomatic()
    {
        AppliedOverride = null;
        TextureOverrideBox.Text = string.Empty;
        _reload();
    }

    /// <summary>Archive…: picks a BSA or BA2 and appends it to the box; Apply takes it.</summary>
    /// <returns>Completion after the picker closed; a picker failure is stated on the panel's line and logged.</returns>
    internal Task AddArchiveAsync() => AppendPickedAsync(PickArchiveAsync);

    /// <summary>Folder…: picks a folder and appends it to the box; Apply takes it.</summary>
    /// <returns>Completion after the picker closed; a picker failure is stated on the panel's line and logged.</returns>
    internal Task AddFolderAsync() => AppendPickedAsync(_pickFolder);

    /// <summary>Appends what a picker returned, after a separator when the box already holds a source.</summary>
    /// <param name="pick">The picker; null when it was dismissed.</param>
    private async Task AppendPickedAsync(Func<Task<string?>> pick)
    {
        try
        {
            if (await pick() is not { Length: > 0 } path)
            {
                return;
            }

            var text = TextureOverrideBox.Text.Trim().TrimEnd(';').TrimEnd();
            TextureOverrideBox.Text = text.Length == 0 ? path : text + Separator + path;
        }
        catch (Exception failure) when (failure is not OutOfMemoryException)
        {
            // The line names files inside the opened source only; the log keeps the reason whole.
            Logger.Instance.Warn("[AssetBrowser] Texture source picker failed: {0}", failure.Message);
            var shown = SourcePathDisplay.Shorten(failure.Message, _sourcePath());
            SetModelStatus(_ => shown);
        }
    }

    /// <summary>The model's lines: its form, blocks, versions and size, and the still Starfield plant's line.</summary>
    private static string InfoText(IStringCatalog catalog, AssetConsoleFormat format, NifViewerInfo? info,
        bool stillPlant)
    {
        var text = new StringBuilder();
        if (format != AssetConsoleFormat.None)
        {
            text.AppendLine(catalog.Format(FormatKey, AssetConsoleFormats.Text(format, catalog)));
        }

        if (info is not null)
        {
            text.AppendLine(catalog.Format(BlocksKey, info.BlockCount));
            text.AppendLine(catalog.Format(VersionsKey, info.BsVersion, info.UserVersion));
            text.AppendLine(catalog.Format(SizeKey, AssetGalleryCells.Size(info.FileSize, catalog)));
        }

        if (stillPlant)
        {
            text.AppendLine(catalog.GetString(StillPlantKey));
        }

        return text.ToString().TrimEnd();
    }

    /// <summary>The panel's one status setter: its result line, written again when the display language changes.</summary>
    /// <param name="render">The line from the display catalog.</param>
    private void SetModelStatus(Func<IStringCatalog, string> render) =>
        RuntimeLocalization.Bind(ModelStatusText, TextBlock.TextProperty, render);

    /// <summary>Shows the file picker for a texture archive, a BSA or BA2.</summary>
    /// <returns>The archive's path, or null when the picker was dismissed.</returns>
    private static async Task<string?> PickArchiveAsync()
    {
        var picker = new FileOpenPicker { SuggestedStartLocation = PickerLocationId.DocumentsLibrary };
        picker.FileTypeFilter.Add(".bsa");
        picker.FileTypeFilter.Add(".ba2");
        InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(FalloutApp.Current.MainWindow));
        var file = await picker.PickSingleFileAsync();
        return file?.Path;
    }
}
