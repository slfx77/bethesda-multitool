namespace BethesdaMultitool.Core.Formats.SaveGame.Models;

/// <summary>An extra of an item or reference: its type code (EXTRA_*) and its value where it is a single one.</summary>
public sealed record SaveExtra(byte Type, object? Value);
