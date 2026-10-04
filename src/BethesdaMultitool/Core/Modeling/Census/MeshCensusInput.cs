namespace BethesdaMultitool.Core.Modeling.Census;

/// <summary>One command-line input as the census expanded it (plan section 2, <c>inputs[]</c>).</summary>
/// <param name="Path">The full path of the input.</param>
/// <param name="Kind">How it was expanded.</param>
/// <param name="Items">How many items it yielded (files of a directory, selected entries of an archive, 1 for a file).</param>
/// <param name="MissingEntries">
///     The <c>--entry</c> paths an archive input does not contain, as typed; each one makes the census exit 1.
/// </param>
internal sealed record MeshCensusInput(string Path, MeshCensusInputKind Kind, int Items,
    IReadOnlyList<string> MissingEntries);
