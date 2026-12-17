using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Appearance;

/// <summary>
///     Finds the NPC_ record that supplies a group of a Fallout 4 or 76 person's data. Every flagged group has a template
///     of its own (TPTA), or else the common one (TPLT), and a template may take the same group from another
///     (TESActorBaseData::GetTemplateForm and TESNPC::CopyFromTemplateForms, Fallout 4 1.10.155). A template may also be a
///     leveled list of people; then one of them is chosen, the same one for every group.
/// </summary>
/// <remarks>
///     Fallout 76's program is not read. Its records have the same thirteen groups and one more behind them, and its
///     files agree: of 3,331 people, the 1,374 that take the first group from a template have no stored head.
/// </remarks>
internal static class Fallout4TemplateSource
{
    /// <summary>Race, sex, body skin, head parts, hair color, body color and the stored head.</summary>
    internal const int Traits = 0;

    /// <summary>The level, its lowest and highest values and whether it follows the player's.</summary>
    internal const int Stats = 1;

    /// <summary>The outfit and the carried items.</summary>
    internal const int Inventory = 8;

    /// <summary>The keywords.</summary>
    internal const int Keywords = 12;

    /// <summary>
    ///     Chooses from the leveled lists of people for one person. The game chooses once for each list and placed person
    ///     and keeps that choice for every group (TESActorBaseData::CalcTemplateForRef), at the level of the place: its
    ///     encounter zone, else the world's level for the cell, else the player's, at least 1
    ///     (TESLeveledList::CalculateCurrentFormListForRef, TESObjectREFR::GetCalcLevel). A person seen without a place
    ///     is chosen at the player's level.
    /// </summary>
    internal static LeveledPicks People(NpcAppearanceIndex index, uint formId, ushort playerLevel) =>
        new(index, formId, Math.Max((ushort)1, playerLevel));

    /// <summary>Returns the supplying record, or the person itself with an issue when the chain names no usable person.</summary>
    internal static (uint FormId, NpcScanEntry Npc) Find(NpcAppearanceIndex index, uint formId, NpcScanEntry npc,
        int group, LeveledPicks people, List<string> issues)
    {
        var (sourceId, source) = (formId, npc);
        var seen = new HashSet<uint> { formId };
        while ((source.TemplateFlags & (1 << group)) != 0)
        {
            var own = source.TemplateGroupFormIds is { } groups && group < groups.Count ? groups[group] : 0;
            var next = own != 0 ? own : source.TemplateFormId ?? 0;
            var what = group switch { Traits => "face and body", Stats => "level", Keywords => "keywords", _ => "outfit" };
            if (index.LeveledNpcRecords.ContainsKey(next))
            {
                next = people.Person(next) ?? 0;
            }
            if (next == 0 || !seen.Add(next))
            {
                issues.Add($"Fallout 4 NPC {sourceId:X8} takes its {what} from a template that names no usable person.");
                return (formId, npc);
            }
            if (!index.Npcs.TryGetValue(next, out var template))
            {
                issues.Add($"Fallout 4 template {next:X8} for the {what} is unavailable.");
                return (formId, npc);
            }
            (sourceId, source) = (next, template);
        }
        return (sourceId, source);
    }

    /// <summary>
    ///     The person's level as TESActorBaseData::GetLevel gives it: the stored level, or under flag 0x80 the player's
    ///     level times the stored thousandths, held at the lowest and highest values where those are not zero. The stats
    ///     template supplies all four (TESNPC::CopyFromTemplateForms).
    /// </summary>
    internal static ushort Level(NpcAppearanceIndex index, uint formId, NpcScanEntry npc, LeveledPicks people,
        ushort playerLevel)
    {
        var (_, source) = Find(index, formId, npc, Stats, people, []);
        if ((source.AcbsFlags & FollowsThePlayer) == 0)
        {
            return source.Level;
        }
        var level = (int)(playerLevel * (source.Level * 0.001f));
        if (source.LowestLevel != 0 && level < source.LowestLevel)
        {
            return source.LowestLevel;
        }
        return source.HighestLevel != 0 && level > source.HighestLevel ? source.HighestLevel : (ushort)level;
    }

    private const uint FollowsThePlayer = 0x80;
}
