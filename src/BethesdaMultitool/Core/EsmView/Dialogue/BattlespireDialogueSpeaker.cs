using BethesdaMultitool.Core.Actors.Dialogue;
using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.Formats.Audio;
using BethesdaMultitool.Core.Formats.Battlespire;
using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using Slfx77.Multitool.Core.Localization;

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
///     holds such as VM3A22, an end) shows its first clip's frame 1, its voice's name "none" (with the reason for
///     narration and for a code the game never voices, bare for the others); a voice the archive lacks, or an install
///     with no archive, says that. The archives open on the first load, off the UI thread; one load runs at a time,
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
    ///     A row's line: the voice's file name or why there is none, the RIFF bytes (empty for none), and the talker's
    ///     picture (null when the conversation has no code or the install no complete clip set; logged).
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
            var (name, voice, duration) = VoiceOf(line.Step, line.Talker.Strings);
            return new DialoguePictureLine(name, voice, Picture(line, duration, cancellationToken));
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
            var wave = RiffWaveFile.Parse(riff, name);
            return wave.SampleRate > 0
                ? TimeSpan.FromTicks(wave.FrameCount * TimeSpan.TicksPerSecond / wave.SampleRate)
                : null;
        }
        catch (Exception error) when (error is InvalidDataException or NotSupportedException)
        {
            return null;
        }
    }

    /// <summary>The voice of a step: its name, its bytes and its length, or why it has none.</summary>
    private (string Name, ReadOnlyMemory<byte> Voice, TimeSpan Duration) VoiceOf(BattlespireTalkStep? step,
        IStringCatalog strings)
    {
        if (step is null)
        {
            return (strings.GetString("Dialogue_Battlespire_Voice_None"), ReadOnlyMemory<byte>.Empty, TimeSpan.Zero);
        }

        if (step.Voice is not { } file)
        {
            return (BattlespireDialogueDetails.VoiceWords(step, strings), ReadOnlyMemory<byte>.Empty, TimeSpan.Zero);
        }

        var voices = Voices();
        if (!voices.HasArchive)
        {
            return (strings.Format("Dialogue_Battlespire_Voice_NoArchive", file), ReadOnlyMemory<byte>.Empty,
                TimeSpan.Zero);
        }

        if (voices.Read(file) is not { } riff || DurationOf(riff, file) is not { } duration)
        {
            return (strings.Format("Dialogue_Battlespire_Voice_NotFound", file), ReadOnlyMemory<byte>.Empty,
                TimeSpan.Zero);
        }

        return (file, riff, duration);
    }

    /// <summary>The talker's picture on the line's schedule, or null (logged) when it cannot be made.</summary>
    private BattlespireSpeakerPicture? Picture(BattlespireLineDetail line, TimeSpan duration,
        CancellationToken cancellationToken)
    {
        if (line.Talker.Animation.Shown is not { } code)
        {
            return null;
        }

        if (Screen() is not { } screen)
        {
            Logger.Instance.Warn("[Dialogue] No Battlespire talk clips: {0} holds no {1}.", DataRoot(),
                BattlespireTalkScreen.ArchiveName);
            return null;
        }

        try
        {
            var set = screen.Set(code);
            var schedule = BattlespireTalkSchedule.Build(set, line.Step?.Code ?? string.Empty, duration,
                cancellationToken);
            return new BattlespireSpeakerPicture(schedule);
        }
        catch (Exception error) when (error is InvalidDataException or NotSupportedException)
        {
            Logger.Instance.Warn("[Dialogue] The Battlespire talk clips of {0} could not be read: {1}", code,
                error.Message);
            return null;
        }
    }

    /// <summary>FLC.BSA of the install, opened once; null when it holds none or it cannot be opened (logged).</summary>
    private BattlespireTalkScreen? Screen()
    {
        if (!_screenRead)
        {
            _screenRead = true;
            try
            {
                _screen = BattlespireTalkScreen.Open(DataRoot());
            }
            catch (Exception error) when (error is IOException or InvalidDataException or NotSupportedException or
                                              UnauthorizedAccessException)
            {
                Logger.Instance.Warn("[Dialogue] FLC.BSA could not be opened: {0}", error.Message);
            }
        }

        return _screen;
    }

    /// <summary>
    ///     WAVES.BSA of the install, opened once; voices that hold nothing when it cannot be opened (logged).
    /// </summary>
    private BattlespireVoiceArchive Voices()
    {
        if (_voices is null)
        {
            var install = Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(Path.GetFullPath(DataRoot())));
            try
            {
                _voices = BattlespireVoiceArchive.Open(install ?? DataRoot());
            }
            catch (Exception error) when (error is IOException or InvalidDataException or NotSupportedException or
                                              UnauthorizedAccessException)
            {
                Logger.Instance.Warn("[Dialogue] WAVES.BSA could not be opened: {0}", error.Message);
                _voices = BattlespireVoiceArchive.Missing();
            }
        }

        return _voices;
    }

    /// <summary>
    ///     The GAMEDATA folder the view was read from (BattlespireDialogueView.DataRootOf), else the path.
    /// </summary>
    private string DataRoot()
    {
        return _dataRoot ??= BattlespireDialogueView.DataRootOf(_path) ?? _path;
    }
}
