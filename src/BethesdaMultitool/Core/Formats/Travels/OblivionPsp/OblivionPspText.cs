namespace BethesdaMultitool.Core.Formats.Travels.OblivionPsp;

/// <summary>The result of one key lookup of <see cref="OblivionPspTextLookup" />.</summary>
/// <param name="State">What the lookup found.</param>
/// <param name="Key">The key looked up (0 for <see cref="OblivionPspTextState.NotStored" />).</param>
/// <param name="Text">The stored text (every UTF-16 unit kept) when <see cref="OblivionPspTextState.Present" />; null otherwise.</param>
internal readonly record struct OblivionPspText(OblivionPspTextState State, uint Key, string? Text);
