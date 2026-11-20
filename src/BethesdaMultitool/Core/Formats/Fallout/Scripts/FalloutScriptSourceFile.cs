namespace BethesdaMultitool.Core.Formats.Fallout.Scripts;

/// <summary>One compiled script an install resolves: the winning copy of a <c>SCRIPTS\*.INT</c>.</summary>
/// <param name="Path">The virtual path as the winning layer spells it (<c>SCRIPTS\KILLIAN.INT</c>).</param>
/// <param name="Stem">The file stem as that layer spells it (<c>KILLIAN</c>).</param>
/// <param name="Source">The layer it comes from (an archive or the loose directory).</param>
internal sealed record FalloutScriptSourceFile(string Path, string Stem, string Source);
