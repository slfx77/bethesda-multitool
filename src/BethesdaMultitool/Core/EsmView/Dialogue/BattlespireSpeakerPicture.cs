using System.Security.Cryptography;
using BethesdaMultitool.Core.Actors.Dialogue;
using BethesdaMultitool.Core.Formats.Battlespire;

namespace BethesdaMultitool.Core.EsmView.Dialogue;

/// <summary>
///     A Battlespire line's talker for the speaker box (BS-DIALOGUE-SPRITE): the clip image its schedule shows at the
///     voice's position (<see cref="BattlespireTalkSchedule.ImageAt" />), on a 320 x 288 canvas. Each clip's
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
        var pixels = clip.ToBgra(frame);
        const int rimBytes = 6 * BattlespireTalkClip.CropWidth * 4;
        var rim = pixels.AsSpan(pixels.Length - rimBytes);
        // These are the eight observed BGRA strips with SKTALK00's clear parchment geometry.
        // Each source palette index has one replacement color, within two steps per x555 channel.
        // Compare the whole strip: the wings in DSWAIT00 cross the rim for only part of the clip.
        if (Convert.ToHexStringLower(SHA256.HashData(rim)) is
            "935360e50b2f0a8a8c99863c63353f6de3ae111fa146133de364c4a949130ddd" or
            "bf432fdd361f8d2d7e39b6cf55a234b808dad47c5deacad709c0ccf5bf656d5f" or
            "7cbdf5980b1cae60d0728ae0dfbf11359b2affb64002b77cb7c485d8805d4a07" or
            "2566d25bdc10b3d46333fdee79fb5f94cab3043945f5b5c99b8c0d1d5f606fea" or
            "ff73399544acc1939e1960f9bdd0f19970f6e46fca8b5436cd36e50c4d12c622" or
            "46657954b1b11e40e26bcb077eabc18ff33ed4a5f26d659e818b71a522ea3e4e" or
            "7054a80f3b439fc3640ff66d3eb42b44d4f838d4a32dd6711c0c9ab8d7e2024a" or
            "9aa0d1d765d051e40e38a004f61b173aec60f962a0ae6ca7e870014779c1e987")
        {
            rim.Clear(); // Transparent premultiplied BGRA preserves the scale throughout a clip.
        }

        return new DialogueSpeakerFrame(BattlespireTalkClip.CropWidth, BattlespireTalkClip.CropHeight, pixels);
    }
}
