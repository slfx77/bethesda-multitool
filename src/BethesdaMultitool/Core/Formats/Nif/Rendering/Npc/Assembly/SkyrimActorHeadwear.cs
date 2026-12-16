using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Export;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Composition;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Assembly;

/// <summary>
///     Hides what worn headwear covers of a Skyrim person's head, by the rule of the original game. A piece in the race's head
///     slot hides the whole head. A piece in its hair slot hides the part of that number of the hair, or a hair shape without
///     parts altogether (TESNPC::FixDisplayedHeadParts); and wherever that same model fills further slots, the parts of those
///     numbers leave every shape of the head, as the long hair and the ears do under a hood (BipedAnim::HideShowSkinParts).
/// </summary>
internal sealed class SkyrimActorHeadwear
{
    private const int FirstSlot = 30;
    private readonly HashSet<int> _covered;
    private readonly HashSet<string> _hair;
    private readonly HashSet<string> _hairModels;
    private readonly bool _hidesHair;
    private readonly int _hairSlot;

    private SkyrimActorHeadwear(NpcAppearance appearance, SkyrimHeadSlots race, uint worn, IEnumerable<int> covered)
    {
        HidesHead = Covers(worn, race.Head);
        _hidesHair = Covers(worn, race.Hair);
        _hairSlot = race.Hair;
        _covered = [.. covered];
        _hair = Fallout4ActorHair.PartNames(appearance);
        _hairModels = appearance.HeadParts.Where(part => part.Definition.EditorId is { } name && _hair.Contains(name))
            .Select(static part => part.MeshPath).OfType<string>().ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Whether the headwear stands in for the whole head, as an executioner's hood does.</summary>
    internal bool HidesHead { get; }

    /// <summary>The rule for the chosen clothes, or null when nothing worn can cover a part of the head.</summary>
    internal static SkyrimActorHeadwear? Create(NpcCompositionPlan plan)
    {
        if (plan.Appearance.SkyrimHeadSlots is not { } race)
        {
            return null;
        }
        // The slots of the armor records decide about head and hair, not those of their models.
        var worn = plan.BodyEquipment.Aggregate(0u, static (slots, item) =>
            slots | (item.SkyrimArmature?.OwningArmorFlags ?? 0));
        var covered = plan.OriginalSkyrimBiped?.SlotsFilledWith(race.Hair) ?? [];
        return Covers(worn, race.Head) || Covers(worn, race.Hair) || covered.Count > 0
            ? new SkyrimActorHeadwear(plan.Appearance, race, worn, covered)
            : null;
    }

    /// <summary>The triangles of a head shape that stay in view.</summary>
    /// <param name="part">The shape.</param>
    /// <param name="path">The model it comes from: the finished head, or the plain model of one head part.</param>
    /// <param name="data">The model file.</param>
    /// <param name="nif">Its blocks.</param>
    internal ushort[] Show(NifExportExtractor.ExtractedMeshPart part, string path, byte[] data, NifInfo nif)
    {
        var mesh = part.Submesh;
        var hair = _hidesHair && (_hairModels.Contains(path) || _hair.Contains(mesh.ShapeName ?? part.Name));
        if (SkyrimBodyPartitions.Read(data, nif, mesh, part.Skin) is not { } parts)
        {
            return hair ? [] : mesh.Triangles;
        }
        var visible = new bool[parts.Ids.Length];
        for (var index = 0; index < visible.Length; index++)
        {
            var slot = OriginalSkyrimBipedState.NormalizeBodyPart(parts.Ids[index]) - FirstSlot;
            visible[index] = !_covered.Contains(slot) && !(hair && slot == _hairSlot);
        }
        return Array.TrueForAll(visible, static value => value)
            ? mesh.Triangles
            : OriginalSkyrimBipedState.SelectTriangles(mesh.Triangles, mesh.Positions.Length / 3, parts.Triangles, visible);
    }

    private static bool Covers(uint worn, int slot) => slot is >= 0 and < 32 && (worn & (1u << slot)) != 0;
}
