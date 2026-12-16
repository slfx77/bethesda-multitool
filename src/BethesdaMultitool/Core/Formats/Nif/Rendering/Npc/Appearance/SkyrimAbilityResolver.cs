using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Core.Formats.Papyrus;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Appearance;

/// <summary>
///     Finds what the permanent abilities of the race and of the person do to a Skyrim person, and what the person's own
///     scripts can do. They put the flames on a flame atronach, the leaves around a spriggan, the glow into the eyes of a
///     draugr and the pale light over a ghost.
/// </summary>
internal static class SkyrimAbilityResolver
{
    /// <summary>The property of magicSetActorAlphaScript, the script that makes the body of a ghost see-through.</summary>
    private const string OpacityProperty = "AlphaValue";

    /// <summary>Returns the glows, and the scripts that name something that can be seen.</summary>
    /// <param name="index">The scanned records.</param>
    /// <param name="npc">The record that gives the race and the sex.</param>
    /// <param name="race">The race.</param>
    /// <param name="abilities">The abilities of the person, from the record or from its template.</param>
    internal static SkyrimAbility Resolve(NpcAppearanceIndex index, NpcScanEntry npc, RaceScanEntry? race,
        IReadOnlyList<uint> abilities)
    {
        ArgumentNullException.ThrowIfNull(index);
        ArgumentNullException.ThrowIfNull(npc);
        ArgumentNullException.ThrowIfNull(abilities);
        var effects = (race?.AbilityFormIds ?? []).Concat(abilities).Distinct()
            .SelectMany(ability => index.Abilities.GetValueOrDefault(ability) ?? []).Distinct().ToArray();
        return new SkyrimAbility(
            [.. effects.Select(effect => index.BodyGlows.GetValueOrDefault(index.EffectGlows.GetValueOrDefault(effect))).OfType<BethesdaBodyGlow>()],
            [.. effects.SelectMany(effect => index.EffectScripts.GetValueOrDefault(effect) ?? [])
                .Select(script => Describe(index, npc, script))
                .Where(static script => script.ShowsSomething || script.Script.Properties.ContainsKey(OpacityProperty))]);
    }

    /// <summary>Returns the person's own scripts that name something that can be seen.</summary>
    /// <param name="index">The scanned records.</param>
    /// <param name="npc">The record that gives the race and the sex.</param>
    /// <param name="scripts">The scripts of the person, from the record or from its template.</param>
    internal static IReadOnlyList<SkyrimPersonScript> ResolveOwn(NpcAppearanceIndex index, NpcScanEntry npc,
        IReadOnlyList<SkyrimEffectScript> scripts)
    {
        ArgumentNullException.ThrowIfNull(index);
        ArgumentNullException.ThrowIfNull(npc);
        ArgumentNullException.ThrowIfNull(scripts);
        return [.. scripts.Select(script => Describe(index, npc, script) with
        {
            Abilities = script.Properties.Values.OfType<ScriptForm>().Select(static form => form.FormId).Distinct()
                .Where(index.Abilities.ContainsKey).ToDictionary(static spell => spell, spell => Resolve(index, npc, null, [spell]))
        }).Where(static script => script.ShowsSomething)];
    }

    private static SkyrimPersonScript Describe(NpcAppearanceIndex index, NpcScanEntry npc, SkyrimEffectScript script)
    {
        var models = new Dictionary<uint, string>();
        var clothes = new Dictionary<uint, IReadOnlyList<EquippedItem>>();
        var glows = new Dictionary<uint, BethesdaBodyGlow>();
        foreach (var form in script.Properties.Values.OfType<ScriptForm>().Select(static form => form.FormId).Distinct())
        {
            if (index.VisualEffectArt.TryGetValue(form, out var art) && index.ArtModels.TryGetValue(art, out var model))
            {
                models.Add(form, NpcAppearancePathDeriver.AsMeshPath(model)!);
            }
            else if (index.BodyGlows.TryGetValue(form, out var glow))
            {
                glows.Add(form, glow);
            }
            else if (index.Armors.ContainsKey(form))
            {
                clothes.Add(form, SkyrimNpcSourceResolver.ResolveArmor(index, npc, form, []));
            }
        }

        return new SkyrimPersonScript(script, models, clothes) { Glows = glows };
    }
}
