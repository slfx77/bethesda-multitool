using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;

/// <summary>Selects the drawn pieces of a Fallout 4 or Fallout 76 actor from its resolved armatures.</summary>
internal static class FalloutActorParts
{
    internal static IReadOnlyList<EquippedItem> Select(NpcAppearance appearance, bool equipment)
    {
        if (appearance.Game == BethesdaGame.Fallout4)
        {
            var clothes = equipment ? appearance.EquippedItems ?? [] : [];
            foreach (var part in appearance.SkinParts.Concat(clothes))
            {
                RequirePart(part);
            }
            return Fallout4BodySlots.Dress(appearance.SkinParts, clothes);
        }
        var selected = new List<EquippedItem>();
        uint occupied = 0;
        if (equipment && appearance.EquippedItems is { } outfit)
        {
            foreach (var part in outfit)
            {
                RequirePart(part);
                if ((occupied & part.BipedFlags) != 0)
                {
                    throw new NotSupportedException("Overlapping Fallout outfit armatures require an explicit layered selection.");
                }
                occupied |= part.BipedFlags;
                selected.Add(part);
            }
        }
        foreach (var skin in appearance.SkinParts)
        {
            RequirePart(skin);
            // Suppress the body mesh as a whole when the selected clothing owns its slot. Do not
            // intersect unrelated ARMO aggregate flags or draw a second naked body underneath it.
            if ((skin.BipedFlags & occupied) == 0)
            {
                selected.Add(skin);
            }
        }
        return selected;
    }

    private static void RequirePart(EquippedItem part)
    {
        if (part.IsPowerArmor || part.FalloutArmature is null ||
            string.IsNullOrWhiteSpace(part.MeshPath) || part.BipedFlags == 0)
        {
            throw new NotSupportedException("Fallout actor preview requires an explicit ordinary third-person armature.");
        }
    }
}
