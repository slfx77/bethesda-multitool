using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Thumbnails;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using Microsoft.UI.Dispatching;
using Windows.Graphics.Imaging;
using Windows.Storage;
using Windows.Storage.Streams;

namespace BethesdaMultitool;

/// <summary>
///     The app's one Viewer background state (Settings, Viewer background), for the live model previews and the
///     Settings card, on the UI thread. It owns the setting's store (<see cref="ViewerBackdropSettingsStore" />), the
///     setting the live views use (<see cref="Effective" />: the navy under any <c>FALLOUT_VIEWER_*</c> variable, the
///     rule tiles use) and the decoded picture (<see cref="Picture" />), decoded once per chosen file, off the UI
///     thread.
///     <para>
///         Read by exactly two places: the live frame (<c>BethesdaSceneViewerControl.RenderNativeFrame</c>) and the
///         Settings card. No tile, thumbnail, CLI or capture code names this type (ViewerBackdropReachTests).
///     </para>
/// </summary>
internal static class ViewerBackdropState
{
    private static readonly Logger Log = Logger.Instance;
    private static readonly bool DefaultEnvironment = NativeActorTilePersistencePolicy.HasDefaultEnvironment();
    private static readonly Lazy<ViewerBackdropSettingsStore> LazyStore = new(CreateStore);
    private static DispatcherQueue? _dispatcher;
    private static ViewerBackdrop _effective = ViewerBackdrop.Navy;
    private static ViewerBackdropPicture? _picture;
    private static string? _pictureFileName;
    private static ViewerBackdropImageProblem _problem;
    private static long _nextVersion;
    private static int _decodeGeneration;
    private static bool _decoding;

    /// <summary>Raised on the UI thread when what the live views draw may have changed.</summary>
    internal static event EventHandler? Changed;

    /// <summary>The setting's store; made, subscribed and loading on first use.</summary>
    internal static ViewerBackdropSettingsStore Store
    {
        get
        {
            EnsureStarted();
            return LazyStore.Value;
        }
    }

    /// <summary>What the live views draw: the navy until the load and under any FALLOUT_VIEWER_* variable.</summary>
    internal static ViewerBackdrop Effective
    {
        get
        {
            EnsureStarted();
            return _effective;
        }
    }

    /// <summary>The decoded picture when the image kind is in effect and was read; else null (navy shows).</summary>
    internal static ViewerBackdropPicture? Picture =>
        _effective.Kind == ViewerBackdropKind.Image ? _picture : null;

    /// <summary>Why the image kind shows the navy, for the card's warning; None otherwise.</summary>
    internal static ViewerBackdropImageProblem Problem =>
        _effective.Kind == ViewerBackdropKind.Image ? _problem : ViewerBackdropImageProblem.None;

    /// <summary>
    ///     Checks, decodes and copies a file the person chose into the app's folder, off the UI thread. On success the
    ///     decoded picture is kept, so saving the returned name draws it without a second decode.
    /// </summary>
    /// <param name="sourcePath">The chosen file.</param>
    /// <returns>The copy's name, or null with the reason.</returns>
    internal static async Task<(string? StoredName, ViewerBackdropImageProblem Problem)> AdoptImageAsync(
        string sourcePath)
    {
        ArgumentNullException.ThrowIfNull(sourcePath);
        EnsureStarted();
        var (name, picture, problem) = await Task.Run(() => CopyAsync(sourcePath));
        if (name is null || picture is null)
        {
            return (null, problem);
        }

        // Back on the UI thread (no ConfigureAwait(false) above): the saved name finds its picture ready.
        _decodeGeneration++;
        _decoding = false;
        _pictureFileName = name;
        _picture = picture;
        _problem = ViewerBackdropImageProblem.None;
        return (name, ViewerBackdropImageProblem.None);
    }

