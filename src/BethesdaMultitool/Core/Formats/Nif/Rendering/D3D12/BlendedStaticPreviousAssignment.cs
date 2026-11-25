namespace BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12;

/// <summary>
/// The assignment of the previously published batch set, which the next assignment walks in step with its own
/// list: the slot and the material entry of each of its draws, and where each of its slots sits in its list.
/// Only the first <paramref name="Count" /> entries of the two per-draw arrays are meaningful.
/// <see cref="None" /> stands for no usable previous set, and the assignment then looks every draw up.
/// </summary>
/// <param name="Slots">
/// The slot of each draw of the previous set, or <see cref="BlendedStaticConstantSlots.NoSlot" />.
/// </param>
/// <param name="Materials">
/// The material entry of each draw of the previous set, or <see cref="BlendedStaticMaterialTable.NoMaterial" />.
/// </param>
/// <param name="IndexBySlot">
/// Where each slot sits in the previous set's list, indexed by slot; an entry counts only when
/// <paramref name="Slots" /> at that index names the same slot.
/// </param>
/// <param name="Count">The number of draws of the previous set.</param>
internal readonly record struct BlendedStaticPreviousAssignment(
    int[] Slots, int[] Materials, int[] IndexBySlot, int Count)
{
    /// <summary>No previous set: empty arrays and no draws, so no draw is ever compared against it.</summary>
    internal static readonly BlendedStaticPreviousAssignment None = new([], [], [], 0);
}
