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
    private async Task<BethesdaViewerKfBindingResult> LoadModelFamilyAnimationAsync(BethesdaViewerScene scene,
        NifModelFamilyAnimationAsset animation, CancellationToken token)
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
            return await Task.Run(() => AssetNifModelAnimation.Load(scene, source, animation, cancellation.Token),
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