    /// <summary>Deletes every earlier copy in the app's folder but <paramref name="keep" />, off the UI thread.
    /// </summary>
    /// <param name="keep">The copy the setting now names.</param>
    /// <returns>Completion; failures are logged only.</returns>
    internal static Task RemoveOtherCopiesAsync(string keep) =>
        Task.Run(() =>
        {
            var folder = ViewerBackdropSettingsStore.ImageFolder();
            if (!Directory.Exists(folder))
            {
                return;
            }

            foreach (var path in Directory.EnumerateFiles(folder))
            {
                var name = Path.GetFileName(path);
                if (!ViewerBackdropImageRules.IsStoredFileName(name) ||
                    string.Equals(name, keep, StringComparison.Ordinal))
                {
                    continue;
                }

                try
                {
                    File.Delete(path);
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException)
                {
                    Log.Warn("[Settings] Viewer background: an earlier copy was not deleted: {0}", error.Message);
                }
            }
        });

    /// <summary>
    ///     The background pass failed to draw the picture (logged, one line per attempt): the picture is dropped, the
    ///     previews show the navy and the card says the image could not be drawn (its own problem, fix list S7). The
    ///     next choice of the image kind or of a file decodes and tries again (Apply). Called by the live
    ///     frame on the UI thread.
    /// </summary>
    /// <param name="error">The failure.</param>
    internal static void ReportDrawFailure(Exception error)
    {
        ArgumentNullException.ThrowIfNull(error);
        Log.Warn("[Settings] Viewer background: the picture could not be drawn; showing the navy: {0}", error.Message);
        _picture = null;
        _problem = ViewerBackdropImageProblem.DrawFailed;
        // Not raised inside the frame that failed: the next turn of the UI thread draws again.
        _dispatcher?.TryEnqueue(RaiseChanged);
    }

    /// <summary>Remembers the UI thread's dispatcher and starts the store's load, once.</summary>
    private static void EnsureStarted()
    {
        _dispatcher ??= DispatcherQueue.GetForCurrentThread();
        _ = LazyStore.Value;
    }

    private static ViewerBackdropSettingsStore CreateStore()
    {
        var store = ViewerBackdropSettingsStore.ForApplication();
        store.Changed += OnStoreChanged;
        _ = store.LoadAsync();
        return store;
    }

    /// <summary>The store's change, on whatever thread raised it; applied on the UI thread.</summary>
    private static void OnStoreChanged(object? sender, ViewerBackdrop stored)
    {
        _dispatcher?.TryEnqueue(() => Apply(stored));
    }

    /// <summary>
    ///     Applies a stored change on the UI thread. The image kind decodes its file when it names another file than
    ///     the one held, or when no picture is held and no decode runs (after a missing file, a refused decode or a
    ///     failed draw: choosing the image again tries again).
    /// </summary>
    private static void Apply(ViewerBackdrop stored)
    {
        _effective = ViewerBackdrop.ForEnvironment(stored, DefaultEnvironment);
        if (_effective is { Kind: ViewerBackdropKind.Image, ImageFileName: { } fileName } &&
            (!string.Equals(fileName, _pictureFileName, StringComparison.Ordinal) || (_picture is null && !_decoding)))
        {
            StartDecode(fileName);
        }

        RaiseChanged();
    }

    private static void StartDecode(string fileName)
    {
        var generation = ++_decodeGeneration;
        _pictureFileName = fileName;
        _picture = null;
        _problem = ViewerBackdropImageProblem.None;
        _decoding = true;
        var path = Path.Combine(ViewerBackdropSettingsStore.ImageFolder(), fileName);
        _ = DecodeAndApplyAsync(path, generation);
    }

    private static async Task DecodeAndApplyAsync(string path, int generation)
    {
        var (picture, problem) = await Task.Run(() => DecodeAsync(path)).ConfigureAwait(false);
        _dispatcher?.TryEnqueue(() =>
        {
            if (generation != _decodeGeneration)
            {
                return;
            }

            _decoding = false;
            _picture = picture;
            _problem = problem;
            if (problem != ViewerBackdropImageProblem.None)
            {
                Log.Warn("[Settings] Viewer background: {0} is not drawn ({1}); showing the navy.", path, problem);
            }

            RaiseChanged();
        });
    }

