using BethesdaMultitool.Core.Actors.Dialogue;
using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using BethesdaMultitool.Core.Formats.Tactics;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Vfs;

namespace BethesdaMultitool.Core.EsmView.Dialogue;

/// <summary>A Fallout Tactics row the speaker box shows, and its view id.</summary>
/// <param name="Row">The row's view id (its record's form id).</param>
/// <param name="Line">The row.</param>
internal readonly record struct TacticsSpeakerRow(uint Row, TacticsLineDetail Line);

/// <summary>
///     A Windowed line's portrait (TAC-SPEAKER-PICTURE): one still frame for the whole line, as the speech window
///     draws it (TacticsSpeakerPortrait). <see cref="At" /> returns <see cref="Rest" /> itself at every position, so
///     the presenter never draws it again.
/// </summary>
internal sealed class TacticsSpeakerPicture : IDialogueSpeakerPicture
{
    /// <summary>A portrait's frame.</summary>
    /// <param name="path">The mounted path opened, spelled from the speaker's key.</param>
    /// <param name="frame">The frame.</param>
    public TacticsSpeakerPicture(string path, DialogueSpeakerFrame frame)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(frame);
        Path = path;
        Rest = frame;
    }

    /// <summary>The mounted path opened, spelled from the speaker's key (<c>gui/char/CORE_dyson.zar</c>).</summary>
    public string Path { get; }

    /// <inheritdoc />
    public DialogueSpeakerFrame Rest { get; }

    /// <summary>The one frame: the picture does not change while the line plays (no talk animation exists).</summary>
    /// <param name="audioPosition">Any position.</param>
    /// <returns><see cref="Rest" />.</returns>
    public DialogueSpeakerFrame At(TimeSpan audioPosition) => Rest;
}

/// <summary>
///     The speaker box of a Fallout Tactics install's Dialogue view (TAC-SPEAKER-PICTURE): for a row of a Windowed
///     speech node that the game may choose, what BOS.exe's speech window shows with that line
///     (TestOutput/matrix-plan-20261116/TAC-SPEAKER-PICTURE read sections 1 to 5): the speaking unit's portrait,
///     <c>gui/char/</c> and its <c>Display Name</c> key (TacticsSpeakerPortrait), one still picture for the whole line,
///     every color multiplied by the window's green tint, and the row's voice file. Every other row shows nothing.
/// </summary>
/// <remarks>
///     <para>
///         As the game: the picture is drawn green, not in the file's gray (the read's Q1); a Floating row, the
///         briefing, a world text and a debrief show no portrait, as their windows hold none (Q2); the box plays the
///         row's voice, the unfiltered <c>&lt;KEY&gt;.mp3</c> the speech window plays with the portrait (Q3; the
///         language filter's <c>clean</c> file is the player's setting and is not played). Ours: the frame is the
///         picture enlarged by <see cref="PictureScale" /> whole pixels (the game draws it 1:1, the box is about 320
///         high); a node shows a picture only when all its speakers open the same file (no retail Windowed node has
///         speakers that differ). A <c>.png</c> picture (the loader's third step; no retail portrait is one) or a ZAR
///         that does not decode shows none, logged.
///     </para>
///     <para>
///         The mount opens on the first load, off the UI thread; one load runs at a time, and <see cref="Dispose" />
///         waits for it and closes the mount.
///     </para>
/// </remarks>
internal sealed class TacticsDialogueSpeaker : IClassicDialogueSpeaker
{
    /// <summary>The largest picture file read (the largest <c>gui/char</c> file is 92,231 bytes).</summary>
    public const long PictureBytes = 1 << 20;

    /// <summary>The largest voice file read (the largest mission <c>.mp3</c> is 1,117,724 bytes).</summary>
    public const long VoiceBytes = 8 << 20;

    /// <summary>The picture's whole-pixel enlargement (ours): 75 x 100 becomes 225 x 300.</summary>
    public const int PictureScale = 3;

    private readonly Lock _gate = new();
    private readonly Func<IGameFileSystem> _open;
    private bool _disposed;
    private IGameFileSystem? _files;

    /// <summary>A speaker over the mount <paramref name="open" /> returns, which it owns and disposes.</summary>
    /// <param name="open">Opens the install's mount; called on the first load.</param>
    public TacticsDialogueSpeaker(Func<IGameFileSystem> open)
    {
        ArgumentNullException.ThrowIfNull(open);
        _open = open;
    }

    /// <summary>
    ///     A speaker for the install a path belongs to (its root, its <c>core</c> folder or a file inside it), over the
    ///     mount TacticsSpeechInstall reads (loose <c>core\</c> first, then <c>core\*.bos</c>).
    /// </summary>
    /// <param name="path">The path the Dialogue view was read from.</param>
    /// <returns>The speaker.</returns>
    public static TacticsDialogueSpeaker ForInstall(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        return new TacticsDialogueSpeaker(() => GameFileSystem.OpenGameRoot(
            GameProfiles.For(BethesdaGame.FalloutTactics), TacticsSpeechInstall.InstallRootOf(path) ?? path));
    }

