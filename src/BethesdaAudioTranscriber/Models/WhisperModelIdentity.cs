namespace BethesdaAudioTranscriber.Models;

/// <summary>
///     The model file loaded for a transcription: its file name, SHA-256 (lowercase hex) and size in bytes. It holds
///     no location, so transcripts and exports never record a local path. Transcripts that earlier versions wrote also
///     carry a "path" member; reading skips it, because no property of this record maps to it.
/// </summary>
public sealed record WhisperModelIdentity(string Name, string Sha256, long Bytes);
