namespace BethesdaMultitool.Core.Formats.Esm.Parsing;

/// <summary>A leveled list as the maps need it.</summary>
/// <param name="Preview">The model in the list's own record, or null.</param>
/// <param name="Entries">The records of the entries that carry no condition, in their order.</param>
internal sealed record LeveledModelList(LeveledModel? Preview, IReadOnlyList<uint> Entries);
