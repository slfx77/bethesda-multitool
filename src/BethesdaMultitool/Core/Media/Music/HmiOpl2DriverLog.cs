namespace BethesdaMultitool.Core.Media.Music;

/// <summary>
///     The Driver.log of an <see cref="HmiOpl2Driver" /> run: how often the run depended on each assumption or
///     unchecked rule (<see cref="HmiOpl2DriverLogKey" />), with a detail breakdown where the rule has one (the
///     ignored status, the controller number, melodic or drum). A render's receipt carries every key, a key the run
///     never reached showing 0.
/// </summary>
internal sealed class HmiOpl2DriverLog
{
    private readonly int[] _counts = new int[Enum.GetValues<HmiOpl2DriverLogKey>().Length];
    private readonly Dictionary<HmiOpl2DriverLogKey, SortedDictionary<string, int>> _details = [];

    /// <summary>How often the run reached <paramref name="key" />.</summary>
    public int Count(HmiOpl2DriverLogKey key)
    {
        return _counts[(int)key];
    }

    /// <summary>
    ///     The detail breakdown of <paramref name="key" /> (empty when it has none or was never reached).
    /// </summary>
    public IReadOnlyDictionary<string, int> Details(HmiOpl2DriverLogKey key)
    {
        return _details.TryGetValue(key, out var details)
            ? details
            : new SortedDictionary<string, int>(StringComparer.Ordinal);
    }

    /// <summary>
    ///     The label a receipt prints for <paramref name="key" />: its class (A1, A2, A3), rule and status.
    /// </summary>
    public static string Describe(HmiOpl2DriverLogKey key)
    {
        return key switch
        {
            HmiOpl2DriverLogKey.FirstSong =>
                "A1 fresh driver, then the Init phase, then MELODIC.BNK and DRUM.BNK [Assumed: DESIGN.md:62]",
            HmiOpl2DriverLogKey.Steal => "A2 voice steal, no free voice (D6) [Read: 0x1ED7..0x1F7B]",
            HmiOpl2DriverLogKey.Sustain => "A2 note-off deferred by CC 64 (D12) [Read: 0x15B4..0x168A]",
            HmiOpl2DriverLogKey.SustainOverflow =>
                "A2 note-off acting at once because 32 are already deferred on the channel (D12) [Read]",
            HmiOpl2DriverLogKey.RetuneGate =>
                "A2 melodic note-on with D11's gate closed (no pitch bend yet, or the bend switch 0): no re-tune " +
                "[Read]",
            HmiOpl2DriverLogKey.VolumeFromCc121 =>
                "A2 note levelled with the channel volume CC 121 set (D9, D13) [Read: 0x174F..0x17D2]",
            HmiOpl2DriverLogKey.VolumeFromImage =>
                "A2 note levelled with the image's initial channel volume (D1, D9) [Read]",
            HmiOpl2DriverLogKey.ProgramLive =>
                "A2 program change under a sounding voice; a later CC 7 tests the new program (D5) [Read: 0x17F9]",
            HmiOpl2DriverLogKey.BendNonCenter => "A2 non-center pitch bend computed (D11) [Read: 0x1A7D]",
            HmiOpl2DriverLogKey.BendLive => "A2 pitch bend under a sounding voice (D14) [Read: 0x19BB]",
            HmiOpl2DriverLogKey.Cc7Live => "A2 CC 7 under a sounding voice (D13) [Read: 0x237F]",
            HmiOpl2DriverLogKey.Cc121Live => "A2 CC 121 under a sounding voice (D13) [Read: 0x174F..0x17D2]",
            HmiOpl2DriverLogKey.Cc121Deferred =>
                "A2 CC 121 while note-offs are deferred; they stay deferred (D13) [Read: 0x174F..0x17D2]",
            HmiOpl2DriverLogKey.Cc123Live => "A2 CC 123 under a sounding voice (D13) [Read: 0x16E9..0x174A]",
            HmiOpl2DriverLogKey.AdditiveRecord =>
                "A2 connection-1 record keyed: C0 bit 0 set, both operators levelled (D8, D9) [Read: 0xE4A..0xE6C]",
            HmiOpl2DriverLogKey.DrumModulator =>
                "A2 drum modulator levelled through channel 9's melodic program (D9) [Read: 0x13BC..0x13E0]",
            HmiOpl2DriverLogKey.UnconvertedRecord => "A2 unconverted record 125-127 used (D3) [Read: 0xD68..0xD7A]",
            HmiOpl2DriverLogKey.FrequencyOutsideTable =>
                "A2 frequency read past its table: key below 12 or above 114 (D1, D10, D11) [Read]",
            HmiOpl2DriverLogKey.VolumeOutsideTable =>
                "A2 volume read past its table: level index 64 or more (D1, D9) [Read]",
            HmiOpl2DriverLogKey.KeyZero => "A2 key 0 keyed: its voice reads as free (D6, D10) [Read]",
            HmiOpl2DriverLogKey.DataByte128 =>
                "A2 controller data byte of 0x80 or more kept raw (D9, D13) [Read; 128 levels as 127: Inferred]",
            HmiOpl2DriverLogKey.ProgramByte128 => "A2 program byte of 0x80 or more stored (D5) [Read]",
            HmiOpl2DriverLogKey.IgnoredStatus => "A3 message status the driver ignores (D4) [Read: 0x80D]",
            HmiOpl2DriverLogKey.IgnoredController => "A3 controller the driver ignores (D13) [Read: 0x1846]",
            HmiOpl2DriverLogKey.IgnoredDrumBend => "A3 pitch bend on channel 9, ignored (D14) [Read: 0x19BB]",
            _ => throw new ArgumentOutOfRangeException(nameof(key), key, null),
        };
    }

    internal void Add(HmiOpl2DriverLogKey key, string? detail = null)
    {
        _counts[(int)key]++;
        if (detail is null)
        {
            return;
        }

        if (!_details.TryGetValue(key, out var details))
        {
            details = new SortedDictionary<string, int>(StringComparer.Ordinal);
            _details[key] = details;
        }

        details[detail] = details.GetValueOrDefault(detail) + 1;
    }
}
