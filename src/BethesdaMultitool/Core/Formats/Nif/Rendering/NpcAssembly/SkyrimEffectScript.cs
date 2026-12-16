namespace BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;

/// <summary>A script that a Skyrim magic effect starts, with the values of its properties.</summary>
/// <param name="Name">The script.</param>
/// <param name="Properties">
///     The values: a <see cref="Papyrus.ScriptForm" />, a number as <see cref="double" />, a <see cref="bool" />, a
///     <see cref="string" /> or null.
/// </param>
internal sealed record SkyrimEffectScript(string Name, IReadOnlyDictionary<string, object?> Properties);

/// <summary>A script that runs on a Skyrim person because of a permanent ability, with what it can put on the person.</summary>
/// <param name="Script">The script and its properties.</param>
/// <param name="Models">The model of each visual effect that a property names.</param>
/// <param name="Clothes">The pieces of each armor that a property names, for the person's race and sex.</param>
internal sealed record SkyrimPersonScript(
    SkyrimEffectScript Script,
    IReadOnlyDictionary<uint, string> Models,
    IReadOnlyDictionary<uint, IReadOnlyList<EquippedItem>> Clothes);
