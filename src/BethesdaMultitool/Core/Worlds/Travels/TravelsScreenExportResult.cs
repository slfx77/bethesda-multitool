using System.Collections.Immutable;

namespace BethesdaMultitool.Core.Worlds.Travels;

/// <summary>What <c>classic screen export</c> wrote.</summary>
/// <param name="PicturePath">The PNG of the view area.</param>
/// <param name="ReportPath">The report beside it.</param>
/// <param name="Report">The report's lines, as written.</param>
internal sealed record TravelsScreenExportResult(string PicturePath, string ReportPath, ImmutableArray<string> Report);
