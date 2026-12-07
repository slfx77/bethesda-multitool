// SPDX-License-Identifier: 0BSD
using BethesdaMultitool.Core.Formats.Nif.Rendering.Animation;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Localization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace BethesdaMultitool;

public sealed partial class BethesdaSceneViewerControl
{
    private CancellationTokenSource? _modelFamilyAnimationCancellation;
    private CancellationTokenSource? _inlineCatalogCancellation;
    private Task _actorCatalogPreparation = Task.CompletedTask;
    private ContentDialog? _modelFamilyAnimationDialog;
    private NifModelFamilyAnimationCatalog? _inlineCatalog;
    private ModelAnimationChoice[] _inlineChoices = [];
    internal sealed record ActorProjectClip(string Label, string Path, string RigPath);
    internal Func<BethesdaViewerScene, CancellationToken, Task<ActorProjectClip[]>>? ActorProjectCatalogLoader { get; set; }
    internal Func<BethesdaViewerScene, ActorProjectClip, Task>? ActorProjectClipLoader { get; set; }
    private ActorProjectClip[] _actorProjectClips = [];
    private readonly Dictionary<(NifModelFamilyAnimationAsset Asset, string? SequenceName), int> _boundFamilyClips = [];
    private IReadOnlyList<string>? _comboClipNames;
    // What each row of the Animation box stands for. Always the list whose labels are the box's items.
    private AnimationChoiceList _animationChoices = AnimationChoiceList.Empty;

    private sealed record ModelAnimationChoice(NifModelFamilyAnimationAsset Asset, string Label, string FileLabel,
        string? SequenceName);

    private static ModelAnimationChoice[] CreateModelAnimationChoices(NifModelFamilyAnimationCatalog catalog)
    {
        var files = catalog.Animations.CountBy(asset => Path.GetFileName(asset.VirtualPath),
            StringComparer.OrdinalIgnoreCase).ToDictionary(StringComparer.OrdinalIgnoreCase);
        var names = catalog.Animations.SelectMany(asset => asset.SequenceNames)
            .CountBy(name => name, StringComparer.OrdinalIgnoreCase).ToDictionary(StringComparer.OrdinalIgnoreCase);
        var choices = new List<ModelAnimationChoice>(catalog.Animations.Count);
        foreach (var asset in catalog.Animations)
        {
            var file = Path.GetFileName(asset.VirtualPath);
            var fileLabel = files[file] > 1 ? asset.RelativePath : file;
            if (asset.SequenceNames.Count == 0)
                choices.Add(new ModelAnimationChoice(asset, fileLabel, fileLabel, null));
            foreach (var name in asset.SequenceNames)
            {
                var label = names[name] == 1 ? name : $"{name} ({fileLabel})";
                choices.Add(new ModelAnimationChoice(asset, label, fileLabel, name));
            }
        }
        return choices.ToArray();
    }

