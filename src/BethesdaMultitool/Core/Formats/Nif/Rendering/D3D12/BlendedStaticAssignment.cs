namespace BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12;

/// <summary>
/// The static slot assignment of one transparent list: every static-class draw gets its slot and material
/// entry, in list order. For a draw whose identity and grass flag equal those of the previous list's draw at a
/// cursor walking in step, that draw's slot and entry are renewed instead of looked up; after a lookup the
/// cursor moves past the previous list's draw that holds the found slot, if there is one. Both lists are runs
/// of per-cell blocks with a fixed order inside each cell, so a block that moved costs one lookup and the rest
/// of its draws hit.
/// </summary>
/// <remarks>
/// The outputs and both tables end exactly as the plain lookup leaves them (every static-class draw acquired in
/// list order, every other draw given no slot), provided the previous assignment passed in is one that
/// <see cref="BlendedStaticConstantsPolicy.CanHintFrom" /> accepts: then every slot and entry it names is still
/// live with the identity of its draw, a renew marks exactly what the hit branch of an acquire marks, and a
/// slot handed to a new identity in this assignment is never one of the previous list's. A refused renew falls
/// back to the lookup, which only marks a renewed slot again. The caller brackets the call with BeginAssignment
/// and EndAssignment of both tables.
/// </remarks>
internal static class BlendedStaticAssignment
{
    /// <summary>Assigns the slots and material entries of <paramref name="next" />.</summary>
    /// <param name="slots">The slot table, with an assignment begun.</param>
    /// <param name="materials">The material table, with an assignment begun.</param>
    /// <param name="next">The list being assigned.</param>
    /// <param name="nextSlots">Receives the slot of each draw of <paramref name="next" />.</param>
    /// <param name="nextMaterials">Receives the material entry of each draw of <paramref name="next" />.</param>
    /// <param name="nextIndexBySlot">
    /// Receives, for every slot given to a draw, that draw's index. It must be indexable by every slot below
    /// the slot table's high water at the end of the assignment.
    /// </param>
    /// <param name="previous">The previously published list; read only below <c>before.Count</c>.</param>
    /// <param name="before">
    /// The previous list's assignment, or <see cref="BlendedStaticPreviousAssignment.None" /> when there is no
    /// usable previous list.
    /// </param>
    /// <param name="hinted">The static draws whose slot and entry were renewed from the previous list.</param>
    /// <param name="lookedUp">The static draws that were looked up in the tables.</param>
    internal static void Run<TDraws>(
        BlendedStaticConstantSlots slots,
        BlendedStaticMaterialTable materials,
        in TDraws next,
        int[] nextSlots,
        int[] nextMaterials,
        int[] nextIndexBySlot,
        in TDraws previous,
        in BlendedStaticPreviousAssignment before,
        out int hinted,
        out int lookedUp)
        where TDraws : struct, IBlendedStaticDrawList
    {
        ArgumentNullException.ThrowIfNull(slots);
        ArgumentNullException.ThrowIfNull(materials);
        // Locals, so the calls through the interface need no defensive copies of the in parameters.
        var draws = next;
        var earlier = previous;
        var beforeSlots = before.Slots;
        var beforeMaterials = before.Materials;
        var beforeIndexBySlot = before.IndexBySlot;
        var beforeCount = before.Count;
        var count = draws.Count;
        var cursor = 0;
        hinted = 0;
        lookedUp = 0;
        for (var i = 0; i < count; i++)
        {
            var identity = draws.Identity(i);
            if (cursor < beforeCount && draws.IsGrass(i) == earlier.IsGrass(cursor)
                && identity.Equals(earlier.Identity(cursor)))
            {
                var slot = beforeSlots[cursor];
                if (slot == BlendedStaticConstantSlots.NoSlot)
                {
                    // The same submesh object and grass flag: not static now either.
                    nextSlots[i] = BlendedStaticConstantSlots.NoSlot;
                    nextMaterials[i] = BlendedStaticMaterialTable.NoMaterial;
                    cursor++;
                    continue;
                }

                var material = beforeMaterials[cursor];
                if (slots.TryRenew(slot) && materials.TryRenew(material))
                {
                    nextSlots[i] = slot;
                    nextMaterials[i] = material;
                    nextIndexBySlot[slot] = i;
                    cursor++;
                    hinted++;
                    continue;
                }
            }

            if (!draws.IsStaticClass(i))
            {
                nextSlots[i] = BlendedStaticConstantSlots.NoSlot;
                nextMaterials[i] = BlendedStaticMaterialTable.NoMaterial;
                continue;
            }

            var found = slots.Acquire(in identity);
            nextSlots[i] = found;
            nextMaterials[i] = materials.Acquire(draws.Submesh(i), draws.ExternalEmittance(i));
            nextIndexBySlot[found] = i;
            lookedUp++;
            // Find this draw's place in the previous list again: that list recorded where each of its slots sits.
            var at = (uint)found < (uint)beforeIndexBySlot.Length ? beforeIndexBySlot[found] : -1;
            if ((uint)at < (uint)beforeCount && beforeSlots[at] == found)
            {
                cursor = at + 1;
            }
        }
    }
}
