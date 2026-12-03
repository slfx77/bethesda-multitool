using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.App;

/// <summary>
///     Oblivion's speaker preview shows the actor and never fakes lip motion: its route reads no LIP, attaches no speech
///     playback and says in its status that the face does not move. The speaker list is no longer hidden for Oblivion.
/// </summary>
public sealed class DialogueOblivionSpeechSourceContractTests
{
    [Fact]
    public void TheOblivionRouteShowsTheActorAndMovesNothing()
    {
        var speech = SourceContract.ReadAppSource("DialogueAudioControl.Speech.cs");
        var prepare = SourceContract.Extract(speech, "private async Task PrepareOblivionSpeakerAsync(",
            "private bool IsSpeechCurrent(");
        foreach (var forbidden in new[]
                 {
                     "AttachSpeechPlayback", "LipCompanions", "ReadTimeline", "ActorSpeechPlayback",
                     "BuildSpeechViewerScene", "FaceGenMorphNamePolicy", "TryStartAuthoredActorPlayback"
                 })
        {
            Assert.DoesNotContain(forbidden, prepare, StringComparison.Ordinal);
        }

        SourceContract.AssertOrder(prepare, "oblivion.Compose(speakerFormId, token)", "IsSpeechCurrent(snapshot, generation, epoch)",
            "_speechViewer.SetScene(scene);", "\"DialogueSpeech_OblivionReady\"");

        var start = SourceContract.Extract(speech, "private void StartSpeechPreparation(",
            "private async Task PrepareSpeechAsync(");
        // The Oblivion branch returns before any LIP companion or FUZ grid is consulted.
        SourceContract.AssertOrder(start, "if (_oblivionSpeech is { } oblivion)", "PrepareOblivionSpeakerAsync(",
            "return;", "candidate.LipCompanions.Count");
    }

    [Fact]
    public void TheSpeakerListIsOfferedForOblivionAndTheDeclaredSpeakerSelected()
    {
        var speech = SourceContract.ReadAppSource("DialogueAudioControl.Speech.cs");
        var context = SourceContract.Extract(speech, "private void SetSpeechContext(", "private void InvalidateFalloutSpeakers()");
        Assert.DoesNotContain("Visibility.Collapsed", context, StringComparison.Ordinal);
        Assert.Contains("_oblivionSpeech = selection is null ? oblivionSpeech : null;", context, StringComparison.Ordinal);

        var choices = SourceContract.Extract(speech, "private async Task PrepareOblivionSpeakersAsync(",
            "private async Task PublishSkyrimSpeakersAsync(");
        SourceContract.AssertOrder(choices, "DialogueOblivionSpeakerChoices.Resolve(", "_speakers.ItemsSource = choices.Speakers;",
            "_speakers.SelectedItem = choices.Select(_speechChosenSpeaker);");

        var control = SourceContract.ReadAppSource("DialogueAudioControl.cs");
        SourceContract.AssertOrder(control, "PrepareFalloutSpeakersAsync(snapshot, candidate, generation)",
            "PrepareOblivionSpeakersAsync(snapshot, candidate, generation)", "StartSpeechPreparation(snapshot, candidate, generation);");
        var tab = SourceContract.ReadAppSource("SingleFileTab.DialogueAudio.cs");
        Assert.Contains("DialogueOblivionSpeechSource.FromSession(_session, _mountedPlugin)", tab, StringComparison.Ordinal);
        var source = SourceContract.ReadAppSource("DialogueOblivionSpeechSource.cs");
        SourceContract.AssertOrder(source, "if (mounted is not null)", "new ByteArrayMemoryAccessor(bytes)",
            "useExternalStrings: false", "new MmfMemoryAccessor(accessor)");
    }

    [Fact]
    public void TheReadyStatusSaysTheFaceDoesNotMove()
    {
        var strings = SourceContract.ReadSource("src", "BethesdaMultitool", "Strings", "en-US", "Resources.resw");
        var ready = SourceContract.Extract(strings, "<data name=\"DialogueSpeech_OblivionReady\"", "</data>");
        Assert.Contains("lips and face do not move", ready, StringComparison.Ordinal);
        Assert.Contains("Audio remains available.", ready, StringComparison.Ordinal);
        Assert.Contains("<data name=\"DialogueSpeech_OblivionPreparing\"", strings, StringComparison.Ordinal);
        // The Fallout preparing text promises "original facial animation"; Oblivion's must not.
        var preparing = SourceContract.Extract(strings, "<data name=\"DialogueSpeech_OblivionPreparing\"", "</data>");
        Assert.DoesNotContain("facial", preparing, StringComparison.Ordinal);
    }
}
