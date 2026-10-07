namespace BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;

/// <summary>
///     Quest objective information from QOBJ + NNAM subrecords.
/// </summary>
public record QuestObjective : IReflectedEsmModel
{
    /// <summary>Objective index value.</summary>
    public int Index { get; init; }

    /// <summary>Objective display text (NNAM subrecord).</summary>
    public string? DisplayText { get; init; }

    /// <summary>Target stage for completion.</summary>
    public int? TargetStage { get; init; }

    /// <summary>Per-objective targets (QSTA*), each with optional own conditions.</summary>
    public List<QuestObjectiveTarget> Targets { get; init; } = [];
}
