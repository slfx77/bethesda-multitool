using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Media.Audio.Dialogue;
using BethesdaMultitool.Core.Media.Audio.Lip;
using BethesdaMultitool.Localization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Slfx77.Multitool.Core.Browsing;

namespace BethesdaMultitool;

/// <summary>Captures an explicitly selected, read-only New Vegas INI for this source's speaking actors.</summary>
public sealed partial class DialogueAudioControl
{
    private readonly StackPanel _speechHeadSettingsControls = new() { Spacing = 8, Visibility = Visibility.Collapsed };
    private readonly TextBox _speechHeadSettingsPath = new() { MinWidth = 0 };
    private readonly Button _speechHeadSettingsApply = new();
    private readonly Button _speechHeadSettingsDefaults = new();
    private readonly TextBlock _speechHeadSettingsStatus = new() { TextWrapping = TextWrapping.Wrap };
    private FnvSpeechHeadSettings? _speechHeadSettings;
    private CancellationTokenSource? _speechHeadSettingsRequest;
    private bool _speechHeadSettingsInvalid;

    /// <summary>Adds optional source input beside the existing plugin and voice identity fields.</summary>
    private void InitializeSpeechHeadSettingsControls(StackPanel details)
    {
        RuntimeLocalization.Set(_speechHeadSettingsPath, TextBox.HeaderProperty, "DialogueSpeech_HeadSettingsPath");
        RuntimeLocalization.Set(_speechHeadSettingsPath, AutomationProperties.NameProperty, "DialogueSpeech_HeadSettingsPath");
        RuntimeLocalization.Set(_speechHeadSettingsPath, TextBox.PlaceholderTextProperty, "DialogueSpeech_HeadSettingsPathHint");
        RuntimeLocalization.Set(_speechHeadSettingsApply, ContentControl.ContentProperty, "DialogueSpeech_HeadSettingsApply");
        RuntimeLocalization.Set(_speechHeadSettingsDefaults, ContentControl.ContentProperty, "DialogueSpeech_HeadSettingsDefaults");
        RuntimeLocalization.Set(_speechHeadSettingsStatus, TextBlock.TextProperty, "DialogueSpeech_HeadSettingsDefaultStatus");
        AutomationProperties.SetAutomationId(_speechHeadSettingsPath, "DialogueSpeech.HeadSettingsPath");
        AutomationProperties.SetAutomationId(_speechHeadSettingsApply, "DialogueSpeech.HeadSettingsApply");
        AutomationProperties.SetAutomationId(_speechHeadSettingsDefaults, "DialogueSpeech.HeadSettingsDefaults");
        AutomationProperties.SetAutomationId(_speechHeadSettingsStatus, "DialogueSpeech.HeadSettingsStatus");
        _speechHeadSettingsApply.Click += SpeechHeadSettingsApply_Click;
        _speechHeadSettingsDefaults.Click += SpeechHeadSettingsDefaults_Click;
        _speechHeadSettingsControls.Children.Add(_speechHeadSettingsPath);
        _speechHeadSettingsControls.Children.Add(_speechHeadSettingsApply);
        _speechHeadSettingsControls.Children.Add(_speechHeadSettingsDefaults);
        _speechHeadSettingsControls.Children.Add(_speechHeadSettingsStatus);
        details.Children.Add(_speechHeadSettingsControls);
    }

    /// <summary>Enables this source input only where the original engine's head-setting mapping is qualified.</summary>
    private void UpdateSpeechHeadSettingsControls()
    {
        var available = !_disposed && _snapshot is not null &&
                        _speechSelection?.Records.Game == BethesdaGame.FalloutNewVegas;
        _speechHeadSettingsControls.Visibility = available ? Visibility.Visible : Visibility.Collapsed;
        _speechHeadSettingsPath.IsEnabled = available;
        _speechHeadSettingsApply.IsEnabled = available;
        _speechHeadSettingsDefaults.IsEnabled = available &&
            (_speechHeadSettings is not null || _speechHeadSettingsInvalid || _speechHeadSettingsRequest is not null);
    }