    private static async Task<(string? Name, ViewerBackdropPicture? Picture, ViewerBackdropImageProblem Problem)>
        CopyAsync(string sourcePath)
    {
        var (picture, problem) = await DecodeAsync(sourcePath).ConfigureAwait(false);
        if (picture is null)
        {
            return (null, null, problem);
        }

        try
        {
            var folder = ViewerBackdropSettingsStore.ImageFolder();
            Directory.CreateDirectory(folder);
            var id = BitConverter.ToUInt64(Guid.NewGuid().ToByteArray(), 0);
            var name = ViewerBackdropImageRules.NewStoredFileName(sourcePath, id);
            File.Copy(sourcePath, Path.Combine(folder, name), overwrite: false);
            return (name, picture, ViewerBackdropImageProblem.None);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            Log.Warn("[Settings] Viewer background: {0} could not be copied: {1}", sourcePath, error.Message);
            return (null, null, ViewerBackdropImageProblem.Unreadable);
        }
    }

    /// <summary>
    ///     Checks the file, reads the size it declares (as shown: a camera's rotation tag applied, fix list S1), then
    ///     decodes it once at the bounded size, managed to sRGB, with its straight alpha composed over the navy
    ///     (ViewerBackdropImageRules.ComposeOverNavy, S2); the picture builds its mip chain here too (N1), all off the
    ///     UI thread. Never throws.
    /// </summary>
    private static async Task<(ViewerBackdropPicture? Picture, ViewerBackdropImageProblem Problem)> DecodeAsync(
        string path)
    {
        var fileProblem = ViewerBackdropImageRules.CheckFile(path);
        if (fileProblem != ViewerBackdropImageProblem.None)
        {
            return (null, fileProblem);
        }

        try
        {
            using var stream = await FileRandomAccessStream.OpenAsync(path, FileAccessMode.Read);
            var decoder = await BitmapDecoder.CreateAsync(stream);
            var shownWidth = decoder.OrientedPixelWidth;
            var shownHeight = decoder.OrientedPixelHeight;
            var sizeProblem = ViewerBackdropImageRules.CheckDimensions(shownWidth, shownHeight);
            if (sizeProblem != ViewerBackdropImageProblem.None)
            {
                return (null, sizeProblem);
            }

            var (width, height) = ViewerBackdropImageRules.TextureSize((int)shownWidth, (int)shownHeight);
            // The scale is given in the file's stored axes; a quarter-turn tag swaps them (the look checks a
            // portrait phone photo: upright and not stretched).
            var turned = shownWidth != decoder.PixelWidth;
            var transform = new BitmapTransform
            {
                ScaledWidth = (uint)(turned ? height : width),
                ScaledHeight = (uint)(turned ? width : height),
                InterpolationMode = BitmapInterpolationMode.Fant
            };
            var data = await decoder.GetPixelDataAsync(
                BitmapPixelFormat.Rgba8,
                BitmapAlphaMode.Straight,
                transform,
                ExifOrientationMode.RespectExifOrientation,
                ColorManagementMode.ColorManageToSRgb);
            var rgba = data.DetachPixelData();
            ViewerBackdropImageRules.ComposeOverNavy(rgba);
            return (new ViewerBackdropPicture(width, height, rgba, Interlocked.Increment(ref _nextVersion)),
                ViewerBackdropImageProblem.None);
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            Log.Warn("[Settings] Viewer background: {0} could not be decoded: {1}", path, error.Message);
            return (null, ViewerBackdropImageProblem.Unreadable);
        }
    }

    private static void RaiseChanged()
    {
        Changed?.Invoke(null, EventArgs.Empty);
    }
}
