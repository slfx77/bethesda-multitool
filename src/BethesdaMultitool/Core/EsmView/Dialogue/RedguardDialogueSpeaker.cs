using BethesdaMultitool.CLI.Rendering.Npc;
using BethesdaMultitool.CLI.Shared;
using BethesdaMultitool.Core.Actors.Dialogue;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using BethesdaMultitool.Core.Formats.Redguard;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Imaging;
using BethesdaMultitool.Core.Utils;
using BethesdaMultitool.Core.Vfs;
using Slfx77.Multitool.Core.Localization;

namespace BethesdaMultitool.Core.EsmView.Dialogue;

/// <summary>Prepares the selected RTXT line and its map actor's rest portrait.</summary>
internal sealed class RedguardDialogueSpeaker : IClassicDialogueSpeaker
{
    private const int PortraitSize = 256;
    private readonly string _root;
    private readonly Lock _gate = new();
    private readonly Func<string, string, CancellationToken, DialogueSpeakerFrame?>? _draw;
    private ClassicActorThumbnailSource? _actors;
    private bool _disposed;
    private (string Map, string Actor)? _last;
    private DialoguePictureChannel? _picture;

    internal RedguardDialogueSpeaker(string dataRoot, IStringCatalog strings,
        Func<string, string, CancellationToken, DialogueSpeakerFrame?>? draw = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(dataRoot);
        ArgumentNullException.ThrowIfNull(strings);
        _root = RedguardConversationReader.DataRootOf(dataRoot) ?? Path.GetFullPath(dataRoot);
        _draw = draw;
    }

    public ClassicSpeakerRow? RowToShow(InfoDialogueNode? selected, IReadOnlyList<InfoDialogueNode> chain)
    {
        ArgumentNullException.ThrowIfNull(chain);
        var node = selected ?? (chain.Count == 1 ? chain[0] : null);
        if (node?.Info.Classic is not RedguardDialogueLine detail) return null;
        if (detail.Line is not { } line)
            return ClassicSpeakerRow.TextOnly(node.Info.FormId, DialogueVoiceChannel.Absent(DialogueMediaAvailability.GameHasNone));
        var menu = detail.Menu;

        return new ClassicSpeakerRow(node.Info.FormId, token => Task.Run(() =>
            Load(menu.Map, line.Speaker ?? menu.Actor, line.Tag, line.Player, line.Voiced, token), token));
    }

    internal DialoguePictureLine Load(string map, string actor, string tag, bool player, bool voiced,
        CancellationToken token)
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            token.ThrowIfCancellationRequested();
            var recording = ReadVoice(tag, voiced, token);
            token.ThrowIfCancellationRequested();
            var speaker = player ? "CYRUS" : actor;
            var stem = EnginePath.FileNameWithoutExtension(map);
            if (_last != (stem, speaker) || _picture is null)
            {
                DialoguePictureChannel picture;
                try
                {
                    picture = _draw is null ? DrawPortrait(stem, speaker, token)
                        : FromFrame(_draw(stem, speaker, token), stem, speaker);
                }
                catch (Exception error) when (error is not OperationCanceledException and not OutOfMemoryException)
                {
                    Logger.Instance.Warn("[Dialogue] Redguard portrait {0}/{1}: {2}", stem, speaker, error.Message);
                    picture = DialoguePictureChannel.Absent(DialogueMediaState.Failure(error), stem + ".ROB", error.Message);
                }
                token.ThrowIfCancellationRequested();
                _picture = picture;
                _last = (stem, speaker);
            }
            return new DialoguePictureLine(recording, _picture);
        }
    }

    private DialogueVoiceChannel ReadVoice(string tag, bool voiced, CancellationToken token)
    {
        if (!voiced)
            return DialogueVoiceChannel.Absent(DialogueMediaAvailability.GameHasNone, detail: tag);
        string? database = null;
        try
        {
            using var files = new LooseFileSystem(_root);
            database = RedguardVoiceSource.DatabaseName(files);
            var line = RedguardVoiceSource.ReadDatabase(files, database, tag, token);
            return line.Audio is { } audio
                ? DialogueVoiceChannel.Opened(line.Tag, audio.Riff, line.Database, line.Tag)
                : DialogueVoiceChannel.Absent(DialogueMediaAvailability.MissingFromSource, database, tag,
                    line.Refusal == RedguardVoiceRefusal.NoDatabase ? "VoiceRecord_NoDatabase" : "VoiceRecord_NoLine");
        }
        catch (Exception error) when (DialogueMediaState.IsReadFailure(error))
        {
            Logger.Instance.Warn("[Dialogue] Redguard voice {0}: {1}", tag, error.Message);
            return DialogueVoiceChannel.Absent(DialogueMediaState.Failure(error), database, tag + " · " + error.Message);
        }
    }

    private static DialoguePictureChannel FromFrame(DialogueSpeakerFrame? frame, string map, string actor) =>
        frame is null ? DialoguePictureChannel.Absent(DialogueMediaAvailability.NotBound, map + ".ROB", actor)
            : DialoguePictureChannel.Prepared(new StillPicture(frame), DialoguePreviewKind.StillPicture, map + ".ROB", actor);

    private DialoguePictureChannel DrawPortrait(string map, string actor, CancellationToken token)
    {
        var archive = map + ".ROB";
        if (RedguardActorPreviewSource.FindArchive(_root, map) is null)
            return DialoguePictureChannel.Absent(DialogueMediaAvailability.MissingFromSource, archive, actor);
        if (WindowsNativeCapture.Backend is null || _actors is { CanContinue: false })
            return DialoguePictureChannel.Absent(DialogueMediaAvailability.NoRoute, archive, actor);
        _actors ??= ClassicActorThumbnailSource.Open(_root, BethesdaGame.Redguard, PortraitSize, token);
        var editorId = ClassicRecordNaming.ToEditorId(map + "_" + actor);
        var placed = _actors.Actors.FirstOrDefault(row => string.Equals(row.EditorId, editorId,
            StringComparison.OrdinalIgnoreCase));
        if (placed is null) return DialoguePictureChannel.Absent(DialogueMediaAvailability.NotBound, archive, actor);
        var tile = _actors.Render(placed, token);
        if (tile.Image is not { } image)
            return DialoguePictureChannel.Absent(DialogueMediaAvailability.Unreadable, archive, tile.ReasonKey ?? actor);
        return FromFrame(new DialogueSpeakerFrame(image.Width, image.Height,
            PremultipliedBgra.FromRgba(image.Pixels.Span)), map, actor);
    }

    public void Dispose()
    {
        lock (_gate)
        {
            _disposed = true;
            _actors?.Dispose();
            _actors = null;
            _picture = null;
            _last = null;
        }
    }

    // The portrait uses the authored rest pose. Seeking or restarting a line shows the same still.
    private sealed record StillPicture(DialogueSpeakerFrame Rest) : IDialogueSpeakerPicture
    {
        public DialogueSpeakerFrame At(TimeSpan audioPosition) => Rest;
    }
}
