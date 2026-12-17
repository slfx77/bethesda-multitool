using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Appearance;

/// <summary>
///     Finds the NPC_ record that supplies a group of a Fallout 4 or 76 person's data. Every flagged group has a template
///     of its own (TPTA), or else the common one (TPLT), and a template may take the same group from another
///     (TESActorBaseData::GetTemplateForm and TESNPC::CopyFromTemplateForms, Fallout 4 1.10.155).
/// </summary>
/// <remarks>
///     Fallout 76's program is not read. Its records have the same thirteen groups and one more behind them, and its
///     files agree: of 3,331 people, the 1,374 that take the first group from a template have no stored head.
/// </remarks>
internal static class Fallout4TemplateSource
{
    /// <summary>Race, sex, body skin, head parts, hair color, body color and the stored head.</summary>
    internal const int Traits = 0;

    /// <summary>The outfit and the carried items.</summary>
    internal const int Inventory = 8;

    /// <summary>The keywords.</summary>
    internal const int Keywords = 12;

    /// <summary>Returns the supplying record, or the person itself with an issue when the game has to choose one.</summary>
    internal static (uint FormId, NpcScanEntry Npc) Find(NpcAppearanceIndex index, uint formId, NpcScanEntry npc,
        int group, List<string> issues)
    {
        var (sourceId, source) = (formId, npc);
        var seen = new HashSet<uint> { formId };
        while ((source.TemplateFlags & (1 << group)) != 0)
        {
            var own = source.TemplateGroupFormIds is { } groups && group < groups.Count ? groups[group] : 0;
            var next = own != 0 ? own : source.TemplateFormId ?? 0;
            var what = group switch { Traits => "face and body", Keywords => "keywords", _ => "outfit" };
            if (next == 0 || !seen.Add(next))
            {
                issues.Add($"Fallout 4 NPC {sourceId:X8} takes its {what} from a template that names no usable person.");
                return (formId, npc);
            }
            if (!index.Npcs.TryGetValue(next, out var template))
            {
                issues.Add(index.LeveledNpcs.ContainsKey(next)
                    ? $"The game picks this person's {what} at random from the leveled list {next:X8}."
                    : $"Fallout 4 template {next:X8} for the {what} is unavailable.");
                return (formId, npc);
            }
            (sourceId, source) = (next, template);
        }
        return (sourceId, source);
    }
}
