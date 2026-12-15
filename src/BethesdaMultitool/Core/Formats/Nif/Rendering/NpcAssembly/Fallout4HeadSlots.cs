namespace BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;

/// <summary>The body slots, counted from 30, at which a Fallout 4 or 76 race wears its head, hair and beard.</summary>
/// <param name="Head">Headwear here hides the whole head.</param>
/// <param name="Hair">Headwear here hides the top of the hair, and in the next slot the long hair.</param>
/// <param name="Beard">Headwear here hides the beard.</param>
/// <remarks>RACE DATA at 48, 52 and 64; a number outside 0 to 31 means none.</remarks>
internal readonly record struct Fallout4HeadSlots(int Head, int Hair, int Beard);
