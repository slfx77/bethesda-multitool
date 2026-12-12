using BethesdaMultitool.Core.Actors.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;

namespace BethesdaMultitool.Core.EsmView.Dialogue;

/// <summary>A row a classic install's speaker box shows: its view id and how its line is prepared.</summary>
/// <param name="Row">The row's view id (its record's form id).</param>
/// <param name="Load">Prepares the row's line off the calling thread (what DialogueAudioControl.ShowPictureLineAsync
///     runs with its request token).</param>
/// <param name="Completed">A selected text-only row with both channel states already known.</param>
internal readonly record struct ClassicSpeakerRow(uint Row, Func<CancellationToken, Task<DialoguePictureLine>>? Load,
    DialoguePictureLine? Completed = null)
{
    public static ClassicSpeakerRow TextOnly(uint row, DialogueVoiceChannel voice) =>
        new(row, null, new DialoguePictureLine(voice, DialoguePictureChannel.Absent(DialogueMediaAvailability.GameHasNone)));

    public Task<DialoguePictureLine> PrepareAsync(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        return Completed is { } line ? Task.FromResult(line) : Load!(token);
    }
}

/// <summary>
///     The speaker box of a classic install's Dialogue view (Battlespire since BS-DIALOGUE-SPRITE,
///     BattlespireDialogueSpeaker; Fallout Tactics since TAC-SPEAKER-PICTURE, TacticsDialogueSpeaker): which row the
///     box shows for a selection, and that row's line through the common contract (<see cref="DialoguePictureLine" />).
///     The tab holds one, for the one classic view it shows, and disposes it when the view goes.
/// </summary>
internal interface IClassicDialogueSpeaker : IDisposable
{
    /// <summary>The row the box shows for the opened row and the rows shown, or null when the box shows none.</summary>
    /// <param name="selected">The opened row, or null.</param>
    /// <param name="chain">The rows shown.</param>
    /// <returns>The row, or null.</returns>
    ClassicSpeakerRow? RowToShow(InfoDialogueNode? selected, IReadOnlyList<InfoDialogueNode> chain);
}
