// SPDX-License-Identifier: 0BSD
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Localization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace BethesdaMultitool;

public sealed partial class SingleFileTab
{
    private string? _npcHavokAnimationPath;
    private string? _npcHavokSkeletonPath;
    private ContentDialog? _npcHavokDialog;

    /// <summary>Keeps explicit native preview selection out of independently composed exports and tiles.</summary>
    /// <returns>The ordinary composition options plus only this actor preview's selected source pair.</returns>
    private NpcRenderOptions BuildNpcPreviewOptions() => BuildNpcRenderOptions() with
    {
        HavokAnimationPath = _npcHavokAnimationPath,
        HavokSkeletonPath = _npcHavokSkeletonPath
    };

    /// <summary>Retires the selected pair when its actor/source owner changes.</summary>
    private void ClearNpcHavokSelection()
    {
        _npcHavokAnimationPath = null;
        _npcHavokSkeletonPath = null;
        _npcHavokDialog?.Hide();
    }

    /// <summary>Selects exact virtual paths from the actor's retained source plan, without guessing an idle.</summary>
    private async void NpcSceneViewer_HavokAnimationRequested(object? sender, EventArgs e)
    {
        if (_npcHavokDialog is not null || _npcViewerDisposed || IsActorInventoryPreviewBlocked ||
            _npcViewerLoadTask is { IsCompleted: false } || _npcFileOperationInProgress ||
            _npcBatchCts is not null || _npcRenderOptionDebounce is not null ||
            _npcBrowserService is not { } service || _npcViewerScene is not { } scene ||
            NpcListView.SelectedItem is not Core.Formats.Nif.Rendering.Npc.NpcListItem npc)
        {
            return;
        }

        var generation = _npcViewerLoadGeneration;
        var options = BuildNpcRenderOptions();
        var animation = new TextBox { Text = _npcHavokAnimationPath ?? string.Empty };
        var skeleton = new TextBox { Text = _npcHavokSkeletonPath ?? string.Empty };
        RuntimeLocalization.SetUid(animation, "Viewer_HavokAnimationPath");
        RuntimeLocalization.SetUid(skeleton, "Viewer_HavokSkeletonPath");
        AutomationProperties.SetAutomationId(animation, "ActorHavokAnimationPath");
        AutomationProperties.SetAutomationId(skeleton, "ActorHavokSkeletonPath");
        var explanation = new TextBlock { TextWrapping = TextWrapping.Wrap };
        RuntimeLocalization.SetText(explanation, "Viewer_HavokSelectionHelp");
        var panel = new StackPanel { Spacing = 12, MinWidth = 320, MaxWidth = 480 };
        panel.Children.Add(explanation);
        panel.Children.Add(animation);
        panel.Children.Add(skeleton);
        var dialog = new ContentDialog
        {
            Content = panel,
            XamlRoot = XamlRoot,
            DefaultButton = ContentDialogButton.Primary,
            IsSecondaryButtonEnabled = BuildNpcPreviewOptions().HasHavokSelection
        };
        RuntimeLocalization.Set(dialog, ContentDialog.TitleProperty, "Viewer_HavokSelectionDialog.Title");
        RuntimeLocalization.Set(dialog, ContentDialog.PrimaryButtonTextProperty, "Viewer_HavokSelectionDialog.PrimaryButtonText");
        RuntimeLocalization.Set(dialog, ContentDialog.SecondaryButtonTextProperty, "Viewer_HavokSelectionDialog.SecondaryButtonText");
        RuntimeLocalization.Set(dialog, ContentDialog.CloseButtonTextProperty, "Button_Cancel.Content");
        _npcHavokDialog = dialog;
        void UpdateAdmission(object textSender, TextChangedEventArgs args) =>
            dialog.IsPrimaryButtonEnabled = !string.IsNullOrWhiteSpace(animation.Text) &&
                                            !string.IsNullOrWhiteSpace(skeleton.Text);
        animation.TextChanged += UpdateAdmission;
        skeleton.TextChanged += UpdateAdmission;
        dialog.IsPrimaryButtonEnabled = !string.IsNullOrWhiteSpace(animation.Text) &&
                                        !string.IsNullOrWhiteSpace(skeleton.Text);
        try
        {
            var result = await dialog.ShowAsync();
            if (_npcViewerDisposed || generation != _npcViewerLoadGeneration ||
                !ReferenceEquals(service, _npcBrowserService) || !ReferenceEquals(scene, _npcViewerScene) ||
                !IsCurrentNpcSelection(npc) || !Equals(options, BuildNpcRenderOptions()) ||
                result == ContentDialogResult.None)
            {
                return;
            }

            var selected = options with
            {
                HavokAnimationPath = result == ContentDialogResult.Primary ? animation.Text.Trim() : null,
                HavokSkeletonPath = result == ContentDialogResult.Primary ? skeleton.Text.Trim() : null
            };
            if (selected.HasHavokSelection && !selected.CanBindHavok(scene.Game, npc.IsCreature))
            {
                RestoreNpcAfterHavokFailure(scene, Strings.Get("Viewer_HavokUnsupported"));
                return;
            }

            _npcHavokAnimationPath = selected.HavokAnimationPath;
            _npcHavokSkeletonPath = selected.HavokSkeletonPath;
            NpcNativeViewerWarning.IsOpen = false;
            var load = LoadNpcIntoViewerAsync(npc);
            _npcViewerLoadTask = load;
            RefreshNpcInteractionState();
            await load;
        }
        catch (Exception exception) when (exception is not OutOfMemoryException and not StackOverflowException)
        {
            if (!_npcViewerDisposed && generation == _npcViewerLoadGeneration &&
                ReferenceEquals(service, _npcBrowserService) && IsCurrentNpcSelection(npc))
            {
                RestoreNpcAfterHavokFailure(_npcViewerScene, exception.Message);
            }
        }
        finally
        {
            animation.TextChanged -= UpdateAdmission;
            skeleton.TextChanged -= UpdateAdmission;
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
    private void RestoreNpcAfterHavokFailure(BethesdaViewerScene? previousScene, string reason)
    {
        if (previousScene is not null && !ReferenceEquals(previousScene, _npcViewerScene))
        {
            _npcViewerScene = previousScene;
            NpcSceneViewer.SetScene(previousScene);
        }
        NpcNativeViewerWarning.Message = Strings.GetFormat("Viewer_HavokFailed", reason);
        NpcNativeViewerWarning.IsOpen = true;
    }
}
