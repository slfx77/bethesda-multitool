using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;
using BethesdaMultitool.Core.Formats.Papyrus;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Appearance;

/// <summary>
///     Finds the scripts that run on a Skyrim person because of the permanent abilities of the race and of the person. They
///     put the flames on a flame atronach, the leaves around a spriggan and the glow into the eyes of a draugr.
/// </summary>
internal static class SkyrimAbilityResolver
{
    /// <summary>Returns the scripts that name a visual effect with a model or an armor.</summary>
    /// <param name="index">The scanned records.</param>
    /// <param name="npc">The record that gives the race and the sex.</param>
    /// <param name="race">The race.</param>
    /// <param name="abilities">The abilities of the person, from the record or from its template.</param>
    internal static IReadOnlyList<SkyrimPersonScript> Resolve(NpcAppearanceIndex index, NpcScanEntry npc, RaceScanEntry? race,
        IReadOnlyList<uint> abilities)
    {
        ArgumentNullException.ThrowIfNull(index);
        ArgumentNullException.ThrowIfNull(npc);
        ArgumentNullException.ThrowIfNull(abilities);
        return [.. (race?.AbilityFormIds ?? []).Concat(abilities).Distinct()
            .SelectMany(ability => index.Abilities.GetValueOrDefault(ability) ?? []).Distinct()
            .SelectMany(effect => index.EffectScripts.GetValueOrDefault(effect) ?? [])
            .Select(script => Describe(index, npc, script))
            .Where(static script => script.Models.Count + script.Clothes.Count > 0)];
    }

    private static SkyrimPersonScript Describe(NpcAppearanceIndex index, NpcScanEntry npc, SkyrimEffectScript script)
    {
        var models = new Dictionary<uint, string>();
        var clothes = new Dictionary<uint, IReadOnlyList<EquippedItem>>();
        foreach (var form in script.Properties.Values.OfType<ScriptForm>().Select(static form => form.FormId).Distinct())
        {
            if (index.VisualEffectArt.TryGetValue(form, out var art) && index.ArtModels.TryGetValue(art, out var model))
            {
                models.Add(form, NpcAppearancePathDeriver.AsMeshPath(model)!);
            }
            else if (index.Armors.ContainsKey(form))
            {
                clothes.Add(form, SkyrimNpcSourceResolver.ResolveArmor(index, npc, form, []));
            }
        }

        return new SkyrimPersonScript(script, models, clothes);
    }
}
