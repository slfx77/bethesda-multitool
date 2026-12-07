// SPDX-License-Identifier: 0BSD
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Core.Formats.Havok;
using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Localization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;

namespace BethesdaMultitool;

public sealed partial class SingleFileTab
{
    private readonly NpcHavokPreviewSelection _npcHavokSelection = new();
    private ContentDialog? _npcHavokDialog;
    private CancellationTokenSource? _npcHavokProjectCts;

    /// <summary>One authored reference and its concise, collision-disambiguated display label.</summary>
    /// <param name="Reference">Exact authored binding index and virtual asset path.</param>
    /// <param name="Label">Filename, or the authored path when filenames collide.</param>
    private sealed record ActorAnimationChoice(Havok2010CharacterAnimationReference Reference, string Label);

    private static ActorAnimationChoice[] GetProjectChoices(Havok2010CharacterProject project)
    {
        var names = project.Animations.GroupBy(reference => Path.GetFileName(reference.AssetPath),
            StringComparer.OrdinalIgnoreCase).ToDictionary(group => group.Key, group => group.Count(),
            StringComparer.OrdinalIgnoreCase);
        return project.Animations.Select(reference => new ActorAnimationChoice(reference,
            names[Path.GetFileName(reference.AssetPath)] > 1 ? reference.AssetPath : Path.GetFileName(reference.AssetPath))).ToArray();
    }

    private async Task<BethesdaSceneViewerControl.ActorProjectClip[]> GetNpcProjectClipsAsync(BethesdaViewerScene scene,
        CancellationToken token)
    {
        if (NpcListView.SelectedItem is not Core.Formats.Nif.Rendering.Npc.NpcListItem { IsCreature: false } npc)
            return [];
        var project = await ReadNpcAnimationAsync(scene, token, service => service.ResolveAuthoredHavokProject(npc.FormId, token));
        var names = project.Animations.CountBy(clip => Path.GetFileNameWithoutExtension(clip.BindingName),
            StringComparer.OrdinalIgnoreCase).ToDictionary(StringComparer.OrdinalIgnoreCase);
        return GetProjectChoices(project).Select(choice =>
        {
            var name = Path.GetFileNameWithoutExtension(choice.Reference.BindingName);
            var label = string.IsNullOrWhiteSpace(name) ? choice.Label :
                names[name] == 1 ? name : $"{name} ({choice.Reference.AssetPath})";
            return new BethesdaSceneViewerControl.ActorProjectClip(label, choice.Reference.AssetPath, project.RigPath);
        }).ToArray();
    }

    private async Task SelectNpcProjectClipAsync(BethesdaViewerScene scene, BethesdaSceneViewerControl.ActorProjectClip clip)
    {
        if (_npcViewerDisposed || !ReferenceEquals(scene, _npcViewerScene) || _npcHavokDialog is not null ||
            _npcBrowserService is not { } service || _npcViewerLoadTask is { IsCompleted: false } ||
            _npcFileOperationInProgress || _npcBatchCts is not null || IsActorInventoryPreviewBlocked ||
            _npcRenderOptionDebounce is not null ||
            NpcListView.SelectedItem is not Core.Formats.Nif.Rendering.Npc.NpcListItem { IsCreature: false } npc)
            return;
        var request = _npcHavokSelection.BeginSelection(service, npc.FormId, false,
            new BethesdaViewerHavokSelection(clip.Path, clip.RigPath, 0f));
        try
        {
            var load = LoadNpcIntoViewerAsync(npc, request);
            _npcViewerLoadTask = load;
            RefreshNpcInteractionState();
            await load;
        }
        catch (Exception error) when (error is not OutOfMemoryException and not StackOverflowException)
        {
            if (!_npcViewerDisposed && ReferenceEquals(service, _npcBrowserService) && IsCurrentNpcSelection(npc) &&
                _npcHavokSelection.IsCurrent(request, service, npc.FormId, false))
                RestoreNpcAfterHavokFailure(_npcViewerScene, error.Message);
        }
        finally
        {
            if (!_npcViewerDisposed) RefreshNpcInteractionState();
        }
    }

