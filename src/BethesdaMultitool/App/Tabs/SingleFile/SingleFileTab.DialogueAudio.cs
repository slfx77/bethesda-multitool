using BethesdaMultitool.Core.Analysis;
using BethesdaMultitool.Core.EsmView.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Semantic.LoadOrder;
using BethesdaMultitool.Localization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Slfx77.Multitool.Core.Browsing;

namespace BethesdaMultitool;

/// <summary>Connects original dialogue-response identities to the Explore source's audio controls.</summary>
public sealed partial class SingleFileTab
{
    /// <summary>
    ///     Shares the window source without transferring its ownership to the record pane. The Dialogue tab now has a
    ///     voice source for its supported media routes (DialoguePaneLayout.HasSpeech).
    /// </summary>
    internal void AttachDialogueAudioSource(BrowserSnapshot snapshot)
    {
        ClearDialogueSpeakerSelection();
        DialogueAudioPanel.SetSource(snapshot);
        _dialogueHasVoiceSource = true;
        _dialogueRowCallbacks = null;
        ApplyDialoguePaneLayout();
    }

    /// <summary>
    ///     The opened row's one Play button (QUEST-DIALOGUE-UI P3-MINIMAL, the main session's R2): an icon button at
    ///     the right end of the row's first line. For a multipart INFO it offers each part's own audio and animation.
    ///     The button is omitted where the tab has no speech panel
    ///     (DialoguePaneLayout.HasSpeech: Morrowind, Fallout 3, New Vegas or Skyrim with a voice source), no part, or
    ///     a Morrowind INFO that names no voice file (MorrowindVoiceLine.OffersPlay, MW-XBOX-VOICE).
    /// </summary>
    private Button? BuildDialoguePlayButton(DialogueRecord info)
    {
        if (!DialogueHasSpeech || info.Responses.Count == 0) return null;
        if (!Core.Media.Audio.Dialogue.MorrowindVoiceLine.OffersPlay(info)) return null;
        var number = DialogueParts.StoredNumber(info, 0);
        var button = new Button
        {
            Tag = (info, 0),
            Content = new FontIcon { Glyph = "\uE768", FontSize = 14 },
            Style = DialogueTreeRenderer.TextStyle("SubtleButtonStyle"),
            VerticalAlignment = VerticalAlignment.Top
        };
        var multiple = info.Responses.Count > 1 && Core.Media.Audio.Dialogue.MorrowindVoiceLine.StoredPath(info) is null;
        var name = DialogueStrings.GetString(multiple ? "Dialogue_ChooseResponsePart" : "Dialogue_Play");
        AutomationProperties.SetName(button, name);
        AutomationProperties.SetAutomationId(button, $"DialogueAudio.Response.{info.FormId:X8}.{number}");
        ToolTipService.SetToolTip(button, name);
        if (multiple)
        {
            var menu = new MenuFlyout();
            for (var index = 0; index < info.Responses.Count; index++)
            {
                var partNumber = DialogueParts.StoredNumber(info, index);
                var ordinalLabel = index + 1;
                var text = info.Responses[index].Text?.Trim();
                var item = new MenuFlyoutItem
                {
                    Text = string.IsNullOrEmpty(text) ? ordinalLabel.ToString(System.Globalization.CultureInfo.CurrentCulture)
                        : $"{ordinalLabel}. {text}",
                    Tag = (info, index)
                };
                AutomationProperties.SetAutomationId(item, $"DialogueAudio.Response.{info.FormId:X8}.{partNumber}.{index}");
                item.Click += DialogueAudioResponse_Click;
                menu.Items.Add(item);
            }
            button.Flyout = menu;
        }
        else
        {
            button.Click += DialogueAudioResponse_Click;
        }
        return button;
    }

    private DialogueRecord? _preparedDialogueRow;
    private int _preparedDialoguePart;
    private long _dialogueMediaRequest;
    private DialogueRecord? _dialogueSpeakerInfo;
    private DialogueSpeakerCard? _dialogueSpeakerCard;

