namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Profiling;

/// <summary>Triggers for the static part of a sun-shadow replay. Multiple changes can be due together.</summary>
[Flags]
internal enum ShadowRefitCause : byte
{
    None = 0,
    Initial = 1,
    Forced = 2,
    Pose = 4,
    Visibility = 8,
    References = 16,
    Terrain = 32
}

/// <summary>
///     Per-frame cascade masks for whole refits and slices that ran. A bit names a cascade, not a draw count.
///     A batch-only refit is a candidate for a more precise cache key, not proof its casters were unchanged.
/// </summary>
internal struct ShadowRefitTelemetry
{
    private int _initial;
    private int _forced;
    private int _pose;
    private int _visibility;
    private int _references;
    private int _terrain;

    /// <summary>Ignore uninitialized keys on first use, and streamed changes still behind their throttle.</summary>
    internal static ShadowRefitCause Classify(bool published, bool forced, bool posePending, bool visibilityPending,
        bool streamingDue, bool referencesChanged, bool terrainChanged)
    {
        var cause = forced ? ShadowRefitCause.Forced : ShadowRefitCause.None;
        if (!published) return cause | ShadowRefitCause.Initial;
        if (posePending) cause |= ShadowRefitCause.Pose;
        if (visibilityPending) cause |= ShadowRefitCause.Visibility;
        if (streamingDue && referencesChanged) cause |= ShadowRefitCause.References;
        if (streamingDue && terrainChanged) cause |= ShadowRefitCause.Terrain;
        return cause;
    }

    /// <summary>Record only work selected after deferral and the per-frame cap, including slice retries.</summary>
    internal void Record(int cascade, ShadowRefitCause cause)
    {
        var bit = 1 << cascade;
        if ((cause & ShadowRefitCause.Initial) != 0) _initial |= bit;
        if ((cause & ShadowRefitCause.Forced) != 0) _forced |= bit;
        if ((cause & ShadowRefitCause.Pose) != 0) _pose |= bit;
        if ((cause & ShadowRefitCause.Visibility) != 0) _visibility |= bit;
        if ((cause & ShadowRefitCause.References) != 0) _references |= bit;
        if ((cause & ShadowRefitCause.Terrain) != 0) _terrain |= bit;
    }

    /// <summary>Snapshot values into the frame trace before the next frame resets this accumulator.</summary>
    internal readonly void WriteTo(Dictionary<string, object?> fields)
    {
        fields["shadowRefitInitialMask"] = _initial;
        fields["shadowRefitForcedMask"] = _forced;
        fields["shadowRefitPoseMask"] = _pose;
        fields["shadowRefitVisibilityMask"] = _visibility;
        fields["shadowRefitReferencesMask"] = _references;
        fields["shadowRefitTerrainMask"] = _terrain;
        fields["shadowRefitReferencesOnlyMask"] =
            _references & ~(_initial | _forced | _pose | _visibility | _terrain);
    }
}
