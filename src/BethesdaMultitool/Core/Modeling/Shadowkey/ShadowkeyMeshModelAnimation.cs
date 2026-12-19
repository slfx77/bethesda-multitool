using System.Globalization;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Formats.Travels.Shadowkey;
using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Modeling.Shadowkey;

/// <summary>
///     The clips of an animated Shadowkey mesh document (cut-2 plan section 3.5, decision D5): one
///     <see cref="SceneAnimation" /> per sequence, named <c>seqNN</c>, holding one <see cref="SceneMorphTrack" /> over the
///     N-1 frame targets on each clip node: every skin node (<see cref="ShadowkeyMeshModelLayerResult.ClipNodes" />;
///     cut-2 review finding 1, option (c), adopted with Shared SA-K3), the same key and weight arrays on each.
/// </summary>
/// <remarks>
///     <para>
///         Keys: for a sequence <c>[start, end)</c> of length L at rate r, whose speed in the game is S
///         (<see cref="Speed" />), key i at <c>fl32(256 i) / fl32(S)</c> seconds for i = 0 .. L-1 with one-hot weights on
///         target <c>start + i - 1</c> (all zero where the frame is 0, the base frame), plus ONE DERIVED FINAL KEY at
///         <c>256 L / S</c> repeating frame <c>end - 1</c>, so the clip spans L frame periods and its last pose holds for
///         one period. Step interpolation: 6r51.app's mesh drawer shows the whole frame of the 8.8 counter and never
///         blends two (0x10056EB0).
///         <see cref="SceneAnimation.DurationSeconds" /> stays null: the GLB writer refuses a clip whose authored duration
///         differs from its last key (Shared <c>ModelGltfAdmission</c>), and the derived key carries the end, as cut 1c's
///         <c>.3DC</c> clip does.
///     </para>
///     <para>
///         Timing (read from 6r51.app 2026-12-18): starting a sequence turns its rate into a speed S in 1/256 frame per
///         second (0x100655A8) and every update adds <c>(dt x S) &gt;&gt; 8</c> to the 8.8 frame counter, dt being the
///         update's time in 1/256 second (0x10065438, 0x10069CAC); so S / 256 frames per second, stated as
///         <see cref="SceneAnimationTiming.FramesPerSecond" /> with the raw rate in unit <see cref="RawRateUnit" />,
///         ReverseEngineered, with <see cref="RateEvidence" />. Rate 10 is 15 frames per second and rate 1 is 1.46, where
///         BMT read the rate itself as frames per second until then. Loop or once (G3) is the caller's choice per play
///         (a script, the walk and idle loops, a swing once, a death holding its last frame) and is not declared; which
///         weapon rides which body (G4) and the skin (G5) are script data. A one-frame record gets no clip; its sequence
///         stays in the <c>bmt.shadowkey.mesh.sequences</c> native row.
///     </para>
/// </remarks>
internal static class ShadowkeyMeshModelAnimation
{
    /// <summary>The raw rate unit every clip states.</summary>
    public const string RawRateUnit = "shadowkey.sequence.rate";

    /// <summary>The timing evidence every clip states.</summary>
    public const string RateEvidence =
        "6r51.app (read 2026-12-18): a sequence starts at speed S = 15 x trunc(rate x 65536 / 2560) in 1/256 frame per " +
        "second, kept to 16 bits (0x100655A8; rate 10 is 0xF00), and each update adds (dt x S) >> 8 to the 8.8 frame " +
        "with dt = (ms x 256) / 1000 clamped to 4..64 (0x10065438, 0x10069CAC; the clock's unit is inferred), so S / 256 " +
        "frames per second before the per-update truncation of dt; the drawer shows whole frames (Step, 0x10056EB0); " +
        "the derived final key (the last pose held one period) is stated";

    /// <summary>The speed rate 10 starts at, and every retail entity call passes as its speed scale.</summary>
    public const int RateTenSpeed = 0xF00;

    /// <summary>
    ///     The humanoid sequence table the four tunic bodies, delfran, orc_ice_warrior and the six weapon records share
    ///     (the first 9 entries or all 11).
    /// </summary>
    public static IReadOnlyList<ShadowkeySequence> HumanoidTable { get; } =
    [
        new(0, 1, 10), new(1, 22, 10), new(22, 31, 10), new(31, 42, 10), new(42, 66, 10), new(66, 98, 10),
        new(98, 106, 10), new(106, 116, 3), new(116, 127, 3), new(127, 138, 10), new(138, 144, 10)
    ];

