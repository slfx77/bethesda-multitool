using Slfx77.Multitool.Core.Documents;

namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>The result of exporting one selected virtual asset.</summary>
/// <param name="VirtualPath">The source-relative input identity.</param>
/// <param name="OutputPath">The destination path when planned, otherwise null.</param>
/// <param name="Success">Whether the output was published.</param>
/// <param name="Error">The failure reason, or null on success.</param>
/// <param name="Note">
///     What the person should know about a written output, or null: the notes of a NIF converted in part, or why a PS3
///     .ddx was kept as stored (<see cref="AssetArchiveTwins" />).
/// </param>
public sealed record AssetExportResult(string VirtualPath, string? OutputPath, bool Success, string? Error,
    DocumentText? Note = null);
