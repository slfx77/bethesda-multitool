using BethesdaMultitool.Core.Formats.Nif.Rendering;

namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>
///     An Assets model preview with what its Model details expander shows beside the scene
///     (<see cref="AssetNifPreviewSource.LoadWithDetails" />), all from the one bounded read of the model.
/// </summary>
/// <param name="Build">The prepared scene and its diagnostics, as <see cref="AssetNifPreviewSource.Load(AssetBrowseSession, AssetNode, CancellationToken)" /> returns them.</param>
/// <param name="Info">
///     The model's header (<see cref="NifBrowserService.GetNifInfo" />: blocks, versions, block types, size); null for a
///     mesh recovered from a memory dump, which is read as geometry and has no NIF header, or a header that did not parse.
/// </param>
/// <param name="TextureSources">
///     The texture sources the preview's reader was built with, in the order it looks in them: a person's chosen sources
///     first, then the ones found around the model; for a model read in place inside a container, that container. Empty
///     for a recovered runtime mesh.
/// </param>
internal sealed record AssetNifPreview(
    NifBrowserViewerSceneBuildResult Build,
    NifViewerInfo? Info,
    IReadOnlyList<string> TextureSources)
{
    /// <summary>
    ///     What the model's first bytes say about its form, by the Format column's rule
    ///     (<see cref="AssetConsoleFormats.Describe" />); <see cref="AssetConsoleFormat.None" /> when no header was read.
    /// </summary>
    internal AssetConsoleFormat HeaderFormat { get; init; }

    /// <summary>
    ///     Whether texture sources of the person's choosing were asked for and refused: the model is read in place inside a
    ///     container (<see cref="AssetNifModelSourceKind.MountedContainer" />), which takes its textures from that
    ///     container only, so the preview used the automatic sources.
    /// </summary>
    internal bool TextureOverrideRefused { get; init; }
}
