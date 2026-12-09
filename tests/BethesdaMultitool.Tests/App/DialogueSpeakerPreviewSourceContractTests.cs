using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.App;

/// <summary>
///     The Dialogue tab's speaker preview and its playback rows (New Vegas, Arcade Gannon Dialogue, 2026-12-08): the
///     speaker was shown in the white stand-in textures before his own were in, as the Actors tab once was, and the
///     transport sat 12 px right of the Speaker preview row, its Stop button cut off at the panel's right edge.
///     App/** is compiled by no test, so these pin the source.
/// </summary>
public sealed class DialogueSpeakerPreviewSourceContractTests
{
    /// <summary>
    ///     Both speaker routes (Fallout 3, New Vegas and Skyrim; Oblivion) set the Actors tab's flag on their viewer
    ///     before it takes its render session and its scene, so the one present gate holds their frames until the
    ///     appearance textures settle (the gate's own order is pinned in NativeBethesdaViewerHostSourceContractTests).
    ///     Near miss: a second readiness wait written in the dialogue control.
    /// </summary>
    [Fact]
    public void TheSpeakerViewerUsesTheActorsTabsPresentGate()
    {
        var speech = SourceContract.ReadAppSource("DialogueAudioControl.Speech.cs");
        Assert.Equal(2, SourceContract.CountOccurrences(speech, "new BethesdaSceneViewerControl"));
        Assert.Equal(2, SourceContract.CountOccurrences(speech, "_speechViewer.IsActorBrowserPreview = true;"));
        foreach (var route in new[]
                 {
                     "private async Task PrepareSpeechAsync(", "private async Task PrepareOblivionSpeakerAsync("
                 })
        {
            var body = SourceContract.Extract(speech, route, "catch (OperationCanceledException)");
            SourceContract.AssertOrder(body,
                "_speechViewer = new BethesdaSceneViewerControl { UsesDialogueTransport = true };",
                "_speechViewer.IsActorBrowserPreview = true;", "_speechViewer.AttachRenderSession(",
                "_speechViewer.SetScene(");
        }

        Assert.Contains("var presentFrame = !owner.IsActorBrowserPreview || session.AppearanceTexturesSettled;",
            SourceContract.ReadAppSource("BethesdaNativeViewportRenderer.cs"), StringComparison.Ordinal);
    }

    /// <summary>
    ///     The transport and the waveform start at the Speaker preview row's left edge, which keeps its own place: the
    ///     transport's stock 12 px side margins and 296 px least width are taken back, its 12 px above and below stay
    ///     (NativeMediaPreview's 72 px audio strip counts them), and the waveform's matching 12 px inset in Shared is
    ///     offset. Near miss: a zero margin on all four sides, which leaves the strip shorter than the 72 px reserved.
    /// </summary>
    [Fact]
    public void ThePlaybackRowsStartAtTheSpeakerRowsEdge()
    {
        var layout = SourceContract.ReadAppSource("DialogueAudioControl.Layout.cs");
        var create = SourceContract.Extract(layout, "private ScrollViewer CreatePlaybackLayout()",
            "private void SetLineLayout(");
        SourceContract.AssertOrder(create, "_preview.TransportControls.Margin = new Thickness(0, 12, 0, 12);",
            "_preview.TransportControls.MinWidth = 0;", "_preview.AudioWaveform.Margin = new Thickness(-12, 0, -12, 0);",
            "body.Children.Add(_preview);", "body.Children.Add(_speakers);");

        var speakers = SourceContract.Extract(SourceContract.ReadAppSource("DialogueAudioControl.Speech.cs"),
            "private readonly ComboBox _speakers = new()", "};");
        Assert.DoesNotContain("Margin", speakers, StringComparison.Ordinal);

        // The -12 above offsets exactly this inset; a change to it in Shared must change the offset with it.
        var waveform = SourceContract.ReadSource("shared", "Multitool.Shared", "src", "Slfx77.Multitool.WinUI",
            "Playback", "NativeAudioWaveform.cs");
        Assert.Contains("var panel = new StackPanel { Spacing = 4, Margin = new Thickness(12, 0, 12, 0) };", waveform,
            StringComparison.Ordinal);
    }
}
