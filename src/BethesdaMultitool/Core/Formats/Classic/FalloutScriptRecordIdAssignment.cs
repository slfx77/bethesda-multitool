namespace BethesdaMultitool.Core.Formats.Classic;

/// <summary>The FormIDs of an install's scripts, and the unlisted stems whose hash another stem had taken.</summary>
/// <param name="Ids">Each stem's FormID (ignoring case).</param>
/// <param name="CollidedWith">An unlisted stem that stepped past a taken index, and the stem that held it.</param>
internal sealed record FalloutScriptRecordIdAssignment(
    IReadOnlyDictionary<string, uint> Ids,
    IReadOnlyDictionary<string, string> CollidedWith);
