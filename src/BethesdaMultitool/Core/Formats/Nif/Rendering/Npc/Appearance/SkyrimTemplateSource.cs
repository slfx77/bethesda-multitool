using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Appearance;

/// <summary>
///     Finds the NPC_ record that supplies one group of a Skyrim person's data. Each flag of the record (ACBS offset 18)
///     takes one group from the template (TPLT), and a template may take the same group from its own template. Of the
///     5,118 people of Skyrim.esm, 3,651 have one. A template may also be a leveled list of people; then one of them is
///     chosen, the same one for every group.
/// </summary>
internal static class SkyrimTemplateSource
{
    /// <summary>Race, sex, skin, weight, head parts, hair color, skin color and the finished head.</summary>
    internal const int Traits = 0;

    /// <summary>The level and the other numbers.</summary>
    internal const int Statistics = 1;

    /// <summary>The spells and the abilities.</summary>
    internal const int Spells = 3;

    /// <summary>The outfit and the carried items.</summary>
    internal const int Inventory = 8;

    private const int Scripts = 9;
    private const uint GrowsWithPlayer = 0x80;
    private const int LongestChain = 16;

    /// <summary>Returns the supplying record, or null with an issue when the chain names no usable person.</summary>
    /// <param name="index">The scanned records.</param>
    /// <param name="formId">The person.</param>
    /// <param name="npc">The person's own record.</param>
    /// <param name="group">The bit of the group.</param>
    /// <param name="picks">Chooses from a leveled list of people.</param>
    /// <param name="issues">Receives the reason for a null result.</param>
    internal static (uint FormId, NpcScanEntry Npc)? Find(NpcAppearanceIndex index, uint formId, NpcScanEntry npc,
        int group, SkyrimLeveledPicks picks, List<string> issues)
    {
        var (sourceId, source) = (formId, npc);
        var seen = new HashSet<uint> { formId };
        while (source.TemplateFormId is > 0 and var template && (source.TemplateFlags & (1 << group)) != 0)
        {
            var next = index.LeveledNpcRecords.ContainsKey(template) ? picks.Person(template) : template;
            if (next is not { } nextId || seen.Count > LongestChain || !seen.Add(nextId) ||
                !index.Npcs.TryGetValue(nextId, out var parent))
            {
                issues.Add($"Skyrim NPC {sourceId:X8} takes its {Describe(group)} from the template {template:X8}, " +
                    "which names no usable person.");
                return null;
            }
            (sourceId, source) = (nextId, parent);
        }
        return (sourceId, source);
    }

    /// <summary>
    ///     The scripts of a person. Here a template replaces nothing: TESV.exe adds those of its scripts that the person does
    ///     not have (ObjectBindPolicy::ResolveNPCTemplate).
    /// </summary>
    internal static IReadOnlyList<SkyrimEffectScript> ScriptsOf(NpcAppearanceIndex index, uint formId, NpcScanEntry npc,
        SkyrimLeveledPicks picks, List<string> issues) =>
    [
        .. npc.Scripts.Concat(Find(index, formId, npc, Scripts, picks, issues)?.Npc.Scripts ?? [])
            .DistinctBy(static script => script.Name, StringComparer.OrdinalIgnoreCase)
    ];

    /// <summary>The person's level: the stored one, or the player's share within the stored limits.</summary>
    internal static ushort Level(NpcAppearanceIndex index, uint formId, NpcScanEntry npc, ushort playerLevel)
    {
        var source = Find(index, formId, npc, Statistics, new SkyrimLeveledPicks(index, formId, playerLevel), [])?.Npc ?? npc;
        if ((source.AcbsFlags & GrowsWithPlayer) == 0)
        {
            return Math.Max((ushort)1, source.Level);
        }
        var level = (int)(playerLevel * source.Level / 1000f);
        var highest = source.HighestLevel == 0 ? ushort.MaxValue : source.HighestLevel;
        return (ushort)Math.Max(1, Math.Max((int)source.LowestLevel, Math.Min(level, highest)));
    }

    private static string Describe(int group) => group switch
    {
        Traits => "face and body",
        Statistics => "level",
        Spells => "abilities",
        Scripts => "scripts",
        _ => "clothes and items"
    };
}
