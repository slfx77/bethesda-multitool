namespace BethesdaAudioTranscriber.Models;

/// <summary>
///     Root model for a .fnvtranscript.json file containing a build directory's transcriptions.
/// </summary>
public class TranscriptionProject
{
    /// <summary>Game identifier.</summary>
    public string GameName { get; set; } = "FalloutNV";

    /// <summary>Absolute path to the Data directory this project was created from.</summary>
    public string DataDirectory { get; set; } = "";

    /// <summary>When this project was first created.</summary>
    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>When this project was last modified.</summary>
    public DateTimeOffset ModifiedAt { get; set; }

    /// <summary>Transcriptions keyed by voice and response, with an archive occurrence suffix when needed.</summary>
    public Dictionary<string, TranscriptionEntry> Entries { get; set; } = new();
}
