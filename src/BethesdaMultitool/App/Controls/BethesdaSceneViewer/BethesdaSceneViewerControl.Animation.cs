using System.Diagnostics;
using BethesdaMultitool.Localization;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Windows.Storage.Pickers;
using WinRT.Interop;

namespace BethesdaMultitool;

public sealed partial class BethesdaSceneViewerControl
{
    private const string AnimationPlayGlyph = "\uE768";
    private const string AnimationPauseGlyph = "\uE769";
    private int _animationKfLoadGeneration;
    private bool _animationKfLoadInProgress;
    private string? _animationLoadStatus;
    private long _lastAnimationUiTimestamp;
    private bool _synchronizingAnimationControls;

    /// <summary>The dialogue host owns playback, seeking and clip selection for this viewer.</summary>
    internal bool UsesDialogueTransport { get; init; }

    /// <summary>Asks the actor source owner to select and bind an explicit original HKX pair.</summary>
    internal event EventHandler? HavokAnimationRequested;

    /// <summary>Asks a source owner to reveal its existing animation browser outside this viewer.</summary>
    internal event EventHandler? AnimationBrowseRequested;

    /// <summary>Prefers the retained actor/model catalog; the flyout keeps explicit external-file loading available.</summary>
    private void AnimationBrowseButton_Click(SplitButton sender, SplitButtonClickEventArgs args)
    {
        if (_disposed || _animationKfLoadInProgress)
        {
            return;
        }
        if (HavokAnimationRequested is not null &&
            _scene is { Game: Core.Games.BethesdaGame.Skyrim, Purpose: BethesdaViewerScenePurpose.NpcAppearance })
        {
            HavokAnimationRequested.Invoke(this, EventArgs.Empty);
        }
        else if (AnimationBrowseRequested is { } browse)
        {
            browse.Invoke(this, EventArgs.Empty);
        }
        else if (CanBrowseModelFamily)
        {
            AnimationLoadModelFamilyItem_Click(sender, new RoutedEventArgs());
        }
        else
        {
            _animationLoadStatus = Strings.Get("Viewer_AnimationDiscoveryUnavailable");
            SynchronizeAnimationControls();
        }
    }

