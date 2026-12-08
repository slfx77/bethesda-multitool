using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.App;

/// <summary>The dialogue picker preserves deliberate compatible choices and does not invent generic speakers.</summary>
public sealed class DialogueFalloutSpeakerChoicesTests
{
    /// <summary>A compatible explicit choice is retained even when INFO identifies another compatible actor.</summary>
    [Fact]
    public void CompatibleManualChoiceWinsOverAutomaticAttribution()
    {
        var manual = new DialogueSpeakerOption(1, "Manual");
        var declared = new DialogueSpeakerOption(2, "Declared");
        var choices = new DialogueFalloutSpeakerChoices([manual, declared], declared.FormId);

        Assert.Same(manual, choices.Select(manual.FormId));
    }

    /// <summary>A previous incompatible actor is dropped in favor of the proven source attribution.</summary>
    [Fact]
    public void IncompatibleManualChoiceCannotSurviveCandidateChange()
    {
        var declared = new DialogueSpeakerOption(2, "Declared");
        var choices = new DialogueFalloutSpeakerChoices([declared], declared.FormId);

        Assert.Same(declared, choices.Select(1));
    }

    /// <summary>Even a single generic-voice candidate requires a deliberate user choice.</summary>
    [Theory]
    [InlineData(null)]
    [InlineData(1u)]
    public void GenericVoiceDoesNotIdentifyAnActor(uint? previous)
    {
        var compatible = new DialogueSpeakerOption(2, "Compatible");
        var choices = new DialogueFalloutSpeakerChoices([compatible], null);

        Assert.Null(choices.Select(previous));
        Assert.Same(compatible, choices.Select(compatible.FormId));
    }

    /// <summary>An attribution outside the compatible set cannot become a selectable actor.</summary>
    [Fact]
    public void IncompatibleDeclaredSpeakerIsNotSelected()
    {
        var choices = new DialogueFalloutSpeakerChoices([new DialogueSpeakerOption(2, "Compatible")], 1);

        Assert.Null(choices.Select(null));
    }

    /// <summary>Windows event wiring keeps native audio playable and prevents stale actor publication.</summary>
    [Fact]
    public void FalloutFilteringUsesPreparedCandidateAndSelectedInfo()
    {
        var audio = SourceContract.ReadSource("src", "BethesdaMultitool", "App", "Controls", "DialogueAudioControl.cs");
        var speech = SourceContract.ReadSource("src", "BethesdaMultitool", "App", "Controls", "DialogueAudioControl.Speech.cs");
        var row = SourceContract.ReadAppSource("SingleFileTab.DialogueAudio.cs");
        var lookup = SourceContract.Extract(row, "private async Task ShowDialoguePartAsync(", "\n    }");
        // The voice types come from the speaker inside the panel (DialogueVoiceTypes), for every game alike.
        Assert.DoesNotContain("BethesdaGame.Skyrim", lookup, StringComparison.Ordinal);
        Assert.Contains("origin.UsePluginHeader, plugins, records, view,", lookup, StringComparison.Ordinal);
        Assert.Contains("LoadOrderAudioOrigin.Resolve(info,", lookup, StringComparison.Ordinal);
        Assert.Contains("info.SpeakerFormId, info,", lookup, StringComparison.Ordinal);
        SourceContract.AssertOrder(lookup, "DialogueOblivionSpeechSource.FromSession(_session, _mountedPlugin)",
            "info.Responses[index].SpeakerAnimationFormId,", "mountedAnalysis);");
        var prepare = SourceContract.Extract(audio, "private async Task PrepareAudioAsync(", "private async Task ClearAudioAsync()");
        SourceContract.AssertOrder(prepare, "await _nativeSession.ReplaceAsync(",
            "await TrackSourceWorkAsync(() => PrepareFalloutSpeakersAsync(snapshot, candidate, generation))",
            "_audioFailureGeneration == generation", "StartSpeechPreparation(snapshot, candidate, generation)");
        var filter = SourceContract.Extract(speech, "private async Task PrepareFalloutSpeakersAsync(",
            "private async Task PublishSkyrimSpeakersAsync(");
        SourceContract.AssertOrder(filter, "await using var lease = snapshot.AcquireLease()",
            "await Task.Run(() => DialogueFalloutSpeakerChoices.Resolve(selection, candidate, info,",
            "generation != _generation", "_speakers.ItemsSource = choices.Speakers");
        Assert.Contains("_speakers.SelectedItem = choices.Select(_speechChosenSpeaker)", filter, StringComparison.Ordinal);
        Assert.Contains("_falloutSpeakersGeneration != generation", speech, StringComparison.Ordinal);
        Assert.DoesNotContain("selection.Records.Npcs.Select", speech, StringComparison.Ordinal);
    }
}
