using BethesdaMultitool.Core.Actors.Dialogue;
using BethesdaMultitool.Core.Formats.Battlespire;

namespace BethesdaMultitool.Core.EsmView.Dialogue;

/// <summary>
///     A Battlespire line's talker for the speaker box (BS-DIALOGUE-SPRITE): the clip image its schedule shows at the
///     voice's position (<see cref="BattlespireTalkSchedule.ImageAt" />), cut to 320 x 288 and opaque. Each clip's
///     frame 1 is made once, when the picture is made, and returned whenever that clip shows it (its first image, its
///     loop-back image, and the first clip's leading delay), so <see cref="Rest" /> is the object
///     <see cref="At" /> returns at 0; any other image is made on its first ask and returned again while it stays
///     shown, so the presenter draws each image once. <see cref="At" /> keeps that one image: call it from one thread
///     (the presenter's UI thread).
/// </summary>
internal sealed class BattlespireSpeakerPicture : IDialogueSpeakerPicture
{
    private readonly Dictionary<BattlespireTalkClip, DialogueSpeakerFrame> _firsts = [];
    private readonly BattlespireTalkSchedule _schedule;
    private BattlespireTalkClip? _shownClip;
    private DialogueSpeakerFrame? _shown;
    private int _shownFrame = -1;

    /// <summary>Makes the picture of a schedule, with each of its clips' frame 1.</summary>
    /// <param name="schedule">The line's schedule.</param>
    public BattlespireSpeakerPicture(BattlespireTalkSchedule schedule)
    {
        ArgumentNullException.ThrowIfNull(schedule);
        _schedule = schedule;
        foreach (var scheduled in schedule.Clips)
        {
            if (!_firsts.ContainsKey(scheduled.Clip))
            {
                _firsts[scheduled.Clip] = Frame(scheduled.Clip, 0);
            }
        }

        Rest = _firsts[schedule.Clips[0].Clip];
    }

    /// <summary>The first clip's frame 1: shown on selection, before playback and after Stop.</summary>
    public DialogueSpeakerFrame Rest { get; }

    /// <summary>
    ///     The image at a position of the voice (clamped to it), the same object while the same image shows.
    /// </summary>
    /// <param name="audioPosition">The voice's position.</param>
    /// <returns>The frame.</returns>
    public DialogueSpeakerFrame At(TimeSpan audioPosition)
    {
        var (clip, frame) = _schedule.ImageAt(audioPosition);
        if (frame == 0)
        {
            return _firsts[clip];
        }

        if (_shown is not { } shown || !ReferenceEquals(clip, _shownClip) || frame != _shownFrame)
        {
            shown = Frame(clip, frame);
            _shown = shown;
            _shownClip = clip;
            _shownFrame = frame;
        }

        return shown;
    }

    private static DialogueSpeakerFrame Frame(BattlespireTalkClip clip, int frame)
    {
        return new DialogueSpeakerFrame(BattlespireTalkClip.CropWidth, BattlespireTalkClip.CropHeight,
            clip.ToBgra(frame));
    }
}
