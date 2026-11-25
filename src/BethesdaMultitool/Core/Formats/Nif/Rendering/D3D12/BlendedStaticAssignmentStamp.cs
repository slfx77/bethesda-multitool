namespace BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12;

/// <summary>
/// When a batch set's static slots were assigned: the number of that assignment, the clear generation of the
/// tables then and the length of the transparent list it covered. The default value (assignment 0) means "not
/// assigned", because the first assignment is number 1. A later assignment copies the set's slots and material
/// entries only while the stamp still describes the set, by the rule of
/// <see cref="BlendedStaticConstantsPolicy.CanHintFrom" />.
/// </summary>
/// <param name="Assignment">The number of the assignment, as the slot table counts them.</param>
/// <param name="TableGeneration">The clear generation of the tables when the assignment ran.</param>
/// <param name="DrawCount">The length of the transparent list the assignment covered.</param>
internal readonly record struct BlendedStaticAssignmentStamp(ulong Assignment, ulong TableGeneration, int DrawCount);
