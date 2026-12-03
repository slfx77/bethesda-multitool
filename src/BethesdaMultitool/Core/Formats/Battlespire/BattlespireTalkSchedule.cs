using System.Text;

namespace BethesdaMultitool.Core.Formats.Battlespire;

/// <summary>One clip of a line's schedule and where it starts on the voice's clock.</summary>
/// <param name="Start">The position of the clip's start, 0 being the voice's first sample.</param>
/// <param name="Clip">The clip.</param>
internal readonly record struct BattlespireTalkScheduledClip(TimeSpan Start, BattlespireTalkClip Clip);

/// <summary>
///     The clip choice at a clip's end (ours): the game draws <c>lo + rand() % n</c> (sub_1d8a3) from the C runtime's
///     one stream, which the whole game consumes, so no sequence can be its own. Kept: <c>r % count</c> over the game's
///     counts. Replaced: r is bits 31..17 of a 32-bit linear congruential state (x 1,664,525 + 1,013,904,223), seeded
///     with the step code's FNV-1a (<see cref="BattlespireTalkSchedule.SeedOf" />), one draw per clip end, so a line
///     always plays the same clips.
/// </summary>
/// <param name="seed">The seed.</param>
internal struct BattlespireTalkClipChoice(uint seed)
{
    private uint _state = seed;

    /// <summary>The next clip index below <paramref name="count" />.</summary>
    /// <param name="count">The clips to choose from.</param>
    /// <returns>The index.</returns>
    public int Next(int count)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(count);
        _state = unchecked(_state * 1_664_525u + 1_013_904_223u);
        return (int)((_state >> 17) % (uint)count);
    }
}

/// <summary>
///     Which clip image the speaker box shows at each point of a line's voice (BS-DIALOGUE-SPRITE), by the owner's
///     choice of the game's no-sound rule: sub_1cf89 is true for 4,000 ms from the voice's start when no digital audio
///     plays (0x1CE82..0x1CE9A, 0x1CF97..0x1CFCC), and at each clip's end sub_58226 opens a talk clip while it is true,
///     else a wait clip (0x5827C..0x58307). Position 0 is the voice's first sample. The first clip is the set's talk
///     00; it starts from an accumulator of 0, so the game shows its frame 1 one delay late, and it lasts N + 2 delays
///     (BMT shows frame 1 in that first delay, where the game shows black, the palette zeroed at the open, sub_5bf7a,
///     inferred: ours). Every later clip lasts N + 1 delays: frames 1..N, then the loop-back block, which restores
///     frame 1 in every retail clip. At a clip's end T the next clip is a talk clip when T &lt; 4,000 ms, else a wait
///     clip, chosen by <see cref="BattlespireTalkClipChoice" />; clips are scheduled to the one that holds the voice's
///     end. A line with no voice has its first clip only. Nothing follows the voice's content: the game has no mouth
///     set and no lip data. All arithmetic is in whole ticks; <see cref="ImageAt" /> holds no state, so a seek shows
///     what a play shows there.
/// </summary>
internal sealed class BattlespireTalkSchedule
{
    /// <summary>How long the talk clips are chosen after the voice starts (the game's no-sound rule).</summary>
    public const int TalkWindowMilliseconds = 4_000;

    private const long TalkWindowTicks = TalkWindowMilliseconds * TimeSpan.TicksPerMillisecond;

    private readonly long[] _starts;

    private BattlespireTalkSchedule(List<BattlespireTalkScheduledClip> clips, TimeSpan duration)
    {
        Clips = clips;
        Duration = duration;
        _starts = clips.Select(static clip => clip.Start.Ticks).ToArray();
    }

    /// <summary>The clips in play order, the first at 0.</summary>
    public IReadOnlyList<BattlespireTalkScheduledClip> Clips { get; }

    /// <summary>The voice's length (the data chunk's frames over its rate); zero for a line with no voice.</summary>
    public TimeSpan Duration { get; }

    /// <summary>
    ///     The seed of a step code: FNV-1a 32 of its Latin-1 bytes upper-cased (FNV-1a("SK1A11") = 0xDFEC7B6F).
    /// </summary>
    /// <param name="code">The step code.</param>
    /// <returns>The seed.</returns>
    public static uint SeedOf(string code)
    {
        ArgumentNullException.ThrowIfNull(code);
        var hash = 2_166_136_261u;
        foreach (var value in Encoding.Latin1.GetBytes(code.ToUpperInvariant()))
        {
            hash = unchecked((hash ^ value) * 16_777_619u);
        }

        return hash;
    }

    /// <summary>Schedules a line's clips (see the type remarks); decodes each clip it plays.</summary>
    /// <param name="set">The talker's clip set.</param>
    /// <param name="code">The step code (the seed); empty for a row with no step.</param>
    /// <param name="duration">The voice's length; zero for none.</param>
    /// <param name="cancellationToken">Cancels the decodes.</param>
    /// <returns>The schedule.</returns>
    public static BattlespireTalkSchedule Build(BattlespireTalkClipSet set, string code, TimeSpan duration,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(set);
        ArgumentNullException.ThrowIfNull(code);
        ArgumentOutOfRangeException.ThrowIfLessThan(duration, TimeSpan.Zero);
        var first = set.Clip(set.Talk[0], cancellationToken);
        var clips = new List<BattlespireTalkScheduledClip> { new(TimeSpan.Zero, first) };
        var choice = new BattlespireTalkClipChoice(SeedOf(code));
        var end = (first.FrameCount + 2L) * first.DelayTicks;
        while (end <= duration.Ticks)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var pool = end < TalkWindowTicks ? set.Talk : set.Wait;
            var clip = set.Clip(pool[choice.Next(pool.Count)], cancellationToken);
            clips.Add(new BattlespireTalkScheduledClip(TimeSpan.FromTicks(end), clip));
            end += (clip.FrameCount + 1L) * clip.DelayTicks;
        }

        return new BattlespireTalkSchedule(clips, duration);
    }

    /// <summary>
    ///     The clip and frame shown at a position, clamped to the voice: the frame is 0 for the clip's frame 1, which
    ///     the loop-back image and the first clip's leading delay show too.
    /// </summary>
    /// <param name="audioPosition">The voice's position.</param>
    /// <returns>The clip and its frame.</returns>
    public (BattlespireTalkClip Clip, int Frame) ImageAt(TimeSpan audioPosition)
    {
        var ticks = Math.Clamp(audioPosition.Ticks, 0, Duration.Ticks);
        var at = Array.BinarySearch(_starts, ticks);
        if (at < 0)
        {
            at = ~at - 1;
        }

        var (start, clip) = Clips[at];
        var image = (ticks - start.Ticks) / clip.DelayTicks - (at == 0 ? 1 : 0);
        return (clip, image <= 0 || image >= clip.FrameCount ? 0 : (int)image);
    }
}
