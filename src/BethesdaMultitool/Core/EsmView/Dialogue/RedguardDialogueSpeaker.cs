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
    private readonly IStringCatalog _strings;
    private readonly Lock _gate = new();
    private readonly Func<string, string, CancellationToken, DialogueSpeakerFrame?> _draw;
    private ClassicActorThumbnailSource? _actors;
    private bool _disposed;
    private bool _actorLoadFailed;
    private (string Map, string Actor)? _last;
    private StillPicture? _picture;

    internal RedguardDialogueSpeaker(string dataRoot, IStringCatalog strings,
        Func<string, string, CancellationToken, DialogueSpeakerFrame?>? draw = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(dataRoot);
        ArgumentNullException.ThrowIfNull(strings);
        _root = RedguardConversationReader.DataRootOf(dataRoot) ?? Path.GetFullPath(dataRoot);
        _strings = strings;
        _draw = draw ?? DrawPortrait;
    }

    public ClassicSpeakerRow? RowToShow(InfoDialogueNode? selected, IReadOnlyList<InfoDialogueNode> chain)
    {
        ArgumentNullException.ThrowIfNull(chain);
        var node = selected ?? (chain.Count == 1 ? chain[0] : null);
        if (node?.Info.Classic is not RedguardDialogueLine { Line: { } line, Menu: var menu })
            return null;

        return new ClassicSpeakerRow(node.Info.FormId, token => Task.Run(() =>
            Load(menu.Map, menu.Actor, line.Tag, line.Player, line.Voiced, token), token));
    }

    internal DialoguePictureLine Load(string map, string actor, string tag, bool player, bool voiced,
        CancellationToken token)
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            token.ThrowIfCancellationRequested();
            var (name, wav) = ReadVoice(tag, voiced, token);
            token.ThrowIfCancellationRequested();
            var speaker = player ? "CYRUS" : actor;
            var stem = EnginePath.FileNameWithoutExtension(map);
            if (_last != (stem, speaker))
            {
                DialogueSpeakerFrame? frame = null;
                try
                {
                    frame = _draw(stem, speaker, token);
                }
                catch (Exception error) when (error is not OperationCanceledException and not OutOfMemoryException)
                {
                    // A corrupt or missing actor, unsupported art or a failed capture must leave its voice available.
                    Logger.Instance.Warn("[Dialogue] Redguard portrait {0}/{1}: {2}", stem, speaker, error.Message);
                }
                token.ThrowIfCancellationRequested();
                _picture = frame is null ? null : new StillPicture(frame);
                _last = (stem, speaker);
            }
            return new DialoguePictureLine(name, wav, _picture);
        }
    }

    private (string Name, ReadOnlyMemory<byte> Wave) ReadVoice(string tag, bool voiced, CancellationToken token)
    {
        if (!voiced)
            return (_strings.Format("Dialogue_Redguard_TextOnlyVoice", tag), ReadOnlyMemory<byte>.Empty);

        using var files = new LooseFileSystem(_root);
        try
        {
            var line = RedguardVoiceSource.Read(files, tag, token);
            if (line.Audio is { } audio)
                return (_strings.Format("Dialogue_Redguard_TagInDatabase", tag, line.Database), audio.Riff);
            var message = line.Refusal == RedguardVoiceRefusal.NoDatabase
                ? _strings.Format("VoiceRecord_NoDatabase", line.Database)
                : _strings.Format("VoiceRecord_NoLine", line.Database, tag);
            return (message, ReadOnlyMemory<byte>.Empty);
        }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException
                                      or NotSupportedException)
        {
            Logger.Instance.Warn("[Dialogue] Redguard voice {0}: {1}", tag, error.Message);
            return (_strings.Format("Dialogue_Redguard_UnreadVoice", tag), ReadOnlyMemory<byte>.Empty);
        }
    }

    private DialogueSpeakerFrame? DrawPortrait(string map, string actor, CancellationToken token)
    {
        if (WindowsNativeCapture.Backend is null || _actorLoadFailed || _actors is { CanContinue: false } ||
            RedguardMeshLibrary.FindArchive(_root, map) is null)
            return null;
        if (_actors is null)
        {
            try
            {
                _actors = ClassicActorThumbnailSource.Open(_root, BethesdaGame.Redguard, PortraitSize, token);
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException
                                       or NotSupportedException)
            {
                _actorLoadFailed = true;
                Logger.Instance.Warn("[Dialogue] Could not open Redguard actors: {0}", ex.Message);
                return null;
            }
        }
        var editorId = ClassicRecordNaming.ToEditorId(map + "_" + actor);
        var placed = _actors.Actors.FirstOrDefault(row => string.Equals(row.EditorId, editorId,
            StringComparison.OrdinalIgnoreCase));
        if (placed is null || _actors.Render(placed, token).Image is not { } image)
            return null;
        return new DialogueSpeakerFrame(image.Width, image.Height, PremultipliedBgra.FromRgba(image.Pixels.Span));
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