    /// <summary>
    ///     The row the box shows: the opened row, else the only row of a one-row list (a one-row node opens
    ///     unselected); only a row of a Windowed node whose key has a line (one the game may choose). Null for a
    ///     Floating row, a row the game never chooses, a node with no row, the briefing, a world text, a debrief, and a
    ///     list of several rows with none opened.
    /// </summary>
    /// <param name="selected">The opened row, or null.</param>
    /// <param name="chain">The rows shown.</param>
    /// <returns>The row, or null.</returns>
    public static TacticsSpeakerRow? LineToShow(InfoDialogueNode? selected, IReadOnlyList<InfoDialogueNode> chain)
    {
        ArgumentNullException.ThrowIfNull(chain);
        var node = selected ?? (chain.Count == 1 ? chain[0] : null);
        if (node?.Info.Classic is not TacticsLineDetail { Kind: TacticsLineKind.Row, Row.IsChosen: true } line ||
            line.Play?.Node.Mode != TacticsSpeechMode.Windowed)
        {
            return null;
        }

        return new TacticsSpeakerRow(node.Info.FormId, line);
    }

    /// <inheritdoc />
    public ClassicSpeakerRow? RowToShow(InfoDialogueNode? selected, IReadOnlyList<InfoDialogueNode> chain)
    {
        if (LineToShow(selected, chain) is not { } shown)
        {
            return null;
        }

        return new ClassicSpeakerRow(shown.Row, token => LoadAsync(shown.Line, token));
    }

    /// <summary>Prepares a row's line off the calling thread (<see cref="Load" />).</summary>
    /// <param name="line">A Windowed node's row.</param>
    /// <param name="cancellationToken">Cancels the preparation.</param>
    /// <returns>The line.</returns>
    public Task<DialoguePictureLine> LoadAsync(TacticsLineDetail line, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(line);
        return Task.Run(() => Load(line, cancellationToken), cancellationToken);
    }

    /// <summary>
    ///     A Windowed row's line: the voice's file name (spelled from the key) and its bytes, or why there is none
    ///     ("none: the mount holds no X.mp3, so the game plays nothing", the Details' words; "X.mp3: could not be read"
    ///     when the mount holds it but it cannot be read within <see cref="VoiceBytes" />), and the speaker's portrait
    ///     (null when the node shows none, or the picture cannot be drawn; logged).
    /// </summary>
    /// <param name="line">A Windowed node's row.</param>
    /// <param name="cancellationToken">Cancels the preparation.</param>
    /// <returns>The line.</returns>
    /// <exception cref="ArgumentException">The row is not a Windowed node's row.</exception>
    public DialoguePictureLine Load(TacticsLineDetail line, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(line);
        if (line is not { Play: { Node.Mode: TacticsSpeechMode.Windowed } play, Row: { } row })
        {
            throw new ArgumentException("Only a Windowed speech node's row has a speaker box line.", nameof(line));
        }

        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            cancellationToken.ThrowIfCancellationRequested();
            var files = _files ??= _open();
            var (name, voice) = VoiceOf(files, line, row);
            return new DialoguePictureLine(name, voice, Picture(files, play));
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _files?.Dispose();
            _files = null;
        }
    }

    /// <summary>The row's voice: its file name and bytes, or why there is none.</summary>
    private static (string Name, ReadOnlyMemory<byte> Voice) VoiceOf(IGameFileSystem files, TacticsLineDetail line,
        TacticsSpeechLine row)
    {
        var strings = line.Mission.Strings;
        if (row.Voice is not { } path)
        {
            var expected = TacticsMissionSpeech.VoiceFile(line.Mission.Speech.SpeechFile, row.Key);
            return (strings.Format("Dialogue_Tactics_Voice_Missing", FileName(expected)), ReadOnlyMemory<byte>.Empty);
        }

        if (files.TryReadAllBytesBounded(path, VoiceBytes) is not { } read)
        {
            return (strings.Format("Dialogue_Tactics_Voice_Unread", FileName(path)), ReadOnlyMemory<byte>.Empty);
        }

        return (FileName(path), read.Data);
    }

    /// <summary>The node's portrait as the speech window shows it, or null (logged when a file is not drawn).</summary>
    private static TacticsSpeakerPicture? Picture(IGameFileSystem files, TacticsSpeechPlay play)
    {
        if (TacticsSpeakerPortrait.PictureOf(files, play) is not { } path)
        {
            return null;
        }

        if (files.TryReadAllBytesBounded(path, PictureBytes) is not { } read)
        {
            Logger.Instance.Warn("[Dialogue] The Fallout Tactics portrait {0} could not be read.", path);
            return null;
        }

        if (!TacticsZarImage.IsZar(read.Data))
        {
            Logger.Instance.Warn(
                "[Dialogue] The Fallout Tactics portrait {0} is not a ZAR image; only ZAR portraits are drawn.", path);
            return null;
        }

        try
        {
            var image = TacticsZarImage.Parse(read.Data, path);
            var shown = TacticsSpeakerPortrait.ShownBgra(image, PictureScale);
            return new TacticsSpeakerPicture(path,
                new DialogueSpeakerFrame(image.Width * PictureScale, image.Height * PictureScale, shown));
        }
        catch (Exception error) when (error is InvalidDataException or InvalidOperationException)
        {
            Logger.Instance.Warn("[Dialogue] The Fallout Tactics portrait {0} could not be drawn: {1}", path,
                error.Message);
            return null;
        }
    }

    /// <summary>A path's file name: its text after the last '/' or '\'.</summary>
    private static string FileName(string path)
    {
        return path[(Math.Max(path.LastIndexOf('/'), path.LastIndexOf('\\')) + 1)..];
    }
}
