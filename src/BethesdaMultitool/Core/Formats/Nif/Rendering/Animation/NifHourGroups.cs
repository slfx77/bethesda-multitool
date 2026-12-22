using BethesdaMultitool.Core.Formats.Nif.Parser;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Animation;

/// <summary>
///     What one material of a script-driven light holds in each named group of its model: the emission or the opacity of
///     "on" and of "off" (New Vegas's casino glows, lit windows and neon signs; <c>HourGroupSchedule</c> says which group
///     plays at which hour). A group that leaves the material alone is absent, and the stored value stays.
/// </summary>
/// <param name="ModelPath">The model's archive path, which the hour's state is looked up by.</param>
/// <param name="Loops">Every group of the model, and whether it repeats.</param>
/// <param name="ByGroup">What the material plays in each group that drives it.</param>
internal sealed record NifHourGroups<T>(
    string ModelPath, IReadOnlyDictionary<string, bool> Loops, IReadOnlyDictionary<string, T> ByGroup)
    where T : class
{
    /// <summary>
    ///     The material's animation once the script has settled at an hour. Of the groups it can be playing the repeating
    ///     one is the state it stays in (a sign warms up once, then flickers); without one, the last written.
    /// </summary>
    /// <returns>The animation, or null when the group in play does not drive this material.</returns>
    internal T? Settled(IReadOnlyList<string> playing)
    {
        string? settled = null;
        foreach (var group in playing)
        {
            if (!Loops.TryGetValue(group, out var loops))
            {
                continue;
            }

            settled = group;
            if (loops)
            {
                break;
            }
        }

        return settled is null ? null : ByGroup.GetValueOrDefault(settled);
    }
}

/// <summary>
///     Adds the named groups of a script-driven light to the glow and fade its materials already have. Called only for a
///     model whose script plays them by the hour; every other model decodes as before.
/// </summary>
internal static class NifHourGroupCollector
{
    private static readonly string[] Groups = ["Left", "Right", "Forward", "Backward", "SpecialIdle"];

    internal static void Extend(
        byte[] data,
        NifInfo nif,
        string modelPath,
        ref IReadOnlyDictionary<int, NifMaterialGlowAnimation> glowByMaterial,
        ref IReadOnlyDictionary<int, NifMaterialAlphaController> fadeByMaterial)
    {
        var loops = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        var glows = new Dictionary<int, Dictionary<string, NifMaterialGlowAnimation>>();
        var fades = new Dictionary<int, Dictionary<string, NifMaterialAlphaController>>();
        foreach (var group in Groups)
        {
            if (NifMaterialGlowCollector.CycleOf(data, nif, group) is not { } cycle)
            {
                continue;
            }

            loops[group] = cycle != NifCycleType.Clamp;
            Add(glows, group, NifMaterialGlowCollector.CollectGroup(data, nif, group));
            Add(fades, group, NifMaterialAlphaControllerCollector.CollectGroup(data, nif, group));
        }

        if (glows.Count > 0)
        {
            var extended = glowByMaterial.ToDictionary();
            foreach (var (material, byGroup) in glows)
            {
                var stored = extended.GetValueOrDefault(material) ??
                             byGroup.Values.First() with { Color = null, Multiplier = null };
                extended[material] = stored with
                {
                    HourGroups = new NifHourGroups<NifMaterialGlowAnimation>(modelPath, loops, byGroup)
                };
            }

            glowByMaterial = extended;
        }

        if (fades.Count > 0)
        {
            var extended = fadeByMaterial.ToDictionary();
            foreach (var (material, byGroup) in fades)
            {
                var stored = extended.GetValueOrDefault(material) ?? byGroup.Values.First() with
                {
                    Curve = new NifMorphScalarCurve(NifKeyInterpolation.Linear,
                        NifBlockParsers.ReadMaterialAlpha(data, nif, [material]), [])
                };
                extended[material] = stored with
                {
                    HourGroups = new NifHourGroups<NifMaterialAlphaController>(modelPath, loops, byGroup)
                };
            }

            fadeByMaterial = extended;
        }

        static void Add<T>(
            Dictionary<int, Dictionary<string, T>> all, string group, IReadOnlyDictionary<int, T> found)
        {
            foreach (var (material, animation) in found)
            {
                if (!all.TryGetValue(material, out var byGroup))
                {
                    all[material] = byGroup = new Dictionary<string, T>(StringComparer.OrdinalIgnoreCase);
                }

                byGroup[group] = animation;
            }
        }
    }
}
