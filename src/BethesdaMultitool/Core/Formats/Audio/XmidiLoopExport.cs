using System.Globalization;

namespace BethesdaMultitool.Core.Formats.Audio;

/// <summary>How an XMIDI conversion treats the sequence's loop (<c>audio decode --loop</c>; see <see cref="XmidiPlayer" />).</summary>
internal enum XmidiLoopMode
{
    /// <summary>
    ///     The driver's playback until the loop that repeats forever would jump back the first time: the intro and one
    ///     pass of the loop. A sequence without such a loop plays to its end of track.
    /// </summary>
    Once,

    /// <summary>The driver's playback until that loop would jump back the K-th time: the intro and K passes.</summary>
    Passes,

    /// <summary>
    ///     <see cref="Once" />, with a <c>loopStart</c> marker right after the FOR and a <c>loopEnd</c> marker where the
    ///     NEXT was, for a player that loops on markers.
    /// </summary>
    Markers,

    /// <summary>
    ///     The stored stream once, every event in stream order, its FOR and NEXT (and the driver's other controllers)
    ///     kept as plain controllers and never executed.
    /// </summary>
    Stream
}

/// <summary>
///     An XMIDI conversion's loop choice: a <see cref="XmidiLoopMode" /> and, for <see cref="XmidiLoopMode.Passes" />,
///     the pass count. <see cref="Once" /> is the default (owner ruling 2026-10-16: a track's loop plays once through in
///     the export).
/// </summary>
internal sealed record XmidiLoopExport
{
    /// <summary>The largest pass count <see cref="ForPasses" /> and <see cref="Parse" /> accept.</summary>
    public const int MaximumPasses = 1000;

    private const string PassesPrefix = "passes:";

    private XmidiLoopExport(XmidiLoopMode mode, int passes)
    {
        Mode = mode;
        Passes = passes;
    }

    /// <summary>The intro and one pass of the loop (the default).</summary>
    public static XmidiLoopExport Once { get; } = new(XmidiLoopMode.Once, 1);

    /// <summary>The intro and one pass, with <c>loopStart</c> and <c>loopEnd</c> markers.</summary>
    public static XmidiLoopExport Markers { get; } = new(XmidiLoopMode.Markers, 1);

    /// <summary>The stored stream once, FOR and NEXT kept as controllers.</summary>
    public static XmidiLoopExport Stream { get; } = new(XmidiLoopMode.Stream, 1);

    /// <summary>How the loop is treated.</summary>
    public XmidiLoopMode Mode { get; }

    /// <summary>Passes of the repeating loop the conversion plays: the count for <see cref="XmidiLoopMode.Passes" />, else 1.</summary>
    public int Passes { get; }

    /// <summary><paramref name="passes" /> passes of the repeating loop; 1 is <see cref="Once" />.</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="passes" /> is outside 1 to <see cref="MaximumPasses" />.</exception>
    public static XmidiLoopExport ForPasses(int passes)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(passes, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(passes, MaximumPasses);
        return passes == 1 ? Once : new XmidiLoopExport(XmidiLoopMode.Passes, passes);
    }

    /// <summary>
    ///     Reads a <c>--loop</c> value, ignoring case: <c>once</c>, <c>passes:K</c>, <c>markers</c> or <c>stream</c>;
    ///     null or blank is <see cref="Once" />.
    /// </summary>
    /// <exception cref="InvalidOperationException">The value is none of those.</exception>
    public static XmidiLoopExport Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return Once;
        }

        var value = text.Trim();
        if (value.Equals("once", StringComparison.OrdinalIgnoreCase))
        {
            return Once;
        }

        if (value.Equals("markers", StringComparison.OrdinalIgnoreCase))
        {
            return Markers;
        }

        if (value.Equals("stream", StringComparison.OrdinalIgnoreCase))
        {
            return Stream;
        }

        if (value.StartsWith(PassesPrefix, StringComparison.OrdinalIgnoreCase)
            && int.TryParse(value.AsSpan(PassesPrefix.Length), NumberStyles.None, CultureInfo.InvariantCulture,
                out var passes)
            && passes is >= 1 and <= MaximumPasses)
        {
            return ForPasses(passes);
        }

        throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture,
            $"'{text}' is not a loop choice: once (the default), passes:K with K from 1 to {MaximumPasses}, markers or stream."));
    }

    /// <summary>The choice as the text the conversion writes at tick 0 and the CLI prints, for example "loop: 3 passes".</summary>
    public string Describe()
    {
        return Mode switch
        {
            XmidiLoopMode.Passes => string.Create(CultureInfo.InvariantCulture, $"loop: {Passes} passes"),
            XmidiLoopMode.Markers => "loop: once through, with loopStart and loopEnd markers",
            XmidiLoopMode.Stream => "loop: the stored stream, FOR and NEXT kept as controllers",
            _ => "loop: once through"
        };
    }

    /// <summary>The <c>--loop</c> value that selects this choice.</summary>
    public override string ToString()
    {
        return Mode switch
        {
            XmidiLoopMode.Passes => string.Create(CultureInfo.InvariantCulture, $"{PassesPrefix}{Passes}"),
            XmidiLoopMode.Markers => "markers",
            XmidiLoopMode.Stream => "stream",
            _ => "once"
        };
    }
}
