namespace BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;

/// <summary>An authored quiver-limit override, or a GMST whose malformed metadata cannot rule out that override.</summary>
/// <remarks>Owns detached values and issue strings. The FormID remains local until winning-record rebasing;
/// absence of any override is distinct from an unreadable declaration.</remarks>
internal sealed record OriginalSkyrimQuiverSettingScanEntry
{
    /// <summary>The scanned GMST identity used to retain its selected plugin owner.</summary>
    public required uint FormId { get; init; }

    /// <summary>The decoded setting name when framing establishes one.</summary>
    public string? EditorId { get; init; }

    /// <summary>The unique signed four-byte DATA value, when structurally valid.</summary>
    public int? MaximumArrows { get; init; }

    /// <summary>Unreadable declarations or values outside the currently qualified limit of twenty.</summary>
    public IReadOnlyList<string> PreparationIssues { get; init; } = [];
}
