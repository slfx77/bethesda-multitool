using BethesdaMultitool.Core.Actors.Dialogue;
using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.Formats.Audio;
using BethesdaMultitool.Core.Formats.Battlespire;
using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;

namespace BethesdaMultitool.Core.EsmView.Dialogue;

/// <summary>A Battlespire row the speaker box shows, and its view id.</summary>
/// <param name="Row">The row's view id (its record's form id).</param>
/// <param name="Line">The row.</param>
internal readonly record struct BattlespireSpeakerRow(uint Row, BattlespireLineDetail Line);

/// <summary>
///     The speaker box of a Battlespire install's Dialogue view (BS-DIALOGUE-SPRITE, the owner's Yes of December 1: the
///     talk screen's picture animated with the line's audio, laid out as the other games' speaker previews). For a row
///     it gives the contract's line (<see cref="DialoguePictureLine" />): the step's voice from WAVES.BSA
///     (<see cref="BattlespireVoiceArchive" />), and the talker's clips of FLC.BSA cut to the talker
///     (<see cref="BattlespireTalkScreen" />, <see cref="BattlespireTalkClip" />) on the game's no-sound schedule
///     (<see cref="BattlespireTalkSchedule" />), the code being the conversation's
///     (<see cref="BattlespireTalkAnimation" />). A row with no voice (narration, jm1a11 and jm1a21, a code no line
///     holds such as VM3A22, an end) keeps the first clip's frame 1. The voice channel distinguishes a
///     silent step from a missing archive entry or decode failure. The archives open on the first load
///     off the UI thread. One load runs at a time,
///     and <see cref="Dispose" /> waits for it.
/// </summary>
internal sealed class BattlespireDialogueSpeaker : IClassicDialogueSpeaker
{
    private readonly Lock _gate = new();
    private readonly string _path;
    private string? _dataRoot;
    private bool _disposed;
    private BattlespireTalkScreen? _screen;
    private bool _screenRead;
    private BattlespireVoiceArchive? _voices;

    /// <summary>
    ///     A speaker for the install a path belongs to (its root, its GAMEDATA folder or a file inside it).
    /// </summary>
    /// <param name="path">The path the Dialogue view was read from.</param>
    public BattlespireDialogueSpeaker(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        _path = path;
    }

    /// <summary>
    ///     The row whose talker the box shows: the opened row, else the only row of a one-row list (a step topic's row
    ///     opens unselected); null when neither is a Battlespire row.
    /// </summary>
    /// <param name="selected">The opened row, or null.</param>
    /// <param name="chain">The rows shown.</param>
    /// <returns>The row, or null.</returns>
    public static BattlespireSpeakerRow? LineToShow(InfoDialogueNode? selected, IReadOnlyList<InfoDialogueNode> chain)
    {
        ArgumentNullException.ThrowIfNull(chain);
        var node = selected ?? (chain.Count == 1 ? chain[0] : null);
        if (node is null || node.Info.Classic is not BattlespireLineDetail line)
        {
            return null;
        }

        return new BattlespireSpeakerRow(node.Info.FormId, line);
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
    /// <param name="line">The row.</param>
    /// <param name="cancellationToken">Cancels the preparation.</param>
    /// <returns>The line.</returns>
    public Task<DialoguePictureLine> LoadAsync(BattlespireLineDetail line, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(line);
        return Task.Run(() => Load(line, cancellationToken), cancellationToken);
    }

    /// <summary>
    ///     Prepares the step's recording and the talker's independently available rest or timed picture.
    /// </summary>
    /// <param name="line">The row.</param>
    /// <param name="cancellationToken">Cancels the preparation.</param>
    /// <returns>The line.</returns>
    public DialoguePictureLine Load(BattlespireLineDetail line, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(line);
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            cancellationToken.ThrowIfCancellationRequested();
            var (recording, duration) = VoiceOf(line.Step);
            cancellationToken.ThrowIfCancellationRequested();
            return new DialoguePictureLine(recording, Picture(line, duration, cancellationToken));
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
            _screen?.Dispose();
            _voices?.Dispose();
        }
    }

