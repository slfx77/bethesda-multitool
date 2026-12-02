// SPDX-License-Identifier: 0BSD
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Animation;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;

namespace BethesdaMultitool;

public sealed partial class AssetBrowserTab
{
    /// <summary>Retains the current browse source through a bounded, cancelable animation read and bind.</summary>
    /// <remarks>
    ///     The viewer shows a failure's message (Viewer_ModelFamilyFailed); one that names a local file is passed on with
    ///     that file named inside the opened source (<see cref="ShownMessage" />, look 111's D6), the log keeping it whole.
    /// </remarks>
    private Task<BethesdaViewerKfBindingResult> LoadModelFamilyAnimationAsync(BethesdaViewerScene scene,
        NifModelFamilyAnimationAsset animation, CancellationToken token) => WithModelAnimationSourceAsync(scene,
            (source, ct) => AssetNifModelAnimation.Load(scene, source, animation, ct), token);

    private async Task<NifModelFamilyAnimationCatalog?> DiscoverModelFamilyAnimationsAsync(BethesdaViewerScene scene,
        CancellationToken token)
    {
        try
        {
            return await WithModelAnimationSourceAsync(scene,
                (source, ct) => AssetNifModelAnimation.Discover(scene, source, ct), token);
        }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            token.ThrowIfCancellationRequested();
            BethesdaMultitool.Core.Diagnostics.Logger.Instance.Warn("Asset HKX catalog unavailable: {0}", error.Message);
            return scene.ModelFamilyAnimations;
        }
    }

    private async Task<T> WithModelAnimationSourceAsync<T>(BethesdaViewerScene scene,
        Func<string, CancellationToken, T> read, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var snapshot = _sourceSnapshot;
        var source = _meshNifSource;
        if (_disposed || snapshot is null || source is null || !ReferenceEquals(scene, _meshViewer?.Scene))
            throw new OperationCanceledException("The selected model source has retired.", token);

        await using var lease = snapshot.AcquireLease();
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(token, snapshot.CancellationToken);
        try
        {
            return await Task.Run(() => read(source, cancellation.Token),
                cancellation.Token);
        }
        catch (Exception failure) when (failure is not OperationCanceledException and not OutOfMemoryException)
        {
            var shown = ShownMessage(failure.Message);
            if (string.Equals(shown, failure.Message, StringComparison.Ordinal))
                throw;
            throw new IOException(shown, failure);
        }
    }
}