    // Discovery reads header metadata. Keyframes are decoded only for the selected file.
    private async Task PrepareActorAnimationChoicesAsync(BethesdaViewerScene scene)
    {
        if (!IsActorBrowserPreview) return;
        using var cancellation = new CancellationTokenSource();
        _inlineCatalogCancellation = cancellation;
        try
        {
            if (scene is { Game: Core.Games.BethesdaGame.Skyrim, Purpose: BethesdaViewerScenePurpose.NpcAppearance } &&
                ActorProjectCatalogLoader is { } discoverProject)
            {
                var clips = await discoverProject(scene, cancellation.Token);
                if (!cancellation.IsCancellationRequested && !_disposed && ReferenceEquals(scene, _scene))
                {
                    _actorProjectClips = clips;
                    _comboClipNames = null;
                    SynchronizeAnimationControls();
                }
                return;
            }
            if (!NeedsFamilyDiscovery(scene) || scene.ModelFamilyAnimations is not null ||
                ModelFamilyCatalogLoader is not { } discover) return;
            var catalog = await discover(scene, cancellation.Token);
            if (!cancellation.IsCancellationRequested && !_disposed && ReferenceEquals(scene, _scene) && catalog is not null)
            {
                scene.SetModelFamilyAnimations(catalog);
                SynchronizeAnimationControls();
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception error) when (error is not OutOfMemoryException and not StackOverflowException)
        {
            Log.Warn("Actor animation catalog could not be read: {0}", error.Message);
        }
        finally
        {
            if (ReferenceEquals(_inlineCatalogCancellation, cancellation)) _inlineCatalogCancellation = null;
        }
    }

    // Playback refreshes the controls every frame. Rebuild the potentially large filename list only on a
    // catalog, clip or language change, without replacing the items beneath an open dropdown. The project clips
    // and the bound clips are not compared here: the code that changes either clears _comboClipNames, which
    // asks for one rebuild.
    private void SynchronizeAnimationChoices(IReadOnlyList<string> clips)
    {
        var catalog = IsActorBrowserPreview ? _scene?.ModelFamilyAnimations : null;
        var catalogChanged = !ReferenceEquals(catalog, _inlineCatalog);
        if (!catalogChanged && _comboClipNames is not null && _comboClipNames.SequenceEqual(clips)) return;
        if (catalogChanged)
        {
            _inlineCatalog = catalog;
            _inlineChoices = catalog is null ? [] : CreateModelAnimationChoices(catalog);
        }
        _comboClipNames = clips;
        // Each animation is listed once. A session clip that was bound from a catalog choice is shown by that
        // choice's row, so picking a choice leaves every row where it was. The key is the one
        // BindCatalogChoiceAsync looks up, so a row counts as bound exactly when picking it selects its clip.
        var boundClips = new int?[_inlineChoices.Length];
        for (var i = 0; i < boundClips.Length; i++)
        {
            if (_boundFamilyClips.TryGetValue((_inlineChoices[i].Asset, _inlineChoices[i].SequenceName), out var bound))
                boundClips[i] = bound;
        }
        _animationChoices = new AnimationChoiceList(clips, Array.ConvertAll(_inlineChoices, choice => choice.Label),
            boundClips, Array.ConvertAll(_actorProjectClips, choice => choice.Label));
        AnimationClipComboBox.ItemsSource = _animationChoices.Labels;
    }

    /// <summary>The source owner retains its lease while reading one chosen model-family animation.</summary>
    internal Func<BethesdaViewerScene, NifModelFamilyAnimationAsset, CancellationToken,
        Task<BethesdaViewerKfBindingResult>>? ModelFamilyAnimationLoader { get; set; }

    internal Func<BethesdaViewerScene, CancellationToken, Task<NifModelFamilyAnimationCatalog?>>?
        ModelFamilyCatalogLoader { get; set; }

    private bool CanBrowseModelFamily => ModelFamilyAnimationLoader is not null &&
        (_scene?.ModelFamilyAnimations is { Animations.Count: > 0 } ||
         (_scene is { } scene && NeedsFamilyDiscovery(scene) && ModelFamilyCatalogLoader is not null));

    private static bool NeedsFamilyDiscovery(BethesdaViewerScene scene) => scene.ModelFamilySkeletonPath is not null ||
        (scene.Purpose == BethesdaViewerScenePurpose.RawNif && scene.ModelFamilyAnimations is { CanDiscoverOriginalSkyrimClips: true });

    /// <summary>Cancels a pending selection/read when its scene is replaced or the viewer retires.</summary>
    private void CancelModelFamilyAnimationLoad()
    {
        _inlineCatalogCancellation?.Cancel();
        _inlineCatalog = null;
        _inlineChoices = [];
        _actorProjectClips = [];
        _comboClipNames = null;
        _boundFamilyClips.Clear();
        _modelFamilyAnimationCancellation?.Cancel();
        _modelFamilyAnimationDialog?.Hide();
    }

    /// <summary>Browses the current model's retained catalog and loads only the explicitly selected asset.</summary>
    private async void AnimationLoadModelFamilyItem_Click(object sender, RoutedEventArgs e)
    {
        if (_disposed || _animationKfLoadInProgress || _scene is not { } scene ||
            ModelFamilyAnimationLoader is not { } loader)
        {
            return;
        }

        var generation = unchecked(++_animationKfLoadGeneration);
        using var cancellation = new CancellationTokenSource();
        _modelFamilyAnimationCancellation = cancellation;
        _animationKfLoadInProgress = true;
        try
        {
            SynchronizeAnimationControls();
            if (IsActorBrowserPreview)
            {
                await _actorCatalogPreparation.WaitAsync(cancellation.Token);
                if (_disposed || generation != _animationKfLoadGeneration || !ReferenceEquals(scene, _scene)) return;
            }
            if (NeedsFamilyDiscovery(scene) && (!IsActorBrowserPreview || scene.ModelFamilyAnimations is null)
                && ModelFamilyCatalogLoader is { } discover)
            {
                var discovered = await discover(scene, cancellation.Token);
                cancellation.Token.ThrowIfCancellationRequested();
                if (_disposed || generation != _animationKfLoadGeneration || !ReferenceEquals(scene, _scene))
                    return;
                if (discovered is null)
                {
                    _animationLoadStatus = Strings.Get("Viewer_AnimationDiscoveryUnavailable");
                    return;
                }
                scene.SetModelFamilyAnimations(discovered);
            }
            if (scene.ModelFamilyAnimations is not { Animations.Count: > 0 } catalog)
            {
                _animationLoadStatus = Strings.Get("Viewer_AnimationDiscoveryUnavailable");
                return;
            }
            var choices = CreateModelAnimationChoices(catalog).DistinctBy(choice => choice.Asset)
                .Select(choice => choice with { Label = choice.FileLabel, SequenceName = null }).ToArray();
            var search = new TextBox();
            RuntimeLocalization.SetUid(search, "Viewer_AnimationSearch");
            AutomationProperties.SetAutomationId(search, "ViewerModelAnimationSearch");
            var list = new ListView
            {
                ItemsSource = choices,
                DisplayMemberPath = nameof(ModelAnimationChoice.FileLabel),
                SelectionMode = ListViewSelectionMode.Single,
                Height = 320,
                HorizontalAlignment = HorizontalAlignment.Stretch
            };
            AutomationProperties.SetAutomationId(list, "ViewerModelFamilyAnimations");
            AutomationProperties.SetName(list, Strings.Get("Viewer_ModelFamilyTitle"));
            var empty = new TextBlock { Visibility = Visibility.Collapsed };
            RuntimeLocalization.SetText(empty, "Viewer_AnimationNoMatches");
            var panel = new Grid { RowSpacing = 8, MinWidth = 320, MaxWidth = 480 };
            panel.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            panel.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            panel.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            panel.Children.Add(search);
            Grid.SetRow(list, 1);
            panel.Children.Add(list);
            Grid.SetRow(empty, 2);
            panel.Children.Add(empty);
            var dialog = new ContentDialog
            {
                XamlRoot = XamlRoot,
                RequestedTheme = ActualTheme,
                Title = Strings.Get("Viewer_ModelFamilyTitle"),
                Content = panel,
                PrimaryButtonText = Strings.Get("Viewer_ModelFamilyLoad"),
                CloseButtonText = Strings.Get("Button_Cancel.Content"),
                DefaultButton = ContentDialogButton.Primary,
                IsPrimaryButtonEnabled = false
            };
            RuntimeLocalization.Set(dialog, ContentDialog.TitleProperty, "Viewer_ModelFamilyTitle");
            RuntimeLocalization.Set(dialog, ContentDialog.PrimaryButtonTextProperty, "Viewer_ModelFamilyLoad");
            RuntimeLocalization.Set(dialog, ContentDialog.CloseButtonTextProperty, "Button_Cancel.Content");
            list.SelectionChanged += (_, _) => dialog.IsPrimaryButtonEnabled = list.SelectedItem is not null;
            search.TextChanged += (_, _) =>
            {
                var selected = list.SelectedItem as ModelAnimationChoice;
                var query = search.Text.Trim();
                var filtered = choices.Where(choice => choice.FileLabel.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                    choice.Asset.VirtualPath.Contains(query, StringComparison.OrdinalIgnoreCase)).ToArray();
                list.ItemsSource = filtered;
                list.SelectedItem = selected is not null && filtered.Contains(selected) ? selected : null;
                empty.Visibility = filtered.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            };
            _modelFamilyAnimationDialog = dialog;
            var choice = await dialog.ShowAsync();
            if (ReferenceEquals(_modelFamilyAnimationDialog, dialog))
            {
                _modelFamilyAnimationDialog = null;
            }
            cancellation.Token.ThrowIfCancellationRequested();
            if (choice != ContentDialogResult.Primary || list.SelectedItem is not ModelAnimationChoice selectedChoice ||
                _disposed || generation != _animationKfLoadGeneration || !ReferenceEquals(scene, _scene))
            {
                return;
            }

            await BindCatalogChoiceAsync(scene, selectedChoice, generation, loader, cancellation.Token);
        }
        catch (OperationCanceledException)
        {
            // Replacement/disposal owns the next scene's status; canceled selections leave it alone.
        }
        catch (Exception failure) when (failure is not OutOfMemoryException and not StackOverflowException)
        {
            if (!_disposed && generation == _animationKfLoadGeneration && ReferenceEquals(scene, _scene))
            {
                _animationLoadStatus = Strings.GetFormat("Viewer_ModelFamilyFailed", failure.Message);
            }
        }
        finally
        {
            if (ReferenceEquals(_modelFamilyAnimationCancellation, cancellation))
            {
                _modelFamilyAnimationCancellation = null;
                _modelFamilyAnimationDialog = null;
            }
            if (!_disposed && generation == _animationKfLoadGeneration)
            {
                _animationKfLoadInProgress = false;
                SynchronizeAnimationControls();
            }
        }
    }

    private async Task PlayCatalogChoiceAsync(BethesdaViewerScene scene, ModelAnimationChoice choice)
    {
        if (_animationKfLoadInProgress || ModelFamilyAnimationLoader is not { } loader) return;
        var generation = ++_animationKfLoadGeneration;
        using var cancellation = new CancellationTokenSource();
        _modelFamilyAnimationCancellation = cancellation;
        _animationKfLoadInProgress = true;
        try
        {
            await BindCatalogChoiceAsync(scene, choice, generation, loader, cancellation.Token);
        }
        catch (OperationCanceledException) { }
        catch (Exception error) when (error is not OutOfMemoryException and not StackOverflowException)
        {
            if (ReferenceEquals(scene, _scene) && !cancellation.IsCancellationRequested)
                _animationLoadStatus = Strings.GetFormat("Viewer_ModelFamilyFailed", error.Message);
        }
        finally
        {
            if (ReferenceEquals(_modelFamilyAnimationCancellation, cancellation)) _modelFamilyAnimationCancellation = null;
            if (!_disposed && generation == _animationKfLoadGeneration)
            {
                _animationKfLoadInProgress = false;
                SynchronizeAnimationControls();
            }
        }
    }

    private async Task BindCatalogChoiceAsync(BethesdaViewerScene scene, ModelAnimationChoice choice, int generation,
        Func<BethesdaViewerScene, NifModelFamilyAnimationAsset, CancellationToken, Task<BethesdaViewerKfBindingResult>> loader,
        CancellationToken token)
    {
        if (IsActorBrowserPreview && _boundFamilyClips.TryGetValue((choice.Asset, choice.SequenceName), out var clip))
        {
            _renderSession!.SelectAnimationClip(clip);
            _animationLoadStatus = null;
            InvalidateViewport();
            return;
        }
        _animationLoadStatus = Strings.GetFormat("Viewer_ModelFamilyLoading", choice.Label);
        SynchronizeAnimationControls();
        var binding = await loader(scene, choice.Asset, token);
        token.ThrowIfCancellationRequested();
        if (_disposed || generation != _animationKfLoadGeneration || !ReferenceEquals(scene, _scene)) return;
        var firstClip = scene.AnimationClips.Count;
        if (choice.SequenceName is { } requested && !binding.AcceptedClips.Any(clip =>
                string.Equals(clip.Name, requested, StringComparison.OrdinalIgnoreCase)))
        {
            _animationLoadStatus = binding.Summary;
            return;
        }
        if (!ApplyKfBindingResult(scene, binding) || !IsActorBrowserPreview) return;
        _boundFamilyClips[(choice.Asset, null)] = firstClip;
        for (var i = 0; i < binding.AcceptedClips.Count; i++)
        {
            var name = binding.AcceptedClips[i].Name;
            _boundFamilyClips.TryAdd((choice.Asset, name), firstClip + i);
        }
        if (choice.SequenceName is { } nameToPlay && _boundFamilyClips.TryGetValue((choice.Asset, nameToPlay), out var selected))
            _renderSession?.SelectAnimationClip(selected);
        // Publishing the clips rebuilt the list before the bindings above were recorded, so it lists the new clips
        // in front under their own names. Rebuild it now, in the same UI turn: each bound clip is then shown by its
        // catalog row, and the rows are again the ones the user picked from.
        _comboClipNames = null;
        SynchronizeAnimationControls();
    }
}
