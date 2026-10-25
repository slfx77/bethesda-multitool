namespace BethesdaMultitool.Core.Formats.Dialogue.CreationKit;

/// <summary>A diagram edge between diagram node IDs, retained even when an endpoint is absent.</summary>
/// <param name="Id">The diagram-local link identifier.</param>
/// <param name="OriginId">The origin diagram-node ID, or null for an unconnected endpoint.</param>
/// <param name="DestinationId">The destination diagram-node ID, or null for an unconnected endpoint.</param>
/// <param name="Text">The authored link label.</param>
/// <param name="Points">The original route-point text in authored order.</param>
public sealed record DialogueViewLink(string Id, string? OriginId, string? DestinationId, string Text,
    IReadOnlyList<string> Points)
{
    /// <summary>The direct label and explicit font styles; link markup remains literal without a qualified local styling gate.</summary>
    public DialogueViewLabelText? LabelText { get; init; }

    /// <summary>The optional authored Pen/Color in exact #AARRGGBB form, including its alpha channel.</summary>
    /// <remarks>Missing or malformed colors remain null and use the viewer's existing gray fallback.
    /// Their original text remains in the document XML; no historical pen-width or dash-style interpretation is implied.</remarks>
    public uint? StrokeColorArgb { get; init; }

    /// <summary>The authored stacking index shared by the route and its label, or null for the existing order.</summary>
    public int? ZIndex { get; init; }
}