    /// <summary>
    ///     A RIFF file's length: its data chunk's frames over its rate, in whole ticks; null when it does not parse.
    /// </summary>
    /// <param name="riff">The file.</param>
    /// <param name="name">Its name, for messages.</param>
    /// <returns>The length, or null.</returns>
    public static TimeSpan? DurationOf(byte[] riff, string name)
    {
        ArgumentNullException.ThrowIfNull(riff);
        ArgumentNullException.ThrowIfNull(name);
        try
        {
            return WaveDuration(RiffWaveFile.Parse(riff, name));
        }
        catch (Exception error) when (error is InvalidDataException or NotSupportedException)
        {
            return null;
        }
    }

    private static TimeSpan? WaveDuration(RiffWaveFile wave) => wave.SampleRate > 0
        ? TimeSpan.FromTicks(wave.FrameCount * TimeSpan.TicksPerSecond / wave.SampleRate) : null;

    private (DialogueVoiceChannel Voice, TimeSpan Duration) VoiceOf(BattlespireTalkStep? step)
    {
        if (step?.Voice is not { } file)
            return (DialogueVoiceChannel.Absent(DialogueMediaAvailability.GameHasNone, detail: step?.Code), TimeSpan.Zero);

        const string archive = BattlespireVoiceArchive.ArchiveName;
        try
        {
            var install = Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(Path.GetFullPath(DataRoot())));
            _voices ??= BattlespireVoiceArchive.Open(install ?? DataRoot());
            if (_voices.Read(file) is not { } riff)
                return (DialogueVoiceChannel.Absent(DialogueMediaAvailability.MissingFromSource,
                    _voices.HasArchive ? file : archive, _voices.HasArchive ? archive : file), TimeSpan.Zero);
            var measured = WaveDuration(RiffWaveFile.Parse(riff, file));
            if (measured is not { } duration || duration <= TimeSpan.Zero)
                return (DialogueVoiceChannel.Absent(DialogueMediaAvailability.Unreadable, file, archive), TimeSpan.Zero);
            return (DialogueVoiceChannel.Opened(file, riff, file, archive), duration);
        }
        catch (Exception error) when (DialogueMediaState.IsReadFailure(error))
        {
            return (DialogueVoiceChannel.Absent(DialogueMediaState.Failure(error), file, archive + " · " + error.Message),
                TimeSpan.Zero);
        }
    }

    private DialoguePictureChannel Picture(BattlespireLineDetail line, TimeSpan duration, CancellationToken token)
    {
        if (line.Talker.Animation.Shown is not { } code)
            return DialoguePictureChannel.Absent(DialogueMediaAvailability.NotBound);
        const string archive = BattlespireTalkScreen.ArchiveName;
        try
        {
            if (!_screenRead)
            {
                _screen = BattlespireTalkScreen.Open(DataRoot());
                _screenRead = true;
            }
            if (_screen is null)
                return DialoguePictureChannel.Absent(DialogueMediaAvailability.MissingFromSource, archive, code);

            BattlespireTalkClipSet set;
            try
            {
                // Set enumerates the required talk/wait filenames. Decoding begins in Build below.
                set = _screen.Set(code);
            }
            catch (InvalidDataException missingClip)
            {
                return DialoguePictureChannel.Absent(DialogueMediaAvailability.MissingFromSource, archive, missingClip.Message);
            }
            var schedule = BattlespireTalkSchedule.Build(set, line.Step?.Code ?? string.Empty, duration, token);
            var picture = new BattlespireSpeakerPicture(schedule);
            return DialoguePictureChannel.Prepared(picture, duration > TimeSpan.Zero
                ? DialoguePreviewKind.TimedPicture : DialoguePreviewKind.StillPicture, archive, code);
        }
        catch (Exception error) when (DialogueMediaState.IsReadFailure(error))
        {
            Logger.Instance.Warn("[Dialogue] Battlespire portrait {0}: {1}", code, error.Message);
            return DialoguePictureChannel.Absent(DialogueMediaState.Failure(error), archive, error.Message);
        }
    }

    /// <summary>
    ///     The GAMEDATA folder the view was read from (BattlespireDialogueView.DataRootOf), else the path.
    /// </summary>
    private string DataRoot()
    {
        return _dataRoot ??= BattlespireDialogueView.DataRootOf(_path) ?? _path;
    }
}
