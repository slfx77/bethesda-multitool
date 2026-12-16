namespace BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;

/// <summary>The body slots, counted from 30, at which a Skyrim race wears its head and its hair.</summary>
/// <param name="Head">Headwear here hides the whole head.</param>
/// <param name="Hair">Headwear here hides the hair; what it covers beside the hair leaves the head as well.</param>
/// <remarks>RACE DATA at 68 and 72; a number outside 0 to 31 means none.</remarks>
internal readonly record struct SkyrimHeadSlots(int Head, int Hair);
