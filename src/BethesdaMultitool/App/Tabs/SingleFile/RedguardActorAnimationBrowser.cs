using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Core.Formats.Redguard;
using BethesdaMultitool.Localization;
using Microsoft.UI.Xaml.Controls;

namespace BethesdaMultitool;

/// <summary>Loads the chosen RAGR group into the actor's existing animation viewer.</summary>
internal sealed class RedguardActorAnimationBrowser
{
    private readonly BethesdaSceneViewerControl _viewer;
    private readonly BethesdaViewerScene _rest;
    private readonly string _install;
    private readonly RedguardActorModel _actor;
    private readonly CancellationToken _token;
    private readonly Func<Func<Task>, Task> _run;
    private RedguardActorAnimationCatalog? _catalog;
    private ContentDialog? _dialog;
    private bool _busy;
    private ushort? _selectedGroup;

    internal RedguardActorAnimationBrowser(BethesdaSceneViewerControl viewer, BethesdaViewerScene rest,
        string install, RedguardActorModel actor, CancellationToken token, Func<Func<Task>, Task> run)
    {
        _viewer = viewer;
        _rest = rest;
        _install = install;
        _actor = actor;
        _token = token;
        _run = run;
        _viewer.AnimationBrowseRequested += OnBrowse;
    }

    internal void Detach()
    {
        _viewer.AnimationBrowseRequested -= OnBrowse;
        _dialog?.Hide();
    }

    private void OnBrowse(object? sender, EventArgs e)
    {
        if (!_busy && !_token.IsCancellationRequested)
            _ = _run(BrowseAsync);
    }

    private async Task BrowseAsync()
    {
        if (_busy || _token.IsCancellationRequested || _viewer.Scene is not { } previous) return;
        _busy = true;
        try
        {
            _catalog ??= await Task.Run(() => RedguardActorAnimationCatalog.Load(_install, _actor, _token), _token);
            _token.ThrowIfCancellationRequested();
            if (!ReferenceEquals(previous, _viewer.Scene)) return;
            if (_catalog.Groups.Count == 0)
            {
                _viewer.SetAnimationStatus(previous, Strings.Get("RedguardActor_NoPlayableGroups"));
                return;
            }

            var choices = new List<Choice> { new(null, Strings.Get("RedguardActor_RestPose")) };
            var names = _catalog.GroupNames;
            choices.AddRange(_catalog.Groups.Select(group =>
                new Choice(group, names is not null && names.TryGetName(group.GroupId, out var name)
                    ? Strings.GetFormat("RedguardActor_GroupNamed", group.GroupId, name)
                    : Strings.GetFormat("RedguardActor_Group", group.GroupId))));
            var list = new ListView
            {
                ItemsSource = choices.Select(option => option.Name).ToArray(),
                SelectedIndex = choices.FindIndex(option => option.Group?.GroupId == _selectedGroup),
                MaxHeight = 360
            };
            var dialog = new ContentDialog
            {
                XamlRoot = _viewer.XamlRoot,
                RequestedTheme = _viewer.ActualTheme,
                Title = Strings.Get("Viewer_ModelFamilyTitle"),
                Content = list,
                PrimaryButtonText = Strings.Get("Viewer_ModelFamilyLoad"),
                CloseButtonText = Strings.Get("Button_Cancel.Content"),
                DefaultButton = ContentDialogButton.Primary
            };
            _dialog = dialog;
            var result = await dialog.ShowAsync();
            _dialog = null;
            _token.ThrowIfCancellationRequested();
            if (result != ContentDialogResult.Primary || list.SelectedIndex < 0 ||
                !ReferenceEquals(previous, _viewer.Scene)) return;
            var choice = choices[list.SelectedIndex];
            if (choice.Group?.GroupId == _selectedGroup) return;

            var scene = choice.Group is { } group
                ? await Task.Run(() => RedguardActorPreviewSource.LoadGroup(_install, _actor, group,
                    _catalog.TicksPerSecond, _token), _token)
                : _rest;
            _token.ThrowIfCancellationRequested();
            if (ReferenceEquals(previous, _viewer.Scene))
            {
                await PresentAsync(scene);
                _selectedGroup = choice.Group?.GroupId;
            }
        }
        catch (OperationCanceledException) when (_token.IsCancellationRequested)
        {
            // The host selected another actor or closed the pane.
        }
        catch (Exception error) when (error is not OutOfMemoryException and not StackOverflowException)
        {
            if (!_token.IsCancellationRequested)
            {
                _viewer.SetAnimationStatus(previous, Strings.GetFormat("Viewer_ModelFamilyFailed", error.Message));
                Logger.Instance.Warn("[Actors] Redguard animation group: {0}", error.Message);
            }
        }
        finally
        {
            _dialog = null;
            _busy = false;
        }
    }

    private async Task PresentAsync(BethesdaViewerScene scene)
    {
        var session = new BethesdaViewerRenderSession12();
        BethesdaSceneViewerControl.SceneReplacement replacement;
        try { replacement = _viewer.BeginSceneReplacement(scene, session); }
        catch
        {
            session.Dispose();
            throw;
        }
        try
        {
            var outcome = await replacement.Completion.WaitAsync(_token);
            _token.ThrowIfCancellationRequested();
            if (!outcome.Ready || !replacement.TryCommit())
                throw new InvalidOperationException(outcome.Message ?? Strings.Get("Viewer_AnimationSelectionUnavailable"));
        }
        finally
        {
            await replacement.RollbackAsync();
        }
    }

    private sealed record Choice(RedguardActorGroupSequence? Group, string Name);
}
