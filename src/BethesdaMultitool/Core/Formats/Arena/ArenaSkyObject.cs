namespace BethesdaMultitool.Core.Formats.Arena;

/// <summary>One sky object the loader placed: its file, its ring direction and, for a cloud, its header row.</summary>
/// <param name="FileName">The image file (a family's, a cloud's or the volcano's).</param>
/// <param name="Dx">The ring direction's x (10,000 units out, <see cref="ArenaSkyTrig.Ring" />).</param>
/// <param name="Dz">The ring direction's z.</param>
/// <param name="Row">A cloud's screen row, r &amp; 63; null for a horizon image or the volcano.</param>
internal sealed record ArenaSkyObject(string FileName, short Dx, short Dz, int? Row);