    private void ClearDialogueSpeakerSelection()
    {
        _dialogueMediaRequest++;
        _dialogueSpeakerInfo = null;
        _dialogueSpeakerCard = null;
        _preparedDialogueRow = null;
        ForgetClassicSpeakerLine();
        DialogueAudioPanel.ResetResponse();
        RuntimeLocalization.SetText(DialogueCompactTitle, "Dialogue_Speech_Empty.Text");
        DialogueSpeakerTitle.Visibility = DialogueSpeakerRecord.Visibility = Visibility.Collapsed;
        RuntimeLocalization.SetText(DialogueSpeechEmptyText, "Dialogue_Speech_Empty.Text");
    }

    private void ShowDialogueSpeakerSelection(int? selectedIndex)
    {
        var index = selectedIndex ?? (_dialogueChain.Count == 1 ? 0 : -1);
        if (index < 0 || index >= _dialogueChain.Count || index >= _dialoguePlanRows.Count)
        {
            ClearDialogueSpeakerSelection();
            return;
        }

        var info = _dialogueChain[index].Info;
        var part = _currentDialogueStep is { } step && step.SelectedResponseFormId == info.FormId
            ? step.SelectedPartOrdinal : 0;
        if (part >= info.Responses.Count && part != 0)
        {
            part = 0;
            _currentDialogueStep = DialogueStepRules.WithPart(_currentDialogueStep!, part);
        }
        SetDialogueSpeakerSelection(info, _dialoguePlanRows[index], part);
    }

    private void SetDialogueSpeakerSelection(DialogueRecord info, ResponseRow row, int part)
    {
        if (_dialogueSpeakerInfo is not null && !ReferenceEquals(info, _dialogueSpeakerInfo))
        {
            ClearDialogueSpeakerSelection();
        }

        _dialogueSpeakerInfo = info;
        var card = DialogueSpeakerCards.For(info, row, part, DialogueStrings, IsFormIdNavigable);
        _dialogueSpeakerCard = card;
        DialogueAudioPanel.ShowCard(card, info.Classic?.SpeakerRoleKey == "Dialogue_Speaker_QuestGiver",
            DialogueGame == BethesdaGame.Battlespire);
        RuntimeLocalization.Bind(DialogueCompactTitle, TextBlock.TextProperty, card.Title.Resolve);
        RuntimeLocalization.Bind(DialogueSpeakerTitle, TextBlock.TextProperty, card.Title.Resolve);
        DialogueSpeakerTitle.Visibility = Visibility.Visible;
        DialogueSpeakerRecord.Visibility = card.SpeakerRecordFormId.HasValue ? Visibility.Visible : Visibility.Collapsed;
    }

    private void DialogueSpeakerRecord_Click(object sender, RoutedEventArgs args)
    {
        if (_dialogueSpeakerCard?.SpeakerRecordFormId is { } id && IsFormIdNavigable(id))
        {
            NavigateToFormId(id);
        }
    }

    /// <summary>Prepare the selected row without starting its native player. Repainting the list retains playback.</summary>
    private void PreviewDialogueSelection(DialogueRecord? info)
    {
        info ??= _dialogueSpeakerInfo;
        var part = _dialogueSpeakerCard?.Key.PartIndex ?? 0;
        if (ReferenceEquals(info, _preparedDialogueRow) && part == _preparedDialoguePart) return;
        _preparedDialogueRow = info;
        _preparedDialoguePart = part;
        if (info?.Classic is not null) return;
        if (!DialogueHasSpeech || info is null || info.Responses.Count == 0 ||
            !Core.Media.Audio.Dialogue.MorrowindVoiceLine.OffersPlay(info))
        {
            DialogueAudioPanel.ResetMedia();
            return;
        }

        _ = ShowDialoguePartAsync(info, part);
    }

