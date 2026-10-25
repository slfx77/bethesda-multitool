namespace BethesdaMultitool.Core.Formats.Dialogue.CreationKit;

/// <summary>An authored diagram node whose record references may be stale or unresolved.</summary>
/// <param name="Id">The diagram-local node identifier, not a plugin FormID.</param>
/// <param name="Kind">The original node class.</param>
/// <param name="Text">The authored labels and cell text.</param>
/// <param name="ToolTip">The unmodified tooltip text.</param>
/// <param name="Bounds">The authored position and size, when present.</param>
/// <param name="FormIds">Potential record references parsed from tooltips without load-order rebasing.</param>
public sealed record DialogueViewNode(string Id, string Kind, string Text, string ToolTip,
    DialogueViewBounds? Bounds, IReadOnlyList<uint> FormIds)
{
    /// <summary>The interpreted table structure, when explicit rows and columns are present.</summary>
    public DialogueViewTable? Table { get; init; }

    /// <summary>The shape's direct label and safe typography; null preserves aggregate-text display for legacy callers and other node classes.</summary>
    public DialogueViewLabelText? LabelText { get; init; }

    /// <summary>The exact ARGB fill of an explicitly nontransparent shape with a referenced solid brush.</summary>
    /// <remarks>Missing, malformed, transparent or unsupported shape styling remains null and uses the existing
    /// viewer fallback. OriginalXml retains every source property; no shape geometry or legacy flags are inferred.</remarks>
    public uint? ShapeFillColorArgb { get; init; }

    /// <summary>The exact ARGB outline from a shape's own explicit pen color.</summary>
    /// <remarks>Missing or malformed colors and other node classes remain null and use the existing
    /// viewer fallback. OriginalXml retains pen width and unsupported legacy styling.</remarks>
    public uint? ShapeStrokeColorArgb { get; init; }

    /// <summary>The exact ARGB foreground from a shape's own explicit text color.</summary>
    /// <remarks>Missing or malformed colors and other node classes remain null, preserving the viewer's
    /// inherited foreground. OriginalXml retains unsupported typography and text-format properties.</remarks>
    public uint? ShapeTextColorArgb { get; init; }

    /// <summary>The authored stacking index, or null to preserve the viewer's existing insertion order.</summary>
    public int? ZIndex { get; init; }
}
