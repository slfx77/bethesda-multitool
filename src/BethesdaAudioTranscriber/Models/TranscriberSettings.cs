namespace BethesdaAudioTranscriber.Models;

/// <summary>The transcriber's own settings, kept across runs in its settings file.</summary>
public sealed class TranscriberSettings
{
    /// <summary>
    ///     The Whisper model file the person chose, or null to use ggml-base.en.bin in the models folder. It is kept
    ///     only in this computer's settings file; transcripts and exports record the model's identity, never this path.
    /// </summary>
    public string? WhisperModelPath { get; set; }
}
