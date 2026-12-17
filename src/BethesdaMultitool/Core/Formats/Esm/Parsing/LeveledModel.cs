using BethesdaMultitool.Core.Formats.Esm.Models;

namespace BethesdaMultitool.Core.Formats.Esm.Parsing;

/// <summary>One thing a placed leveled list can show.</summary>
/// <param name="Path">The thing's model.</param>
/// <param name="Bounds">The thing's own bounds, or null when its record has none.</param>
internal readonly record struct LeveledModel(string Path, ObjectBounds? Bounds);
