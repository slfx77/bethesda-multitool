namespace BethesdaMultitool.Tests.Core.Formats.Smacker;

/// <summary>One frame of a <see cref="SmackerMediaFixture" /> movie.</summary>
/// <param name="PaletteColor">Three 6-bit components for palette entry 5, or null for no palette chunk.</param>
/// <param name="AudioChunk">Track 0's whole audio chunk, or null for none in this frame.</param>
internal sealed record SmackerFixtureFrame(byte[]? PaletteColor, byte[]? AudioChunk);
