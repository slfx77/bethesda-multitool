using System.Runtime.ExceptionServices;
using Slfx77.Multitool.Core.Media;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.WinUI.Direct3D12.Scenes;

namespace BethesdaMultitool;

/// <summary>The one acquire-and-capture route every window-free native capture in this application takes.</summary>
/// <remarks>
///     <para>
///         Inputs are acquired through <see cref="NativeSceneInput.CreateInSourceCoordinates(ModelDocument, int, IAsyncDisposable, NativeSceneDepthFormat, NativeSceneDisplayBlends)" />, as the Shared world
///         presenter acquires a composed world scene (foundation 04edf8e0): the document's units and basis are retained,
///         never normalized, and cameras and queries are supplied in the document's own coordinates. The legacy
///         constructor differs only in its units/basis admission guard (it refuses a document whose units are not one
///         meter or whose basis is not the legacy one); neither route rescales or re-bases geometry, so a document the
///         guard admits renders identically either way, and a classic world document (Daggerfall's 1/10,240 m units, for
///         one) is admitted only this way.
///     </para>
///     <para>
///         Each capture owns one <see cref="NativeSceneCapture" /> (its own hardware device on its own thread) and
///         retires it before the pixels are returned; a capture failure and a retirement failure are reported together.
///     </para>
/// </remarks>
internal static class NativeOffscreenCapture
{
    /// <summary>Adopts an already acquired source owner into a source-coordinate input, releasing it when adoption fails.</summary>
    /// <param name="scene">The immutable admitted document, used directly; its default scene is prepared.</param>
    /// <param name="sourceOwner">An optional source lease the input retains until native retirement.</param>
    /// <returns>One native-owned input, including ownership of the lease.</returns>
    /// <exception cref="ArgumentNullException">The document is null; a lease is released first.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The default scene index is invalid; a lease is released first.</exception>
    internal static async Task<NativeSceneInput> AdoptInSourceCoordinatesAsync(ModelDocument scene,
        IAsyncDisposable? sourceOwner)
    {
        try
        {
            return NativeSceneInput.CreateInSourceCoordinates(scene, scene.DefaultSceneIndex, sourceOwner);
        }
        catch
        {
            if (sourceOwner is not null) await sourceOwner.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    /// <summary>
    ///     Adopts an already acquired source owner into a source-coordinate input drawn with an application draw route (the
    ///     classic world capture's palette light route, as Explore &gt; Maps' presenter draws it) and the presenter's
    ///     display-blend declaration, releasing the owner when adoption fails.
    /// </summary>
    /// <param name="scene">The immutable admitted document, used directly; its default scene is prepared.</param>
    /// <param name="sourceOwner">An optional source lease the input retains until native retirement.</param>
    /// <param name="drawRouteFactory">Creates the route for exactly <paramref name="scene" />; Shared owns each route.</param>
    /// <param name="displayBlends">The declaration for exactly <paramref name="scene" />'s default scene, or null.</param>
    /// <returns>One native-owned input, including ownership of the lease.</returns>
    /// <exception cref="ArgumentNullException">The document or factory is null; a lease is released first.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The default scene index is invalid; a lease is released first.</exception>
    /// <exception cref="ArgumentException">The declaration belongs to another document or scene; a lease is released first.</exception>
    internal static async Task<NativeSceneInput> AdoptInSourceCoordinatesAsync(ModelDocument scene,
        IAsyncDisposable? sourceOwner, Func<INativeSceneDrawRoute> drawRouteFactory,
        NativeSceneDisplayBlends? displayBlends)
    {
        try
        {
            // The presenter options' routed input (linear light, no schedule, the default depth, no application
            // textures); with no declaration it holds the values the four-argument overload gave.
            return NativeSceneInput.CreateInSourceCoordinates(scene, drawRouteFactory, scene.DefaultSceneIndex,
                NativeSceneColorDomain.LinearLightSrgb, sourceOwner, null, NativeSceneDepthFormat.D32Float, null,
                displayBlends);
        }
        catch
        {
            if (sourceOwner is not null) await sourceOwner.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    /// <summary>Returns owned pixels only after native retirement, preserving capture and cleanup failures together.</summary>
    /// <param name="acquire">
    ///     The input factory, invoked by native preparation; it should go through
    ///     <see cref="AdoptInSourceCoordinatesAsync(ModelDocument, IAsyncDisposable)" /> or
    ///     <see cref="AdoptInSourceCoordinatesAsync(ModelDocument, IAsyncDisposable, Func{INativeSceneDrawRoute}, NativeSceneDisplayBlends)" />.
    /// </param>
    /// <param name="request">Fixed bounded output, camera, appearance, and allocation policy.</param>
    /// <param name="token">Cooperative cancellation; disposal itself is not canceled.</param>
    /// <returns>The detached RGBA image after successful capture-owner disposal.</returns>
    /// <exception cref="AggregateException">Both the capture and the retirement failed.</exception>
    internal static async Task<DecodedImage> CaptureAsync(Func<CancellationToken, Task<NativeSceneInput>> acquire,
        NativeSceneCaptureRequest request, CancellationToken token)
    {
        var capture = new NativeSceneCapture();
        DecodedImage? image = null;
        Exception? failure = null;
        try
        {
            image = await capture.CaptureAsync(acquire, request, token).ConfigureAwait(false);
        }
        catch (Exception exception)
        {
            failure = exception;
        }

        try
        {
            await capture.DisposeAsync().ConfigureAwait(false);
        }
        catch (Exception cleanup)
        {
            if (failure is null) throw;
            throw new AggregateException("Native capture and retirement both failed.", failure, cleanup);
        }

        if (failure is not null) ExceptionDispatchInfo.Capture(failure).Throw();
        return image ?? throw new InvalidOperationException("Native capture completed without pixels.");
    }
}
