using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;

/// <summary>
///     Individual dialogue response from NAM1 + TRDT subrecords.
/// </summary>
public record DialogueResponse : IReflectedEsmModel
{
    /// <summary>Response text (NAM1 subrecord).</summary>
    public string? Text { get; init; }

    /// <summary>Emotion type (0=Neutral, 1=Anger, 2=Disgust, etc.).</summary>
    public uint EmotionType { get; init; }

    /// <summary>Emotion value (-100 to +100).</summary>
    public int EmotionValue { get; init; }

    /// <summary>
    ///     The game whose emotion names <see cref="EmotionName" /> uses: Skyrim's, or null for the names that Oblivion,
    ///     Fallout 3 and New Vegas share.
    /// </summary>
    internal BethesdaGame? EmotionGame { get; init; }

    /// <summary>Native TRDA metadata for a Starfield response.</summary>
    public StarfieldResponseData? Starfield { get; init; }

    /// <summary>Response number within the INFO record when the game stores one.</summary>
    public byte ResponseNumber { get; init; }

    /// <summary>Dialogue response sound FormID from TRDT bytes 16..19, when present.</summary>
    public uint? SoundFormId { get; init; }

    /// <summary>The speaker idle assigned to this response by its SNAM.</summary>
    public uint? SpeakerAnimationFormId { get; init; }

    /// <summary>The listener idle assigned to this response by its LNAM.</summary>
    public uint? ListenerAnimationFormId { get; init; }

    /// <summary>
    ///     The emotion's name as the game's own editor or program lists it. The games agree on 0 to 6; 7 is Pained in
    ///     Fallout 3 and New Vegas and Puzzled in Skyrim (Oblivion has no 7).
    /// </summary>
    public string EmotionName => EmotionType switch
    {
        0 => "Neutral",
        1 => "Anger",
        2 => "Disgust",
        3 => "Fear",
        4 => "Sad",
        5 => "Happy",
        6 => "Surprise",
        7 when EmotionGame == BethesdaGame.Skyrim => "Puzzled",
        7 => "Pained",
        8 => "Puzzled",
        _ => $"Unknown ({EmotionType})"
    };
}
