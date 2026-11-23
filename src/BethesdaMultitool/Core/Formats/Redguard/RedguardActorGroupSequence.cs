namespace BethesdaMultitool.Core.Formats.Redguard;

/// <summary>Authored frame occurrences for a single RAGR group selected from a fresh, forward-playing actor state.</summary>
/// <param name="GroupId">Original group slot.</param>
/// <param name="TicksPerFrame">Positive frame delay in nominal simulation ticks.</param>
/// <param name="Frames">Ordered RAAN frame references, including holds and the introduction before a loop.</param>
/// <param name="LoopStartFrame">Zero-based occurrence to repeat from, or null when the group ends.</param>
internal sealed record RedguardActorGroupSequence(ushort GroupId, int TicksPerFrame,
    IReadOnlyList<RedguardRgmRestFrame> Frames, int? LoopStartFrame)
{
    /// <summary>
    ///     0x66AC0 reads [system] normal_frame_rate and 0xA3388 accumulates its 8-bit fractional tick scale.
    ///     0xA32D5 publishes integer crossings to 0x3AADD8 for the actor step at 0x1A434. A preview can schedule
    ///     nominal ticks at this rate; the game additionally smooths the divisor against measured rendering speed.
    /// </summary>
    internal static int? NominalTicksPerSecond(ReadOnlySpan<byte> systemIni)
    {
        var rate = RedguardSystemIni.ReadInteger(systemIni, "system", "normal_frame_rate");
        if (rate == 0) return 12;
        return rate > 0 && rate <= (int.MaxValue >> 8) ? rate : null;
    }

    /// <summary>
    ///     Reads independently playable groups in source order. A fresh 0x1A0D7 request supplies no additional
    ///     delay, pending replacement, reverse flag or counted-loop state. Script-driven changes are outside this
    ///     selected-group view. Other groups are independent when one requires an unimplemented opcode.
    /// </summary>
    internal static IReadOnlyList<RedguardActorGroupSequence> Read(RedguardRgmAnimatedObject actor, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(actor);
        token.ThrowIfCancellationRequested();
        var groupCounts = new int[RedguardRgmAnimations.MaximumGroupId + 1];
        foreach (var group in actor.Groups)
        {
            token.ThrowIfCancellationRequested();
            if (group.Id < groupCounts.Length) groupCounts[group.Id]++;
        }
        // RG.EXE 0x912C4 builds the flat frame table in RAAN order. Keep one cumulative end per mesh instead.
        var ends = new long[actor.Meshes.Count];
        var stems = new string?[actor.Meshes.Count];
        long total = 0;
        for (var i = 0; i < ends.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            total += actor.Meshes[i].FrameCount;
            ends[i] = total;
        }
        var framesByIndex = new Dictionary<int, RedguardRgmRestFrame>();
        var groups = new List<RedguardActorGroupSequence>();
        foreach (var group in actor.Groups)
        {
            token.ThrowIfCancellationRequested();
            if (group.Id >= groupCounts.Length || groupCounts[group.Id] != 1 || group.DelayByte == 0) continue;
            var sequence = TraceGroup(group, Resolve, token);
            if (sequence is not null) groups.Add(sequence);
        }
        return groups.AsReadOnly();

        RedguardRgmRestFrame? Resolve(int flat)
        {
            if (flat < 0 || flat >= total) return null;
            if (framesByIndex.TryGetValue(flat, out var frame)) return frame;
            int lo = 0, hi = ends.Length - 1;
            while (lo < hi)
            {
                var mid = lo + (hi - lo) / 2;
                if (flat < ends[mid]) hi = mid;
                else lo = mid + 1;
            }
            var local = (int)(flat - (lo == 0 ? 0 : ends[lo - 1]));
            var stem = stems[lo] ??= RedguardRgmAnimations.Stem(actor.Meshes[lo].Path);
            if (string.IsNullOrWhiteSpace(stem)) return null;
            frame = new RedguardRgmRestFrame(lo, stem, local, flat);
            framesByIndex.Add(flat, frame);
            return frame;
        }
    }

    private static RedguardActorGroupSequence? TraceGroup(RedguardRgmAnimationGroup group,
        Func<int, RedguardRgmRestFrame?> resolve, CancellationToken token)
    {
        var frames = new List<RedguardRgmRestFrame>();
        // Value zero marks an unvisited instruction; the same PC in this stateless subset repeats the same path.
        var firstVisit = new int[group.Entries.Count];
        var pc = 0;
        while ((uint)pc < (uint)group.Entries.Count)
        {
            token.ThrowIfCancellationRequested();
            if (firstVisit[pc] != 0)
            {
                var loop = firstVisit[pc] - 1;
                return loop < frames.Count ? new(group.Id, group.DelayByte, frames.AsReadOnly(), loop) : null;
            }
            firstVisit[pc] = frames.Count + 1;
            var entry = group.Entries[pc];
            switch (entry & 15)
            {
                case RedguardRgmAnimations.FrameEntryKind:
                    // 0x9225D resolves the complete on-disk flat index before the packed runtime opcode is decoded.
                    if (resolve(entry >> 4) is not { } frame) return null;
                    frames.Add(frame);
                    pc++;
                    break;
                case 1:
                    return frames.Count != 0 ? new(group.Id, group.DelayByte, frames.AsReadOnly(), null) : null;
                case 2:
                    // 0x1A434 writes the entry operand to the signed 16-bit PC in fresh forward state.
                    pc = (short)(entry >> 4);
                    break;
                case RedguardRgmAnimations.StepEntryKind:
                    // 0x1AABC steps over this marker while no replacement group is queued.
                    pc++;
                    break;
                default:
                    return null;
            }
        }
        return null;
    }
}
