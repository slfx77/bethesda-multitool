namespace BethesdaMultitool.Core.Modeling.Scene.BrotherhoodOfSteel;

/// <summary>A record name the V-OBJ verification found not sitting where the placed-object rule puts it.</summary>
/// <param name="Pattern">The record name, or its prefix when <paramref name="IsPrefix" /> is set.</param>
/// <param name="IsPrefix">True when <paramref name="Pattern" /> is a name prefix (<c>CYCLE_40_VOff_</c>).</param>
/// <param name="Note">What was measured, one sentence.</param>
internal sealed record BosLevelSceneObjectAnomaly(string Pattern, bool IsPrefix, string Note)
{
    /// <summary>Whether a placement name matches (ordinal, as the engine's name hash distinguishes case).</summary>
    /// <param name="name">The placement's name.</param>
    /// <returns>True on a match.</returns>
    public bool Matches(string? name)
    {
        return name is not null && (IsPrefix
            ? name.StartsWith(Pattern, StringComparison.Ordinal)
            : string.Equals(name, Pattern, StringComparison.Ordinal));
    }
}

/// <summary>
///     The placed objects whose retail data disagrees with the rule the engine applies (V-OBJ, independent verifier
///     section 5 and investigator section 2, 2026-10-12): the scene draws every one by the rule, as the engine does, and
///     lists them in <c>bmt.bos.level.object-anomalies</c> and the objects row, never fitting them.
/// </summary>
internal static class BosLevelSceneObjectAnomalies
{
    /// <summary>The known anomalies, by record name.</summary>
    public static IReadOnlyList<BosLevelSceneObjectAnomaly> All { get; } =
    [
        new("Tarp_4016", false,
            "all 8 placements fit the angle without the 0x4000 quarter turn (113 to 115 vertices against 31 to 39 under " +
            "the rule); drawn by the rule"),
        new("CYCLE_40_VOff_", true,
            "on quarter-turn placements a half turn fits better than the rule; drawn by the rule"),
        new("WIN_VaultLab_Wall", false,
            "on quarter-turn placements a half turn fits better than the rule; drawn by the rule"),
        new("Speciman_Tank_Large_Empty_7695", false,
            "the best free angle fit lies 1.6 to 2.5 degrees clockwise of the rule; drawn by the rule"),
        new("SpecimenTank_770", true,
            "the record scale 0.95 fits the rooms worse than 1.0 (11 placements at 0.25, 22 at 1.0, none favoring 0.95) " +
            "though no script reaches the tanks (no callName, no initScript); the engine applies 0.95, so the scene does")
    ];

    /// <summary>The anomaly a placement name matches, or null.</summary>
    /// <param name="name">The placement's name.</param>
    /// <returns>The first matching anomaly, or null.</returns>
    public static BosLevelSceneObjectAnomaly? Of(string? name)
    {
        return All.FirstOrDefault(anomaly => anomaly.Matches(name));
    }
}
