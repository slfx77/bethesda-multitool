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
    ///     voice source, so its speech column and its rows' Play buttons appear (DialoguePaneLayout.HasSpeech).
    /// </summary>
    internal void AttachDialogueAudioSource(BrowserSnapshot snapshot)
    {
        DialogueAudioPanel.SetSource(snapshot);
        _dialogueHasVoiceSource = true;
        _dialogueRowCallbacks = null;
        ApplyDialoguePaneLayout();
    }

    /// <summary>
    ///     The opened row's one Play button (QUEST-DIALOGUE-UI P3-MINIMAL, the main session's R2): an icon button at
    ///     the right end of the row's first line that plays the response's first part in the speech column, as the
    ///     first of the former row of audio buttons did; null where the tab has no speech panel
    ///     (DialoguePaneLayout.HasSpeech: Morrowind, Fallout 3, New Vegas or Skyrim with a voice source), no part, or
    ///     a Morrowind INFO that names no voice file (MorrowindVoiceLine.OffersPlay, MW-XBOX-VOICE).
    /// </summary>
    private Button? BuildDialoguePlayButton(DialogueRecord info)
    {
        if (!DialogueHasSpeech || info.Responses.Count == 0) return null;
        if (!Core.Media.Audio.Dialogue.MorrowindVoiceLine.OffersPlay(info)) return null;
        var number = info.AudioSourceResponseNumbers.Count > 0
            ? info.AudioSourceResponseNumbers[0] : info.Responses[0].ResponseNumber;
        var button = new Button
        {
            Tag = (info, 0),
            Content = new FontIcon { Glyph = "\uE768", FontSize = 14 },
            Style = DialogueTreeRenderer.TextStyle("SubtleButtonStyle"),
            VerticalAlignment = VerticalAlignment.Top
        };
        var name = DialogueStrings.GetString("Dialogue_Play");
        AutomationProperties.SetName(button, name);
        AutomationProperties.SetAutomationId(button, $"DialogueAudio.Response.{info.FormId:X8}.{number}");
        ToolTipService.SetToolTip(button, name);
        button.Click += DialogueAudioResponse_Click;
        return button;
    }

    /// <summary>Retains original response numbering and uses parsed voice identity without inventing a default voice.</summary>
    private async void DialogueAudioResponse_Click(object sender, RoutedEventArgs args)
    {
        var (info, index) = ((DialogueRecord, int))((Button)sender).Tag;
        // MW-XBOX-VOICE: a Morrowind INFO names its own file (SNAM); there is no plugin or voice type to resolve.
        if (Core.Media.Audio.Dialogue.MorrowindVoiceLine.StoredPath(info) is { } voiceLine)
        {
            await DialogueAudioPanel.ShowVoiceLineAsync(voiceLine);
            return;
        }

        var number = index < info.AudioSourceResponseNumbers.Count
            ? info.AudioSourceResponseNumbers[index] : info.Responses[index].ResponseNumber;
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
        // Oblivion has no selection view; its speaker preview reads the opened plugin's records and actors.
        await DialogueAudioPanel.ShowResponseAsync(origin.InfoFormId, number,
            origin.RecordPath, origin.UsePluginHeader, voice, _session.LoadOrder.SelectedView,
            _session.FilePath, _session.NpcBsaDirectory, info.SpeakerFormId, info,
            DialogueOblivionSpeechSource.FromSession(_session));
    }
}
