// SPDX-License-Identifier: 0BSD
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Animation;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;

namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>Loads an explicitly selected family animation for the detached Assets model scene.</summary>
internal static class AssetNifModelAnimation
{
    /// <summary>Selects an exact catalog path, relative to either the source or the model family.</summary>
    /// <remarks>A matching filename elsewhere is never a fallback. Duplicate identities are refused.</remarks>
    internal static NifModelFamilyAnimationAsset Select(BethesdaViewerScene scene, string selector)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ValidateSelector(selector);
        var normalized = selector.Replace('/', '\\');
        var matches = scene.ModelFamilyAnimations?.Animations.Where(asset =>
            asset.VirtualPath.Equals(normalized, StringComparison.OrdinalIgnoreCase) ||
            asset.RelativePath.Equals(normalized, StringComparison.OrdinalIgnoreCase)).ToArray();
        return matches is { Length: 1 } ? matches[0] : throw new InvalidDataException(
            $"The animation path is absent or ambiguous in this model's family: {selector}");
    }

    /// <summary>Rejects traversal, rooted paths and non-KF requests before opening a source.</summary>
    internal static void ValidateSelector(string selector)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(selector);
        var parts = selector.Replace('/', '\\').Split('\\');
        if (selector.Length > 4096 || selector.Contains(':') ||
            parts.Any(part => part.Length == 0 || part is "." or "..") ||
            !Path.GetExtension(parts[^1]).Equals(".kf", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Select an exact relative KF path without dot or empty components.", nameof(selector));
    }

    /// <summary>Reopens the model's original winning source and binds one catalogued KF without mutating the scene.</summary>
    /// <param name="scene">The prepared scene that owns the selected animation catalog.</param>
    /// <param name="modelSource">Winning physical source returned by <see cref="AssetNifPreviewSource.Load(AssetBrowseSession, AssetNode, CancellationToken, out string, out string)"/>.</param>
    /// <param name="asset">An unchanged entry from that scene's catalog.</param>
    /// <param name="token">Selection/source retirement cancellation.</param>
    /// <returns>Detached clips and binding diagnostics; publication belongs to the caller.</returns>
    internal static BethesdaViewerKfBindingResult Load(BethesdaViewerScene scene, string modelSource,
        NifModelFamilyAnimationAsset asset, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(asset);
        token.ThrowIfCancellationRequested();
        if (scene.ModelFamilyAnimations?.Animations.Contains(asset) != true)
            throw new ArgumentException("The animation does not belong to this scene's catalog.", nameof(asset));
        if (string.IsNullOrWhiteSpace(modelSource) || !Path.IsPathFullyQualified(modelSource))
            throw new ArgumentException("The model's winning physical source is unavailable.", nameof(modelSource));

        using var browser = Directory.Exists(modelSource)
            ? NifBrowserService.CreateFromDirectory(modelSource)
            : NifBrowserService.CreateFromBsa(modelSource);
        // The existing reader revalidates the exact source and size and bounds allocation to 64 MiB.
        var bytes = browser.ReadModelFamilyAnimationData(asset, token);
        token.ThrowIfCancellationRequested();
        var result = BethesdaViewerKfAnimationBinder.ParseAndBind(bytes, scene, asset.RelativePath);
        token.ThrowIfCancellationRequested();
        return result;
    }
}
