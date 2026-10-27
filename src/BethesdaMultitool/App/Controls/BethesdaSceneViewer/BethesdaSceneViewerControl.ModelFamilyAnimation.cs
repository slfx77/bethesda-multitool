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

    /// <summary>The source owner retains its lease while reading one chosen model-family animation.</summary>
    internal Func<BethesdaViewerScene, NifModelFamilyAnimationAsset, CancellationToken,
        Task<BethesdaViewerKfBindingResult>>? ModelFamilyAnimationLoader { get; set; }

    /// <summary>Cancels a pending selection/read when its scene is replaced or the viewer retires.</summary>
    private void CancelModelFamilyAnimationLoad()
    {
        _modelFamilyAnimationCancellation?.Cancel();
        _modelFamilyAnimationDialog?.Hide();
    }

    private async void AnimationLoadModelFamilyItem_Click(object sender, RoutedEventArgs e)
    {
        if (_disposed || _animationKfLoadInProgress || _scene is not { } scene ||
            scene.ModelFamilyAnimations is not { Animations.Count: > 0 } catalog ||
            ModelFamilyAnimationLoader is not { } loader)
            return;

        var generation = unchecked(++_animationKfLoadGeneration);
        using var cancellation = new CancellationTokenSource();
        _modelFamilyAnimationCancellation = cancellation;
        _animationKfLoadInProgress = true;
        try
        {
            SynchronizeAnimationControls();
            var list = new ListView
            {
                ItemsSource = catalog.Animations.Select(static asset => asset.RelativePath).ToArray(),
                SelectionMode = ListViewSelectionMode.Single,
                MaxHeight = 320,
                HorizontalAlignment = HorizontalAlignment.Stretch
            };
            AutomationProperties.SetAutomationId(list, "ViewerModelFamilyAnimations");
            AutomationProperties.SetName(list, Strings.Get("Viewer_ModelFamilyTitle"));
            var dialog = new ContentDialog
            {
                XamlRoot = XamlRoot,
                RequestedTheme = ActualTheme,
                Title = Strings.Get("Viewer_ModelFamilyTitle"),
                Content = list,
                PrimaryButtonText = Strings.Get("Viewer_ModelFamilyLoad"),
                CloseButtonText = Strings.Get("Button_Cancel.Content"),
                DefaultButton = ContentDialogButton.Primary,
                IsPrimaryButtonEnabled = false
            };
            RuntimeLocalization.Set(dialog, ContentDialog.TitleProperty, "Viewer_ModelFamilyTitle");
            RuntimeLocalization.Set(dialog, ContentDialog.PrimaryButtonTextProperty, "Viewer_ModelFamilyLoad");
            RuntimeLocalization.Set(dialog, ContentDialog.CloseButtonTextProperty, "Button_Cancel.Content");
            list.SelectionChanged += (_, _) => dialog.IsPrimaryButtonEnabled = list.SelectedItem is not null;
            _modelFamilyAnimationDialog = dialog;
            var choice = await dialog.ShowAsync();
            if (ReferenceEquals(_modelFamilyAnimationDialog, dialog)) _modelFamilyAnimationDialog = null;
            cancellation.Token.ThrowIfCancellationRequested();
            if (choice != ContentDialogResult.Primary || (uint)list.SelectedIndex >= (uint)catalog.Animations.Count)
                return;

            var asset = catalog.Animations[list.SelectedIndex];
            _animationLoadStatus = Strings.GetFormat("Viewer_ModelFamilyLoading", asset.RelativePath);
            SynchronizeAnimationControls();
            var binding = await loader(scene, asset, cancellation.Token);
            cancellation.Token.ThrowIfCancellationRequested();
            if (!_disposed && generation == _animationKfLoadGeneration && ReferenceEquals(scene, _scene))
                ApplyKfBindingResult(scene, binding);
        }
        catch (OperationCanceledException)
        {
            // Replacement/disposal owns the next scene's status; canceled selections leave it alone.
        }
        catch (Exception failure) when (failure is not OutOfMemoryException and not StackOverflowException)
        {
            if (!_disposed && generation == _animationKfLoadGeneration && ReferenceEquals(scene, _scene))
                _animationLoadStatus = Strings.GetFormat("Viewer_ModelFamilyFailed", failure.Message);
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
