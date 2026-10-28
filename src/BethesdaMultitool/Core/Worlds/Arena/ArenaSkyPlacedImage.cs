using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Imaging;

namespace BethesdaMultitool.Core.Worlds.Arena;

/// <summary>One placed sky object with its decoded image as stored (the renderer applies the light row).</summary>
/// <param name="Object">Where the loader placed it.</param>
/// <param name="Image">Its image (a volcano's VOLCANO2.DFA: frame 0).</param>
internal sealed record ArenaSkyPlacedImage(ArenaSkyObject Object, IndexedBitmap Image);