    /// <summary>Keeps explicit native preview selection out of independently composed exports and tiles.</summary>
    /// <returns>The ordinary composition options plus only this actor preview's selected source pair.</returns>
    private NpcRenderOptions BuildNpcPreviewOptions() => BuildNpcRenderOptions() with
    {
        HavokAnimationPath = _npcHavokSelection.Accepted?.AnimationPath,
        HavokSkeletonPath = _npcHavokSelection.Accepted?.SkeletonPath
    };

    /// <summary>Retires the selected pair when its actor/source owner changes.</summary>
    private void ClearNpcHavokSelection()
    {
        _npcHavokSelection.Reset();
        _npcHavokProjectCts?.Cancel();
        _npcHavokDialog?.Hide();
    }

    /// <summary>Selects exact virtual paths from the actor's retained source plan, without guessing an idle.</summary>
    private async void NpcSceneViewer_HavokAnimationRequested(object? sender, EventArgs e)
    {
        if (_npcHavokDialog is not null || _npcHavokProjectCts is not null || _npcViewerDisposed || IsActorInventoryPreviewBlocked ||
            NpcSceneViewer.RenderState != BethesdaSceneViewerRenderState.Ready ||
            _npcViewerLoadTask is { IsCompleted: false } || _npcFileOperationInProgress ||
            _npcBatchCts is not null || _npcRenderOptionDebounce is not null ||
            _npcBrowserService is not { } service || _npcViewerScene is not { } scene ||
            NpcListView.SelectedItem is not Core.Formats.Nif.Rendering.Npc.NpcListItem npc)
        {
            return;
        }

        var generation = _npcViewerLoadGeneration;
        var options = BuildNpcRenderOptions();
        using var cancellation = new CancellationTokenSource();
        _npcHavokProjectCts = cancellation;
        var search = new TextBox();
        RuntimeLocalization.SetUid(search, "Viewer_AnimationSearch");
        AutomationProperties.SetAutomationId(search, "ActorAnimationSearch");
        var list = new ListView
        {
            SelectionMode = ListViewSelectionMode.Single,
            DisplayMemberPath = nameof(ActorAnimationChoice.Label),
            Height = 240,
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        AutomationProperties.SetAutomationId(list, "ActorAuthoredAnimations");
        AutomationProperties.SetName(list, Strings.Get("Viewer_HavokSelectionDialog.Title"));
        var status = new TextBlock { TextWrapping = TextWrapping.Wrap };
        RuntimeLocalization.SetText(status, "Viewer_AnimationDiscovering");
        AutomationProperties.SetLiveSetting(status, AutomationLiveSetting.Polite);
        var animation = new TextBox { Text = _npcHavokSelection.Accepted?.AnimationPath ?? string.Empty };
        var skeleton = new TextBox { Text = _npcHavokSelection.Accepted?.SkeletonPath ?? string.Empty };
        RuntimeLocalization.SetUid(animation, "Viewer_HavokAnimationPath");
        RuntimeLocalization.SetUid(skeleton, "Viewer_HavokSkeletonPath");
        AutomationProperties.SetAutomationId(animation, "ActorHavokAnimationPath");
        AutomationProperties.SetAutomationId(skeleton, "ActorHavokSkeletonPath");
        var paths = new StackPanel { Spacing = 8 };
        paths.Children.Add(animation);
        paths.Children.Add(skeleton);
        var manual = new Expander { Content = paths, HorizontalAlignment = HorizontalAlignment.Stretch };
        RuntimeLocalization.SetUid(manual, "Viewer_AnimationManualPaths");
        AutomationProperties.SetAutomationId(manual, "ActorAnimationManualPaths");
        var panel = new Grid { RowSpacing = 8, MinWidth = 320, MaxWidth = 480 };
        for (var row = 0; row < 4; row++)
        {
            panel.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        }
        panel.Children.Add(search);
        Grid.SetRow(list, 1);
        panel.Children.Add(list);
        Grid.SetRow(status, 2);
        panel.Children.Add(status);
        Grid.SetRow(manual, 3);
        panel.Children.Add(manual);
        var dialog = new ContentDialog
        {
            Content = panel,
            XamlRoot = XamlRoot,
            RequestedTheme = ActualTheme,
            DefaultButton = ContentDialogButton.Primary,
            IsSecondaryButtonEnabled = BuildNpcPreviewOptions().HasHavokSelection
        };
        RuntimeLocalization.Set(dialog, ContentDialog.TitleProperty, "Viewer_HavokSelectionDialog.Title");
        RuntimeLocalization.Set(dialog, ContentDialog.PrimaryButtonTextProperty, "Viewer_HavokSelectionDialog.PrimaryButtonText");
        RuntimeLocalization.Set(dialog, ContentDialog.SecondaryButtonTextProperty, "Viewer_HavokSelectionDialog.SecondaryButtonText");
        RuntimeLocalization.Set(dialog, ContentDialog.CloseButtonTextProperty, "Button_Cancel.Content");
        _npcHavokDialog = dialog;
        Havok2010CharacterProject? project = null;
        ActorAnimationChoice[] choices = [];
        var manualMode = false;

        // <summary>Requires either an authored row with its exact rig or both explicitly entered paths.</summary>
        void UpdateAdmission() => dialog.IsPrimaryButtonEnabled = manualMode
            ? !string.IsNullOrWhiteSpace(animation.Text) && !string.IsNullOrWhiteSpace(skeleton.Text)
            : project is not null && list.SelectedItem is ActorAnimationChoice;

        // <summary>Filters retained references without deriving source identity from a filtered row index.</summary>
        void FilterChoices()
        {
            var selected = list.SelectedItem as ActorAnimationChoice;
            var query = search.Text.Trim();
            var filtered = choices.Where(choice => choice.Label.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                choice.Reference.AssetPath.Contains(query, StringComparison.OrdinalIgnoreCase)).ToArray();
            list.ItemsSource = filtered;
            list.SelectedItem = selected is not null && filtered.Contains(selected) ? selected : null;
            if (project is not null)
            {
                RuntimeLocalization.SetRaw(status, TextBlock.TextProperty,
                    filtered.Length == 0 ? Strings.Get("Viewer_AnimationNoMatches") : string.Empty);
            }
            UpdateAdmission();
        }

        // <summary>Rejects results after actor, source, scene, options or load generation changes.</summary>
        bool IsCurrentSelection() => !_npcViewerDisposed && generation == _npcViewerLoadGeneration &&
            ReferenceEquals(service, _npcBrowserService) && ReferenceEquals(scene, _npcViewerScene) &&
            IsCurrentNpcSelection(npc) && Equals(options, BuildNpcRenderOptions());

        // <summary>Registers only the source read in the existing retirement drain, never the dialog/apply continuation.</summary>
        // <returns>Completion after the read retires and any still-current choices are published.</returns>
        async Task PopulateChoicesAsync()
        {
            Task? lookupTask = null;
            try
            {
                using var hold = HoldActorTiles();
                var lookup = Task.Run(() =>
                {
                    try
                    {
                        return (Project: (Havok2010CharacterProject?)service.ResolveAuthoredHavokProject(
                            npc.FormId, cancellation.Token), Error: (string?)null);
                    }
                    catch (OperationCanceledException)
                    {
                        throw;
                    }
                    catch (Exception error) when (error is not OutOfMemoryException and not StackOverflowException)
                    {
                        // A failed optional catalog must not fault another selection's source-retirement drain.
                        return (Project: (Havok2010CharacterProject?)null, Error: error.Message);
                    }
                }, cancellation.Token);
                lookupTask = lookup;
                _npcViewerLoadCts = cancellation;
                _npcViewerLoadTask = lookup;
                RefreshNpcInteractionState();
                var result = await lookup;
                if (cancellation.IsCancellationRequested || !IsCurrentSelection())
                {
                    return;
                }
                project = result.Project;
                if (project is null)
                {
                    RuntimeLocalization.SetText(status, "Viewer_AnimationDiscoveryUnavailable");
                    Logger.Instance.Warn("Actor animation discovery failed: {0}", result.Error);
                    return;
                }
                choices = GetProjectChoices(project);
                list.SelectedItem = null;
                FilterChoices();
            }
            catch (OperationCanceledException)
            {
                // Closing or replacing the owner leaves the current preview untouched.
            }
            finally
            {
                if (lookupTask is { IsCompleted: true } && ReferenceEquals(_npcViewerLoadTask, lookupTask))
                {
                    _npcViewerLoadTask = null;
                }
                if (ReferenceEquals(_npcViewerLoadCts, cancellation))
                {
                    _npcViewerLoadCts = null;
                }
                if (!_npcViewerDisposed)
                {
                    RefreshNpcInteractionState();
                }
            }
        }

        search.TextChanged += (_, _) => FilterChoices();
        list.SelectionChanged += (_, _) => UpdateAdmission();
        animation.TextChanged += (_, _) => UpdateAdmission();
        skeleton.TextChanged += (_, _) => UpdateAdmission();
        manual.Expanding += (_, _) => { manualMode = true; UpdateAdmission(); };
        manual.Collapsed += (_, _) => { manualMode = false; UpdateAdmission(); };
        UpdateAdmission();
        var populate = PopulateChoicesAsync();
        NpcHavokPreviewSelection.Request? request = null;
        try
        {
            var result = await dialog.ShowAsync();
            cancellation.Cancel();
            await populate;
            if (_npcViewerDisposed || generation != _npcViewerLoadGeneration ||
                !ReferenceEquals(service, _npcBrowserService) || !ReferenceEquals(scene, _npcViewerScene) ||
                !IsCurrentNpcSelection(npc) || !Equals(options, BuildNpcRenderOptions()) ||
                result == ContentDialogResult.None)
            {
                return;
            }

            var selected = options with
            {
                HavokAnimationPath = result != ContentDialogResult.Primary ? null : manualMode
                    ? animation.Text.Trim() : (list.SelectedItem as ActorAnimationChoice)?.Reference.AssetPath,
                HavokSkeletonPath = result != ContentDialogResult.Primary ? null : manualMode
                    ? skeleton.Text.Trim() : project?.RigPath
            };
            if (selected.HasHavokSelection && !selected.CanBindHavok(scene.Game, npc.IsCreature))
            {
                RestoreNpcAfterHavokFailure(scene, Strings.Get("Viewer_HavokUnsupported"));
                return;
            }

            var choice = selected.HasHavokSelection
                ? new BethesdaViewerHavokSelection(selected.HavokAnimationPath!, selected.HavokSkeletonPath!, 0f)
                : null;
            request = _npcHavokSelection.BeginSelection(service, npc.FormId, npc.IsCreature, choice);
            var load = LoadNpcIntoViewerAsync(npc, request);
            _npcViewerLoadTask = load;
            RefreshNpcInteractionState();
            await load;
        }
        catch (Exception exception) when (exception is not OutOfMemoryException and not StackOverflowException)
        {
            if (!_npcViewerDisposed && ReferenceEquals(service, _npcBrowserService) && IsCurrentNpcSelection(npc) &&
                (generation == _npcViewerLoadGeneration || request is not null &&
                    _npcHavokSelection.IsCurrent(request, service, npc.FormId, npc.IsCreature)))
            {
                RestoreNpcAfterHavokFailure(_npcViewerScene, exception.Message);
            }
        }
        finally
        {
            cancellation.Cancel();
            await populate;
            if (ReferenceEquals(_npcHavokProjectCts, cancellation))
            {
                _npcHavokProjectCts = null;
            }
            if (ReferenceEquals(_npcHavokDialog, dialog))
            {
                _npcHavokDialog = null;
            }
            if (!_npcViewerDisposed)
            {
                RefreshNpcInteractionState();
            }
        }
    }

    /// <summary>Reports a failed explicit preview without substituting an unanimated compatibility scene.</summary>
    /// <param name="previousScene">The last valid scene for this same selected actor, if available.</param>
    /// <param name="reason">The binding or native-renderer failure.</param>
    /// <param name="restoreScene">False while a retained native replacement owns asynchronous rollback.</param>
    private void RestoreNpcAfterHavokFailure(BethesdaViewerScene? previousScene, string reason, bool restoreScene = true)
    {
        if (restoreScene && previousScene is not null && !ReferenceEquals(previousScene, _npcViewerScene))
        {
            _npcViewerScene = previousScene;
            NpcSceneViewer.SetScene(previousScene);
        }
        NpcNativeViewerWarning.Message = Strings.GetFormat("Viewer_HavokFailed", reason);
        NpcNativeViewerWarning.IsOpen = true;
    }
}
