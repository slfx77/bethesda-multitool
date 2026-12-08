using BethesdaMultitool.Core.Analysis;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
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
        _preparedDialogueRow = null;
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
        var number = DialoguePartNumber(info, 0);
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
                var partNumber = DialoguePartNumber(info, index);
                var text = info.Responses[index].Text?.Trim();
                var item = new MenuFlyoutItem
                {
                    Text = string.IsNullOrEmpty(text) ? partNumber.ToString(System.Globalization.CultureInfo.CurrentCulture)
                        : $"{partNumber}. {text}",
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

    private static byte DialoguePartNumber(DialogueRecord info, int index) =>
        index < info.AudioSourceResponseNumbers.Count ? info.AudioSourceResponseNumbers[index] : info.Responses[index].ResponseNumber;

    private DialogueRecord? _preparedDialogueRow;

    /// <summary>Prepare the selected row without starting its native player. Repainting the list retains playback.</summary>
    private void PreviewDialogueSelection(DialogueRecord? info)
    {
        if (ReferenceEquals(info, _preparedDialogueRow)) return;
        _preparedDialogueRow = info;
        if (info?.Classic is not null) return;
        if (!DialogueHasSpeech || info is null || info.Responses.Count == 0 ||
            !Core.Media.Audio.Dialogue.MorrowindVoiceLine.OffersPlay(info))
        {
            DialogueAudioPanel.ResetResponse();
            return;
        }

        _ = ShowDialoguePartAsync(info, 0);
    }

    /// <summary>Retains original response numbering and uses parsed voice identity without inventing a default voice.</summary>
    private async void DialogueAudioResponse_Click(object sender, RoutedEventArgs args)
    {
        var (info, index) = ((DialogueRecord, int))((FrameworkElement)sender).Tag;
        _preparedDialogueRow = info;
        await ShowDialoguePartAsync(info, index);
    }

    private async Task ShowDialoguePartAsync(DialogueRecord info, int index)
    {
        // MW-XBOX-VOICE: a Morrowind INFO names its own file (SNAM); there is no plugin or voice type to resolve.
        if (Core.Media.Audio.Dialogue.MorrowindVoiceLine.StoredPath(info) is { } voiceLine)
        {
            await DialogueAudioPanel.ShowVoiceLineAsync(voiceLine);
            return;
        }

        var number = DialoguePartNumber(info, index);
        var records = _session.EffectiveRecords;
        // The panel takes the voice types from the INFO's speaker (DialogueVoiceTypes) and offers the load order's
        // plugins as check boxes; nothing is typed (owner, 2026-12-08). Fallout INFO speaker hints can describe an
        // optional condition, so the voice files are found first and compatible actors chosen afterward.
        var view = _session.LoadOrder.SelectedView;
        IReadOnlyList<string> plugins = view is not null
            ? view.Order.Entries.Select(entry => entry.Name).ToArray()
            : new[] { _session.FilePath }.Concat(_session.LoadOrder.Entries.Select(entry => entry.FilePath))
                .Where(path => !string.IsNullOrEmpty(path)).Select(path => Path.GetFileName(path!)).ToArray();
        var origin = LoadOrderAudioOrigin.Resolve(info, view?.Index,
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
        await DialogueAudioPanel.ShowResponseAsync(origin.InfoFormId, number,
            origin.RecordPath, origin.UsePluginHeader, plugins, records, view,
            _session.FilePath, _session.NpcBsaDirectory, info.SpeakerFormId, info,
            DialogueOblivionSpeechSource.FromSession(_session, _mountedPlugin), info.Responses[index].SpeakerAnimationFormId,
            mountedAnalysis);
    }
}
