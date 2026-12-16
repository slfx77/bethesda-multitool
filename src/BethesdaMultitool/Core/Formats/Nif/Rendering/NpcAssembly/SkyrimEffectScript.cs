using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;

/// <summary>A script of a Skyrim magic effect or person, with the values of its properties.</summary>
/// <param name="Name">The script.</param>
/// <param name="Properties">
///     The values: a <see cref="Papyrus.ScriptForm" />, a number as <see cref="double" />, a <see cref="bool" />, a
///     <see cref="string" /> or null.
/// </param>
internal sealed record SkyrimEffectScript(string Name, IReadOnlyDictionary<string, object?> Properties);

/// <summary>A script that runs on a Skyrim person, with what it can put on the person.</summary>
/// <param name="Script">The script and its properties.</param>
/// <param name="Models">The model of each visual effect that a property names.</param>
/// <param name="Clothes">The pieces of each armor that a property names, for the person's race and sex.</param>
internal sealed record SkyrimPersonScript(
    SkyrimEffectScript Script,
    IReadOnlyDictionary<uint, string> Models,
    IReadOnlyDictionary<uint, IReadOnlyList<EquippedItem>> Clothes)
{
    /// <summary>The glow of each effect shader that a property names.</summary>
    internal IReadOnlyDictionary<uint, BethesdaBodyGlow> Glows { get; init; } = new Dictionary<uint, BethesdaBodyGlow>();

    /// <summary>What each ability does that a property names; only read for the person's own scripts.</summary>
    internal IReadOnlyDictionary<uint, SkyrimAbility> Abilities { get; init; } = new Dictionary<uint, SkyrimAbility>();

    /// <summary>Whether some property names something that can be seen on the person.</summary>
    internal bool ShowsSomething => Models.Count + Clothes.Count + Glows.Count + Abilities.Count > 0;
}

/// <summary>What permanent abilities do to a Skyrim person.</summary>
/// <param name="Glows">The glows that their magic effects keep on the person without a script.</param>
/// <param name="Scripts">The scripts that they start.</param>
internal sealed record SkyrimAbility(IReadOnlyList<BethesdaBodyGlow> Glows, IReadOnlyList<SkyrimPersonScript> Scripts)
{
    /// <summary>An ability that cannot be seen.</summary>
    internal static SkyrimAbility None { get; } = new([], []);
}
