namespace BethesdaMultitool.Core.Actors.Dialogue;

/// <summary>A line prepared by a game adapter. All media are detached from archives before publication.</summary>
internal sealed record DialoguePictureLine(string VoiceName, ReadOnlyMemory<byte> Voice, IDialogueSpeakerPicture? Picture);

/// <summary>The game adapter owns source frame order, timing and repetition. Positions are native audio time.</summary>
internal interface IDialogueSpeakerPicture
{
    /// <summary>Image on selection, before playback, and after an explicit Stop.</summary>
    DialogueSpeakerFrame Rest { get; }

    /// <summary>Return a retained frame at the absolute position, including after a backward seek.</summary>
    DialogueSpeakerFrame At(TimeSpan audioPosition);
}

/// <summary>A stable, precomposited frame on the sprite's common canvas. Pixels are top-down premultiplied BGRA.</summary>
internal sealed record DialogueSpeakerFrame(int Width, int Height, byte[] PremultipliedBgra);
