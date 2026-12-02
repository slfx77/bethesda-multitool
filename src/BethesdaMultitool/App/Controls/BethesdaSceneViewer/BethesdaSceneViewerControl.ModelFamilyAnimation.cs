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
    private ContentDialog? _modelFamilyAnimationDialog;

    /// <summary>A retained catalog asset with a short label; duplicate filenames show their relative paths.</summary>
    /// <param name="Asset">Original catalog entry passed unchanged to its source owner's loader.</param>
    /// <param name="Label">Filename, or relative path when filenames collide.</param>
    private sealed record ModelAnimationChoice(NifModelFamilyAnimationAsset Asset, string Label);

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
            if (NeedsFamilyDiscovery(scene) && ModelFamilyCatalogLoader is { } discover)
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
            var names = catalog.Animations.GroupBy(asset => Path.GetFileName(asset.VirtualPath),
                StringComparer.OrdinalIgnoreCase).ToDictionary(group => group.Key, group => group.Count(),
                StringComparer.OrdinalIgnoreCase);
            var choices = catalog.Animations.Select(asset => new ModelAnimationChoice(asset,
                names[Path.GetFileName(asset.VirtualPath)] > 1 ? asset.RelativePath :
                    Path.GetFileName(asset.VirtualPath))).ToArray();
            var search = new TextBox();
            RuntimeLocalization.SetUid(search, "Viewer_AnimationSearch");
            AutomationProperties.SetAutomationId(search, "ViewerModelAnimationSearch");
            var list = new ListView
            {
                ItemsSource = choices,
                DisplayMemberPath = nameof(ModelAnimationChoice.Label),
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
                var filtered = choices.Where(choice => choice.Label.Contains(query, StringComparison.OrdinalIgnoreCase) ||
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

            var asset = selectedChoice.Asset;
            _animationLoadStatus = Strings.GetFormat("Viewer_ModelFamilyLoading", selectedChoice.Label);
            SynchronizeAnimationControls();
            var binding = await loader(scene, asset, cancellation.Token);
            cancellation.Token.ThrowIfCancellationRequested();
            if (!_disposed && generation == _animationKfLoadGeneration && ReferenceEquals(scene, _scene))
            {
                ApplyKfBindingResult(scene, binding);
            }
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
}
