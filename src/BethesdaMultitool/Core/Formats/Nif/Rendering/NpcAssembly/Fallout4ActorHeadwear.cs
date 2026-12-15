using BethesdaMultitool.Core.Formats.Nif.Parser;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;

/// <summary>
///     Hides what worn headwear covers of a baked head. Fallout 4's rule (TESObjectREFR::FixDisplayedHeadParts and
///     HeadPart::HideShowHair, 1.10.155): the slots of every worn armor record together decide it, not those of its
///     meshes. A hair or beard mesh loses the sub-segment of a covered slot; a mesh without one for that slot is
///     hidden or shown whole, so the last slot asked decides.
/// </summary>
internal sealed class Fallout4ActorHeadwear
{
    private const int FirstSlot = 30;
    private readonly HashSet<string> _beard;
    private readonly HashSet<string> _hair;
    private readonly Fallout4HeadSlots _slots;
    private readonly uint _worn;

    private Fallout4ActorHeadwear(uint worn, Fallout4HeadSlots slots, NpcAppearance appearance)
    {
        _worn = worn;
        _slots = slots;
        _hair = Fallout4ActorHair.PartNames(appearance);
        _beard = Fallout4ActorHair.PartNames(appearance, SkyrimHeadPartType.FacialHair);
    }

    /// <summary>Whether the headwear replaces the whole head, as a closed helmet does.</summary>
    internal bool HidesHead => Covers(_slots.Head);

    /// <summary>The rule for the worn outfit, or null when nothing worn can cover a part of the head.</summary>
    internal static Fallout4ActorHeadwear? Create(NpcAppearance appearance)
    {
        var worn = (appearance.EquippedItems ?? []).Aggregate(0u, static (slots, item) =>
            slots | (item.FalloutArmature?.ArmorBipedFlags ?? 0));
        return appearance.Fallout4HeadSlots is not { } race ||
               new[] { race.Head, race.Hair, race.Hair + 1, race.Beard }.All(slot => !Covers(worn, slot))
            ? null
            : new Fallout4ActorHeadwear(worn, race, appearance);
    }

    /// <summary>The part of a head shape that stays in view; null when nothing does.</summary>
    internal RenderableSubmesh? Show(RenderableSubmesh mesh, string? name, byte[] data, NifInfo nif) =>
        name is null || !_hair.Contains(name) && !_beard.Contains(name)
            ? mesh
            : Show(mesh, name, NifSubIndexSegments.Read(data, nif, mesh.SourceBlockIndex));

    internal RenderableSubmesh? Show(RenderableSubmesh mesh, string name, IReadOnlyList<NifSubIndexSegment> segments)
    {
        int[] slots = [];
        if (_hair.Contains(name))
        {
            slots = [_slots.Hair, _slots.Hair + 1];
        }
        else if (_beard.Contains(name))
        {
            slots = [_slots.Beard];
        }
        var hidden = false;
        var covered = new List<NifSubIndexSegment>();
        foreach (var slot in slots)
        {
            var own = segments.Where(segment => segment.UserIndex == slot + FirstSlot).ToArray();
            if (own.Length == 0)
            {
                hidden = Covers(slot);
            }
            else if (Covers(slot))
            {
                covered.AddRange(own);
            }
        }
        if (hidden)
        {
            return null;
        }
        if (covered.Count == 0)
        {
            return mesh;
        }
        var left = new List<ushort>(mesh.Triangles.Length);
        for (var index = 0; index < mesh.Triangles.Length; index++)
        {
            if (!covered.Any(segment => index >= segment.FirstIndex &&
                                        index < segment.FirstIndex + segment.TriangleCount * 3))
            {
                left.Add(mesh.Triangles[index]);
            }
        }
        return left.Count == 0 ? null : RenderableSubmeshCloner.DeepCloneWithTriangles(mesh, [.. left]);
    }

    private static bool Covers(uint worn, int slot) => slot is >= 0 and < 32 && (worn & (1u << slot)) != 0;

    private bool Covers(int slot) => Covers(_worn, slot);
}
