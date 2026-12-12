using Slfx77.Multitool.Core.Localization;

namespace BethesdaMultitool.Core.Actors.Dialogue;

internal enum DialoguePreviewKind { None, StillPicture, TimedPicture, Actor }
internal enum DialogueMediaArea { Voice, Picture }
internal enum DialogueMediaAvailability
{
    Available, GameHasNone, MissingFromSource, Unreadable, UnsupportedFormat, SpeakerUnresolved, NotBound, NoRoute
}

/// <summary>File and Detail are identifiers or diagnostics for this particular opened source.</summary>
internal sealed record DialogueMediaState(DialogueMediaArea Area, DialogueMediaAvailability Availability,
    string? File = null, string? Detail = null, string? DetailKey = null)
{
    public string ReasonKey => $"DialogueMedia_{Area}_{Availability}";

    public string Describe(IStringCatalog strings) => DetailKey is { } key
        ? strings.Format(key, File, Detail)
        : string.Join(" · ", new[] { File, Detail }.Where(value => !string.IsNullOrEmpty(value)));

    internal static bool IsReadFailure(Exception error) =>
        error is IOException or InvalidDataException or NotSupportedException or UnauthorizedAccessException;

    internal static DialogueMediaAvailability Failure(Exception error) => error switch
    {
        FileNotFoundException or DirectoryNotFoundException => DialogueMediaAvailability.MissingFromSource,
        NotSupportedException => DialogueMediaAvailability.UnsupportedFormat,
        _ => DialogueMediaAvailability.Unreadable
    };
}

internal sealed record DialogueVoiceChannel(DialogueMediaState State, string? Name, ReadOnlyMemory<byte> Bytes)
{
    public static DialogueVoiceChannel Opened(string name, ReadOnlyMemory<byte> bytes, string file, string? detail = null)
        => new(new(DialogueMediaArea.Voice, DialogueMediaAvailability.Available, file, detail), name, bytes);

    public static DialogueVoiceChannel Absent(DialogueMediaAvailability reason, string? file = null, string? detail = null,
        string? detailKey = null) => new(new(DialogueMediaArea.Voice, reason, file, detail, detailKey), null,
            ReadOnlyMemory<byte>.Empty);
}

internal sealed record DialoguePictureChannel(DialogueMediaState State, DialoguePreviewKind Kind, IDialogueSpeakerPicture? Image)
{
    public static DialoguePictureChannel Prepared(IDialogueSpeakerPicture image, DialoguePreviewKind kind, string? file,
        string? detail = null) => new(new(DialogueMediaArea.Picture, DialogueMediaAvailability.Available, file, detail), kind, image);

    public static DialoguePictureChannel Absent(DialogueMediaAvailability reason, string? file = null, string? detail = null)
        => new(new(DialogueMediaArea.Picture, reason, file, detail), DialoguePreviewKind.None, null);
}

/// <summary>Both channels are detached from the source and independently describe what the selection can present.</summary>
internal sealed record DialoguePictureLine(DialogueVoiceChannel Recording, DialoguePictureChannel Visual)
{
    public string? VoiceName => Recording.Name;
    public ReadOnlyMemory<byte> Voice => Recording.Bytes;
    public IDialogueSpeakerPicture? Picture => Visual.Image;
    public DialoguePreviewKind PreviewKind => Visual.Kind;
}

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
