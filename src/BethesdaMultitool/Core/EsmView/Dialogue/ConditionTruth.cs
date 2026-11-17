namespace BethesdaMultitool.Core.EsmView.Dialogue;

/// <summary>A condition's truth at a state: decided true, decided false, or only play decides.</summary>
internal enum ConditionTruth
{
    True,
    False,
    Unknown
}

/// <summary>A condition's truth and the value the state gave its function (null when play decides).</summary>
internal readonly record struct ConditionOutcome(ConditionTruth Truth, float? Value)
{
    internal static ConditionOutcome Unknown { get; } = new(ConditionTruth.Unknown, null);
}