    /// <summary>The clip name of sequence <paramref name="index" />.</summary>
    public static string ClipName(int index)
    {
        return string.Create(CultureInfo.InvariantCulture, $"seq{index:00}");
    }

    /// <summary>
    ///     The speed a sequence of rate <paramref name="rate" /> starts at in 6r51.app (0x100656FC..0x1006573C), in 1/256
    ///     frame per second: <c>0xF00</c> for rate 10, else <c>15 x trunc(r x 65536 / 2560)</c> with r the rate read as
    ///     a signed 16-bit word, kept to its low 16 bits (the entity stores it as a halfword at +0x80). Zero for rate 0,
    ///     and for any rate the 16 bits wrap to zero (no retail rate does: they run 1 to 29).
    /// </summary>
    public static int Speed(int rate)
    {
        var signed = (int)unchecked((short)(ushort)rate);
        if (signed == 10)
        {
            return RateTenSpeed;
        }

        var steps = (signed << 16) / 2560;
        return unchecked(15 * steps) & 0xFFFF;
    }

    /// <summary>The frames per second of speed <paramref name="speed" />: <c>speed / 256</c>.</summary>
    public static double FramesPerSecond(int speed)
    {
        return speed / 256.0;
    }

    /// <summary>
    ///     The time of key <paramref name="key" /> at speed <paramref name="speed" /> (<see cref="Speed" />):
    ///     <c>fl32(256 key) / fl32(speed)</c>, one correctly rounded float32 division.
    /// </summary>
    public static float KeyTime(int key, int speed)
    {
        return key * 256 / (float)speed;
    }

    /// <summary>True when the record's sequences are the humanoid table or its first 9 or more entries.</summary>
    public static bool IsHumanoid(IReadOnlyList<ShadowkeySequence> sequences)
    {
        ArgumentNullException.ThrowIfNull(sequences);
        if (sequences.Count < 9 || sequences.Count > HumanoidTable.Count)
        {
            return false;
        }

        for (var i = 0; i < sequences.Count; i++)
        {
            if (sequences[i] != HumanoidTable[i])
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>True when a multi-frame sequence runs at rate 1, the slowest retail rate (G6: no special case in the game).</summary>
    public static bool HasSuspectRate(IReadOnlyList<ShadowkeySequence> sequences)
    {
        ArgumentNullException.ThrowIfNull(sequences);
        foreach (var sequence in sequences)
        {
            if (sequence.Length > 1 && sequence.Rate == 1)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>The clip of one sequence over <paramref name="frameCount" /> frames, driving every node in <paramref name="nodes" />.</summary>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     The record has fewer than 2 frames or the sequence's speed is zero (a caller contract: the document builder
    ///     refuses such a sequence as invalid data first, <see cref="ShadowkeyMeshDocumentBuilder.RequireDocumentable" />).
    /// </exception>
    public static SceneAnimation Create(int index, ShadowkeySequence sequence, int frameCount, IReadOnlyList<int> nodes)
    {
        ArgumentNullException.ThrowIfNull(nodes);
        if (frameCount < 2)
        {
            throw new ArgumentOutOfRangeException(nameof(frameCount), frameCount, "A clip needs at least two frames.");
        }

        var speed = Speed(sequence.Rate);
        if (speed == 0)
        {
            throw new ArgumentOutOfRangeException(nameof(sequence), sequence,
                "A sequence whose speed is zero never advances and cannot be timed.");
        }

        var targets = frameCount - 1;
        var length = sequence.Length;
        var times = new float[length + 1];
        var weights = new float[(length + 1) * targets];
        for (var key = 0; key <= length; key++)
        {
            times[key] = KeyTime(key, speed);
            var frame = key < length ? sequence.Start + key : sequence.EndExclusive - 1;
            if (frame > 0)
            {
                weights[key * targets + frame - 1] = 1f;
            }
        }

        var tracks = new List<SceneMorphTrack>(nodes.Count);
        foreach (var node in nodes)
        {
            tracks.Add(new SceneMorphTrack(node, targets, times, weights, SceneInterpolation.Step));
        }

        var extras = new JsonObject
        {
            ["start"] = sequence.Start,
            ["end"] = sequence.EndExclusive,
            ["rate"] = sequence.Rate
        };
        return new SceneAnimation(ClipName(index), tracks, extras.ToJsonString(), durationSeconds: null,
            timing: new SceneAnimationTiming(FramesPerSecond(speed), sequence.Rate, RawRateUnit,
                SceneValueProvenance.ReverseEngineered, RateEvidence));
    }
}
