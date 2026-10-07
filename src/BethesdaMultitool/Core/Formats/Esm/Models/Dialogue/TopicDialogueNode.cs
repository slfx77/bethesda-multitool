using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;

namespace BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;

/// <summary>
///     A dialogue topic containing an ordered chain of INFO responses.
/// </summary>
public record TopicDialogueNode : IReflectedEsmModel
{
    /// <summary>The parsed topic record (may be null for runtime-only topics).</summary>
    public DialogTopicRecord? Topic { get; init; }

    /// <summary>Topic FormID (always present even if Topic record is null).</summary>
    public uint TopicFormId { get; init; }

    /// <summary>Topic display name or EditorID.</summary>
    public string? TopicName { get; init; }

    /// <summary>Ordered chain of INFO responses within this topic.</summary>
    public List<InfoDialogueNode> InfoChain { get; init; } = [];
}
