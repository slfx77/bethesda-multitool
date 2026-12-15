namespace BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;

/// <summary>
///     Hardcore-mode survival stage record. Shared shape for RADS (radiation),
///     DEHY (dehydration), HUNG (hunger), SLPD (sleep deprivation). Each is a
///     48-byte PDB struct with an 8-byte DATA tuple holding (trigger threshold,
///     actor effect FormID: the SPEL applied at the stage, as xEdit's wbDefinitions
///     and the GECK name it). One record per stage (typically 5 stages per category).
/// </summary>
public record SurvivalStageRecord : IReflectedEsmModel
{
    public uint FormId { get; init; }
    public string? EditorId { get; init; }

    /// <summary>Threshold value at which the stage triggers (DATA byte 0-3).</summary>
    public uint Threshold { get; init; }

    /// <summary>The actor effect (a SPEL FormID) applied at the stage (DATA byte 4-7).</summary>
    public uint ActorEffectFormId { get; init; }

    public long Offset { get; init; }
    public bool IsBigEndian { get; init; }
}
