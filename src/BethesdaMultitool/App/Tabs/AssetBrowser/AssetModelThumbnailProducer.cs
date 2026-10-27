// SPDX-License-Identifier: 0BSD
using BethesdaMultitool.CLI.Rendering.Npc;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Diagnostics;
using Slfx77.Multitool.Core.Documents;

namespace BethesdaMultitool;

/// <summary>Captures Assets NIF tiles through the same native adapter and renderer as the selected preview.</summary>
/// <remarks>
/// Shared's gallery owns admission, bounded resident artwork and stale-publication checks. This producer
/// borrows that gallery's exact browse lease until its worker and native retirement drain. The capture
/// thread starts only on the first model request. Tiles are not persisted until this adapter can state
/// every external geometry, model-family and texture dependency for cross-session invalidation.
/// </remarks>
internal sealed class AssetModelThumbnailProducer : IAsyncDisposable
{
    private readonly Lazy<NativeCaptureWorker<AssetNode, AssetThumbnailResult>> _worker;

    /// <summary>Captures one source and output extent without opening files or allocating a graphics device.</summary>
    internal AssetModelThumbnailProducer(AssetBrowseSession source, int pixels)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentOutOfRangeException.ThrowIfLessThan(pixels, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(pixels, 1024);
        _worker = new(() => new NativeCaptureWorker<AssetNode, AssetThumbnailResult>(
            (node, token) => RenderCore(source, node, pixels, token),
            NpcNativeCapture12.RetryRetirementOnCurrentThread));
    }

    /// <summary>Runs on the gallery worker and returns pixels only after source-bound capture has retired.</summary>
    internal AssetThumbnailResult Render(AssetNode node, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        return _worker.Value.Render(node, token);
    }

    /// <summary>Called after gallery drain; a failed native release remains retryable on the same thread.</summary>
    public ValueTask DisposeAsync() => _worker.IsValueCreated ? _worker.Value.DisposeAsync() : ValueTask.CompletedTask;

    private static AssetThumbnailResult RenderCore(AssetBrowseSession source, AssetNode node, int pixels,
        CancellationToken token)
    {
        try
        {
            var prepared = AssetNifPreviewSource.Load(source, node, token);
            if (prepared.Scene is not { MeshParts.Count: > 0 } scene)
                return new(null, null, null, DocumentText.Resource("AssetPreview_NoModelGeometry"), false);
            var image = NpcNativeCapture12.CapturePreparedModel(scene, pixels, token);
            token.ThrowIfCancellationRequested();
            Logger.Instance.Info("[AssetBrowser] Native model tile captured: {0}, {1}px; graphics retired.",
                node.VirtualPath, pixels);
            return new(new RgbaThumbnail(image.Width, image.Height, image.Pixels), null, null,
                prepared.ExternalGeometry.IncompleteWarningMessage is { } warning ? DocumentText.Raw(warning) : null,
                false);
        }
        catch (Exception failure) when (failure is not OperationCanceledException and not OutOfMemoryException)
        {
            Logger.Instance.Warn("[AssetBrowser] Native model tile failed for {0}: {1}", node.VirtualPath, failure);
            return new(null, null, null, DocumentText.Resource("AssetGallery_ModelRenderFailed", failure.Message), false);
        }
    }
}