    /// <summary>Retires the old pose before loading one immutable configuration without restarting its audio clock.</summary>
    private async void SpeechHeadSettingsApply_Click(object sender, RoutedEventArgs args)
    {
        if (_disposed || _snapshot is not { } snapshot ||
            _speechSelection?.Records.Game != BethesdaGame.FalloutNewVegas) return;
        CancelSpeechHeadSettingsRead();
        RetireSpeech();
        _speechHeadSettings = null;
        _speechHeadSettingsInvalid = true;
        var path = _speechHeadSettingsPath.Text.Trim();
        var request = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token, snapshot.CancellationToken);
        _speechHeadSettingsRequest = request;
        UpdateSpeechHeadSettingsControls();
        RuntimeLocalization.Set(_speechHeadSettingsStatus, TextBlock.TextProperty, "DialogueSpeech_HeadSettingsLoading");
        RuntimeLocalization.Set(_speechStatus, TextBlock.TextProperty, "DialogueSpeech_HeadSettingsLoading");
        RestartSpeechWithHeadSettings();
        await TrackSourceWorkAsync(() => ReadSpeechHeadSettingsAsync(snapshot, path, request));
    }

    /// <summary>Publishes only the latest explicit read for this source; response selection does not change that input.</summary>
    private async Task ReadSpeechHeadSettingsAsync(BrowserSnapshot snapshot, string path, CancellationTokenSource request)
    {
        try
        {
            var settings = await Task.Run(() => FnvSpeechHeadSettings.ReadAsync(path, request.Token), request.Token);
            request.Token.ThrowIfCancellationRequested();
            if (!IsSpeechHeadSettingsCurrent(snapshot, request)) return;
            _speechHeadSettings = settings;
            _speechHeadSettingsInvalid = false;
            RuntimeLocalization.Set(_speechHeadSettingsStatus, TextBlock.TextProperty, "DialogueSpeech_HeadSettingsSelected",
                settings.SourcePath, settings.Pitch, settings.Roll, settings.Yaw, settings.SourceSha256);
            if (_speechSelection?.Records.Game == BethesdaGame.FalloutNewVegas)
                RuntimeLocalization.Set(_speechStatus, TextBlock.TextProperty, "DialogueSpeech_ChooseSpeaker");
            RestartSpeechWithHeadSettings();
        }
        catch (OperationCanceledException)
        {
            // Source replacement, another Apply, or Use defaults has already retired this input.
        }
        catch (Exception exception)
        {
            if (IsSpeechHeadSettingsCurrent(snapshot, request))
            {
                _speechHeadSettings = null;
                _speechHeadSettingsInvalid = true;
                RuntimeLocalization.Set(_speechHeadSettingsStatus, TextBlock.TextProperty,
                    "DialogueSpeech_HeadSettingsFailed", exception.Message);
                if (_speechSelection?.Records.Game == BethesdaGame.FalloutNewVegas)
                {
                    _speechHeadSettingsRequest = null;
                    RestartSpeechWithHeadSettings();
                    RuntimeLocalization.Set(_speechStatus, TextBlock.TextProperty, "DialogueSpeech_HeadSettingsRequired");
                    ShowSourceDetails();
                }
            }
        }
        finally
        {
            if (ReferenceEquals(_speechHeadSettingsRequest, request)) _speechHeadSettingsRequest = null;
            request.Dispose();
            if (!_disposed) UpdateSpeechHeadSettingsControls();
        }
    }

    /// <summary>Rejects late configuration publication after source replacement or a newer explicit choice.</summary>
    private bool IsSpeechHeadSettingsCurrent(BrowserSnapshot snapshot, CancellationTokenSource request) =>
        !_disposed && ReferenceEquals(snapshot, _snapshot) &&
        ReferenceEquals(request, _speechHeadSettingsRequest) && !snapshot.CancellationToken.IsCancellationRequested;

    /// <summary>Restores the existing witnessed defaults without modifying any configuration file.</summary>
    private void SpeechHeadSettingsDefaults_Click(object sender, RoutedEventArgs args)
    {
        if (_disposed || _speechSelection?.Records.Game != BethesdaGame.FalloutNewVegas) return;
        RetireSpeech();
        ClearSpeechHeadSettings();
        UpdateSpeechHeadSettingsControls();
        RuntimeLocalization.Set(_speechStatus, TextBlock.TextProperty, "DialogueSpeech_ChooseSpeaker");
        RestartSpeechWithHeadSettings();
    }

    /// <summary>Reprepares only the actor against the retained native audio transport and selected response.</summary>
    private void RestartSpeechWithHeadSettings()
    {
        if (_disposed || _speechSelection?.Records.Game != BethesdaGame.FalloutNewVegas ||
            _snapshot is not { } snapshot || _nativeSession.Player is null ||
            _matches.SelectedItem is not ComboBoxItem { Tag: DialogueAudioCandidate candidate }) return;
        StartSpeechPreparation(snapshot, candidate, _generation);
    }

    /// <summary>Cancels a prior read while its tracked operation retains responsibility for disposing the request.</summary>
    private void CancelSpeechHeadSettingsRead()
    {
        var request = _speechHeadSettingsRequest;
        _speechHeadSettingsRequest = null;
        request?.Cancel();
    }

    /// <summary>Clears configuration on source replacement or shutdown, retaining it across same-source responses.</summary>
    private void ClearSpeechHeadSettings()
    {
        CancelSpeechHeadSettingsRead();
        _speechHeadSettings = null;
        _speechHeadSettingsInvalid = false;
        _speechHeadSettingsPath.Text = string.Empty;
        RuntimeLocalization.Set(_speechHeadSettingsStatus, TextBlock.TextProperty, "DialogueSpeech_HeadSettingsDefaultStatus");
    }
}