    private void AnimationLoadHavokItem_Click(object sender, RoutedEventArgs e)
    {
        if (!_disposed && !_animationKfLoadInProgress)
        {
            HavokAnimationRequested?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>Starts the current actor's already qualified neutral composition when its owning browser requests it.</summary>
    /// <param name="expectedScene">The exact scene published by the requesting actor/source generation.</param>
    /// <returns>True only when the unselected prepared entry was activated; existing selections remain untouched.</returns>
    /// <remarks>UI-thread only. Does not resolve sources, change the static scene, or alter capture/speech defaults.
    /// Pending or attached speech, explicit clips and an animation load all prevent automatic activation.</remarks>
    internal bool TryStartAuthoredActorPlayback(BethesdaViewerScene expectedScene)
    {
        VerifyUiThread();
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(expectedScene);
        if (!ReferenceEquals(expectedScene, _scene) || !_sessionInitialized || !_hasPresentedFrame ||
            _renderState != BethesdaSceneViewerRenderState.Ready ||
            _renderSession is not { State: BethesdaSceneViewerRenderState.Ready } session ||
            _speechAttachment is not null || _animationKfLoadInProgress ||
            expectedScene.Game != Core.Games.BethesdaGame.Skyrim ||
            expectedScene.Purpose != BethesdaViewerScenePurpose.NpcAppearance ||
            expectedScene.AnimationClips.Count != 0 ||
            expectedScene.InitialHavokPose is not { } initial ||
            !float.IsFinite(initial.NeutralPosePlaybackDuration) || initial.NeutralPosePlaybackDuration <= 0 ||
            session.SelectedAnimationClipIndex >= 0 || session.AnimationClipNames.Count != 1)
        {
            return false;
        }

        var started = false;
        try
        {
            // The session advertises this entry only for its prepared original actor composition.
            session.SelectAnimationClip(0);
            _animationLoadStatus = null;
            started = true;
        }
        catch (Exception error) when (error is NotSupportedException or ArgumentOutOfRangeException)
        {
            _animationLoadStatus = Strings.Get("Viewer_AnimationSelectionUnavailable");
            Log.Warn("BethesdaSceneViewer: authored actor playback was refused: {0}", error.Message);
        }

        _isAnimationPlaying = session.IsAnimationPlaying;
        SynchronizeAnimationControls();
        InvalidateViewport();
        return started;
    }

    private void SynchronizeAnimationControls()
    {
        if (_disposed)
        {
            return;
        }

        var session = _renderSession;
        IReadOnlyList<string>? clipNames = session?.AnimationClipNames.Select((name, index) =>
            session!.GetAnimationClipResourceKey(index) is { } key ? Strings.Get(key) : name).ToArray();
        var canLoadAnimation = _renderState == BethesdaSceneViewerRenderState.Ready &&
                               session?.State == BethesdaSceneViewerRenderState.Ready &&
                               _scene is not null;
        var hasClips = canLoadAnimation && clipNames is { Count: > 0 };
        _synchronizingAnimationControls = true;
        try
        {
            AnimationPanel.Visibility = canLoadAnimation && !UsesDialogueTransport ? Visibility.Visible : Visibility.Collapsed;
            AnimationLoadKfButton.IsEnabled = canLoadAnimation && !_animationKfLoadInProgress;
            AnimationLoadModelFamilyItem.Visibility = CanBrowseModelFamily ? Visibility.Visible : Visibility.Collapsed;
            AnimationLoadHavokItem.Visibility = HavokAnimationRequested is not null &&
                _scene is { Game: Core.Games.BethesdaGame.Skyrim, Purpose: BethesdaViewerScenePurpose.NpcAppearance }
                ? Visibility.Visible : Visibility.Collapsed;
            AnimationPlayPauseButton.IsEnabled = hasClips && session?.SelectedAnimationClipIndex >= 0;
            AnimationLoopCheckBox.IsEnabled = AnimationPlayPauseButton.IsEnabled;
            AnimationLoopCheckBox.IsChecked = session?.IsAnimationLooping ?? true;
            SynchronizeAnimationChoices(clipNames ?? Array.Empty<string>());
            AnimationClipComboBox.IsEnabled = canLoadAnimation && !_animationKfLoadInProgress &&
                AnimationClipComboBox.Items.Count != 0;
            // The selected clip is shown by the row that lists it: its catalog row when it was bound from one.
            AnimationClipComboBox.SelectedIndex =
                _animationChoices.IndexOfSessionClip(session?.SelectedAnimationClipIndex ?? -1);
            AnimationTimeline.IsEnabled = hasClips && session?.CanSeekAnimation == true;
            AnimationLoadStatusText.Text = _animationLoadStatus ??
                (session?.AnimationStatusResourceKey is { } statusKey ? Strings.Get(statusKey)
                    : hasClips ? string.Empty : Strings.Get("Viewer_NoAnimationLoaded"));
            if (!hasClips || session is null || clipNames is null)
            {
                AnimationTimeline.Maximum = 1d;
                AnimationTimeline.Value = 0d;
                AnimationTimeText.Text = "0.00 / 0.00 s";
                _isAnimationPlaying = false;
                UpdateAnimationPlayPauseVisual();
                return;
            }

            UpdateAnimationTimeUi(session);
            _isAnimationPlaying = session.IsAnimationPlaying;
            UpdateAnimationPlayPauseVisual();
        }
        finally
        {
            _synchronizingAnimationControls = false;
        }
    }

    private void UpdateAnimationPlayPauseVisual()
    {
        AnimationPlayPauseIcon.Glyph = _isAnimationPlaying
            ? AnimationPauseGlyph
            : AnimationPlayGlyph;
        AutomationProperties.SetName(
            AnimationPlayPauseButton,
            Strings.Get(_isAnimationPlaying ? "Viewer_PauseAnimation" : "Viewer_PlayAnimation"));
    }

    private async void AnimationLoadKfButton_Click(object sender, RoutedEventArgs e)
    {
        if (_disposed || _animationKfLoadInProgress || _scene is not { } targetScene)
        {
            return;
        }

        var generation = unchecked(++_animationKfLoadGeneration);
        _animationKfLoadInProgress = true;
        _animationLoadStatus = "Choose a KF file…";
        try
        {
            SynchronizeAnimationControls();
            var picker = new FileOpenPicker
            {
                SuggestedStartLocation = PickerLocationId.DocumentsLibrary
            };
            picker.FileTypeFilter.Add(".kf");
            InitializeWithWindow.Initialize(
                picker,
                WindowNative.GetWindowHandle(FalloutApp.Current.MainWindow));

            var file = await picker.PickSingleFileAsync();
            if (_disposed || generation != _animationKfLoadGeneration ||
                !ReferenceEquals(targetScene, _scene))
            {
                return;
            }

            if (file is null)
            {
                _animationLoadStatus = "KF selection was canceled.";
                return;
            }

            _animationLoadStatus = $"Loading {file.Name}…";
            SynchronizeAnimationControls();
            var properties = await file.GetBasicPropertiesAsync();
            if (_disposed || generation != _animationKfLoadGeneration ||
                !ReferenceEquals(targetScene, _scene))
            {
                return;
            }

            if (properties.Size > (ulong)BethesdaViewerKfAnimationBinder.MaximumPayloadBytes)
            {
                _animationLoadStatus = "KF was not loaded because it exceeds the 64 MiB safety limit.";
                return;
            }

            var data = await ReadBoundedKfAsync(file.Path);
            if (_disposed || generation != _animationKfLoadGeneration ||
                !ReferenceEquals(targetScene, _scene))
            {
                return;
            }

            var binding = await Task.Run(() =>
                BethesdaViewerKfAnimationBinder.ParseAndBind(data, targetScene, file.Name));
            if (_disposed || generation != _animationKfLoadGeneration ||
                !ReferenceEquals(targetScene, _scene))
            {
                return;
            }

            ApplyKfBindingResult(targetScene, binding);
        }
        catch (OperationCanceledException)
        {
            if (!_disposed && generation == _animationKfLoadGeneration)
            {
                _animationLoadStatus = "KF selection was canceled.";
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException and
                                       not StackOverflowException)
        {
            if (!_disposed && generation == _animationKfLoadGeneration &&
                ReferenceEquals(targetScene, _scene))
            {
                // The status line never shows a drive path (look 111's D6 rule); the log keeps the full message.
                _animationLoadStatus =
                    $"KF load failed: {BethesdaMultitool.Core.Vfs.SourcePathDisplay.Shorten(ex.Message, null)}";
                Log.Warn("BethesdaSceneViewer: KF load failed: {0}", ex.Message);
            }
        }
        finally
        {
            if (!_disposed && generation == _animationKfLoadGeneration)
            {
                _animationKfLoadInProgress = false;
                SynchronizeAnimationControls();
            }
        }
    }

    /// <summary>
    ///     Publishes a worker-produced transactional KF binding into the exact current scene. The
    ///     manual picker and model-family catalog share this boundary, so both routes update the
    ///     existing native clip/play/pause/seek controls identically.
    /// </summary>
    internal bool ApplyKfBindingResult(
        BethesdaViewerScene targetScene,
        BethesdaViewerKfBindingResult binding)
    {
        VerifyUiThread();
        ArgumentNullException.ThrowIfNull(targetScene);
        ArgumentNullException.ThrowIfNull(binding);
        if (_disposed || !ReferenceEquals(targetScene, _scene))
        {
            return false;
        }

        _animationLoadStatus = binding.Summary;
        if (!binding.HasAcceptedClips)
        {
            SynchronizeAnimationControls();
            return false;
        }

        if (BethesdaViewerActorIdleAnimation.AppliesTo(targetScene.Game) &&
            targetScene.Purpose is BethesdaViewerScenePurpose.NpcAppearance or BethesdaViewerScenePurpose.CreatureAppearance)
        {
            BethesdaViewerActorIdleAnimation.ApplyRigidFollow(targetScene);
        }
        var firstAppendedClipIndex = targetScene.AnimationClips.Count;
        var occupiedNames = targetScene.AnimationClips
            .Select(static clip => clip.Name)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var clip in binding.AcceptedClips)
        {
            var uniqueName = MakeUniqueAnimationClipName(clip.Name, occupiedNames);
            occupiedNames.Add(uniqueName);
            targetScene.AnimationClips.Add(clip with { Name = uniqueName });
        }

        ReloadSessionAfterAnimationMutation(targetScene, firstAppendedClipIndex);
        return true;
    }

    private void ReloadSessionAfterAnimationMutation(
        BethesdaViewerScene targetScene,
        int preferredClipIndex)
    {
        if (_disposed || !ReferenceEquals(targetScene, _scene))
        {
            return;
        }

        ResetPresentedFrameGate();
        if (_sessionInitialized && _renderSession is not null)
        {
            // The render session owns a decoded immutable snapshot. Clear then republish the same
            // producer scene so newly attached clips cannot mutate a live GPU/animation graph.
            _renderSession.SetScene(null);
            _renderSession.SetScene(targetScene);
            if ((uint)preferredClipIndex < (uint)_renderSession.AnimationClipNames.Count)
            {
                // A republished scene normally starts playable clip zero. Select the first clip
                // from this binding instead, retaining that load-time play policy while resetting
                // to its authored start; a zero-duration clip remains stopped by session policy.
                _renderSession.SelectAnimationClip(preferredClipIndex);
            }
        }

        SynchronizeRenderState();
        SynchronizeAnimationControls();
        InvalidateViewport();
    }

    /// <summary>Shows a source-stated animation line for the exact published scene, as a KF load would.</summary>
    /// <param name="expectedScene">The scene the line describes; a superseded scene leaves the line unchanged.</param>
    /// <param name="status">The localized line.</param>
    internal void SetAnimationStatus(BethesdaViewerScene expectedScene, string status)
    {
        VerifyUiThread();
        ArgumentNullException.ThrowIfNull(expectedScene);
        ArgumentException.ThrowIfNullOrWhiteSpace(status);
        if (_disposed || !ReferenceEquals(expectedScene, _scene))
        {
            return;
        }

        _animationLoadStatus = status;
        SynchronizeAnimationControls();
    }

    private static async Task<byte[]> ReadBoundedKfAsync(string path)
    {
        await using var stream = new FileStream(
            path,
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read,
            bufferSize: 64 * 1024,
            options: FileOptions.Asynchronous | FileOptions.SequentialScan);
        var length = stream.Length;
        if (length < 0 || length > BethesdaViewerKfAnimationBinder.MaximumPayloadBytes)
        {
            throw new InvalidDataException("KF exceeds the 64 MiB safety limit.");
        }

        var data = new byte[checked((int)length)];
        await stream.ReadExactlyAsync(data);
        if (stream.Length != length)
        {
            throw new InvalidDataException("KF changed while it was being read.");
        }

        return data;
    }

    private static string MakeUniqueAnimationClipName(
        string requestedName,
        HashSet<string> occupiedNames)
    {
        if (!occupiedNames.Contains(requestedName))
        {
            return requestedName;
        }

        for (var suffix = 2; suffix < int.MaxValue; suffix++)
        {
            var candidate = $"{requestedName} ({suffix})";
            if (!occupiedNames.Contains(candidate))
            {
                return candidate;
            }
        }

        throw new InvalidOperationException("No unique animation clip name remains.");
    }

    private void UpdateAnimationTimeUiThrottled(
        IBethesdaSceneViewerRenderSession12 session,
        long now)
    {
        if (_renderState != BethesdaSceneViewerRenderState.Ready ||
            session.State != BethesdaSceneViewerRenderState.Ready)
        {
            return;
        }

        // A non-looping clip can stop itself on its last frame. Show its final time and Play button immediately.
        if (_isAnimationPlaying != session.IsAnimationPlaying)
        {
            SynchronizeAnimationControls();
            return;
        }
        if (!session.IsAnimationPlaying || (_lastAnimationUiTimestamp != 0 &&
            Stopwatch.GetElapsedTime(_lastAnimationUiTimestamp, now) < TimeSpan.FromMilliseconds(100)))
        {
            return;
        }

        _lastAnimationUiTimestamp = now;
        _synchronizingAnimationControls = true;
        try { UpdateAnimationTimeUi(session); }
        finally { _synchronizingAnimationControls = false; }
    }

    private void UpdateAnimationTimeUi(IBethesdaSceneViewerRenderSession12 session)
    {
        var duration = MathF.Max(session.AnimationDurationSeconds, 0f);
        var time = Math.Clamp(session.AnimationTimeSeconds, 0f, duration);
        AnimationTimeline.Maximum = Math.Max(duration, 0.001f);
        AnimationTimeline.Value = time;
        AnimationTimeText.Text = $"{time:0.00} / {duration:0.00} s";
    }

    private void AnimationPlayPauseButton_Click(object sender, RoutedEventArgs e)
    {
        if (_synchronizingAnimationControls || _renderSession is null)
        {
            return;
        }

        IsAnimationPlaying = !_renderSession.IsAnimationPlaying;
    }

    private void AnimationLoopCheckBox_Changed(object sender, RoutedEventArgs e)
    {
        if (_synchronizingAnimationControls || _renderSession is null)
        {
            return;
        }

        _renderSession.SetAnimationLooping(AnimationLoopCheckBox.IsChecked == true);
        SynchronizeAnimationControls();
        InvalidateViewport();
    }

    private async void AnimationClipComboBox_SelectionChanged(
        object sender,
        SelectionChangedEventArgs e)
    {
        if (_synchronizingAnimationControls ||
            _renderSession is null ||
            AnimationClipComboBox.SelectedIndex < 0)
        {
            return;
        }

        // The box lists each animation once, so a row's position is not a clip index: the list says what the
        // picked row stands for. A catalog row that is already bound takes the catalog path too, which selects
        // its clip without reading the file again.
        var picked = _animationChoices.TargetAt(AnimationClipComboBox.SelectedIndex);
        var catalogIndex = picked.Kind == AnimationChoiceKind.CatalogChoice ? picked.Index : -1;
        if (_scene is { } scene && (uint)catalogIndex < (uint)_inlineChoices.Length)
        {
            await PlayCatalogChoiceAsync(scene, _inlineChoices[catalogIndex]);
            return;
        }
        var projectIndex = picked.Kind == AnimationChoiceKind.ProjectClip ? picked.Index : -1;
        if (_scene is { } actor && (uint)projectIndex < (uint)_actorProjectClips.Length && ActorProjectClipLoader is { } load)
        {
            await load(actor, _actorProjectClips[projectIndex]);
            return;
        }

        if (picked.Kind == AnimationChoiceKind.SessionClip)
        {
            var sessionClipIndex = picked.Index;
            try
            {
                _renderSession.SelectAnimationClip(sessionClipIndex);
                _animationLoadStatus = null;
            }
            catch (Exception error) when (error is NotSupportedException or ArgumentOutOfRangeException)
            {
                // Source or speech state can change before the next periodic catalog refresh.
                _animationLoadStatus = Strings.Get("Viewer_AnimationSelectionUnavailable");
                Log.Warn("BethesdaSceneViewer: animation selection was refused: {0}", error.Message);
            }
        }
        else
        {
            // A catalog or project row whose scene or loader has gone: nothing can play it.
            _animationLoadStatus = Strings.Get("Viewer_AnimationSelectionUnavailable");
        }
        _isAnimationPlaying = _renderSession.IsAnimationPlaying;
        SynchronizeAnimationControls();
        InvalidateViewport();
    }

    private void AnimationTimeline_ValueChanged(
        object sender,
        Microsoft.UI.Xaml.Controls.Primitives.RangeBaseValueChangedEventArgs e)
    {
        if (_synchronizingAnimationControls || _renderSession is null || !_renderSession.CanSeekAnimation)
        {
            return;
        }

        _renderSession.SeekAnimation((float)e.NewValue);
        SynchronizeAnimationControls();
        InvalidateViewport();
    }

}