    /// <summary>Retains original response numbering and uses parsed voice identity without inventing a default voice.</summary>
    private async void DialogueAudioResponse_Click(object sender, RoutedEventArgs args)
    {
        var (info, index) = ((DialogueRecord, int))((FrameworkElement)sender).Tag;
        if (!ReferenceEquals(_dialogueInfoById.GetValueOrDefault(info.FormId), info) ||
            !ReferenceEquals(_selectedResponseNode?.Info, info) || _currentDialogueStep is not { } step)
        {
            return;
        }

        var row = _dialoguePlanRows.FirstOrDefault(item => item.InfoFormId == info.FormId)
            ?? ResponseRowPlan.Row(info, 0, ResolveSpeakerName, ResponseWhen.None, false, DialogueStrings, game: DialogueGame);
        _currentDialogueStep = DialogueStepRules.WithPart(step, index);
        SetDialogueSpeakerSelection(info, row, index);
        _preparedDialogueRow = info;
        _preparedDialoguePart = index;
        await ShowDialoguePartAsync(info, index);
    }

    private async Task ShowDialoguePartAsync(DialogueRecord info, int index)
    {
        var request = ++_dialogueMediaRequest;
        // MW-XBOX-VOICE: a Morrowind INFO names its own file (SNAM); there is no plugin or voice type to resolve.
        if (Core.Media.Audio.Dialogue.MorrowindVoiceLine.StoredPath(info) is { } voiceLine)
        {
            await DialogueAudioPanel.ShowVoiceLineAsync(voiceLine);
            return;
        }

        var number = DialogueParts.StoredNumber(info, index);
        var records = _session.EffectiveRecords;
        // Fallout INFO speaker hints can describe an optional condition. Resolve the actual voice
        // candidate first; its compatible actors are selected afterward from the effective INFO.
        var voiceId = records?.Game == BethesdaGame.Skyrim
            ? info.SpeakerVoiceTypeFormId ?? records.Npcs.FirstOrDefault(npc => npc.FormId == info.SpeakerFormId)?.VoiceType
            : null;
        var voice = voiceId is { } id
            ? records?.VoiceTypes.FirstOrDefault(item => item.FormId == id)?.EditorId : null;
        var origin = LoadOrderAudioOrigin.Resolve(info, _session.LoadOrder.SelectedView?.Index,
            _session.FilePath, _session.IsEsmFile);
        AnalysisResult? mountedAnalysis;
        if (string.Equals(origin.RecordPath, _session.FilePath, StringComparison.OrdinalIgnoreCase))
        {
            mountedAnalysis = _mountedPlugin is null ? null : _session.AnalysisResult;
        }
        else
        {
            mountedAnalysis = _session.LoadOrder.Entries.FirstOrDefault(entry => string.Equals(entry.FilePath,
                origin.RecordPath, StringComparison.OrdinalIgnoreCase))?.MountedAnalysis;
        }
        // Oblivion has no selection view; its speaker preview reads the opened plugin's records and actors.
        var sourceGeneration = _navAuthority.SourceGeneration;
        var topic = _currentDialogueTopic;
        var saved = _currentDialogueStep?.SelectedResponseFormId == info.FormId ? _currentDialogueStep : null;
        void SaveChoice(DialogueVoiceChoice? voiceChoice, uint? chosenSpeaker)
        {
            if (request != _dialogueMediaRequest || _navAuthority.SourceGeneration != sourceGeneration ||
                !ReferenceEquals(_currentDialogueTopic, topic) ||
                !ReferenceEquals(_selectedResponseNode?.Info, info) || _currentDialogueStep is not { } current ||
                current.SelectedResponseFormId != info.FormId || current.SelectedPartOrdinal != index) return;
            _currentDialogueStep = DialogueStepRules.WithSpeaker(DialogueStepRules.WithVoice(current, voiceChoice), chosenSpeaker);
        }
        await DialogueAudioPanel.ShowResponseAsync(origin.InfoFormId, number,
            origin.RecordPath, origin.UsePluginHeader, voice, _session.LoadOrder.SelectedView,
            _session.FilePath, _session.NpcBsaDirectory, info.SpeakerFormId, info,
            DialogueOblivionSpeechSource.FromSession(_session, _mountedPlugin), info.Responses[index].SpeakerAnimationFormId,
            mountedAnalysis, saved?.ChosenVoice, saved?.ChosenSpeakerFormId, SaveChoice);
    }
}
