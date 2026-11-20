namespace BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;

/// <summary>
///     One INFC subrecord of a DIAL, as stored: the response it names (an INFO, usually of another topic), the quest
///     of the QSTI before it (null when no QSTI comes before it), and the INFX after it (null when none follows; an
///     INFX edits the last INFC before it). New Vegas walks such a response in that quest's group of the topic, at
///     the INFX index (New Vegas rule 3; <c>NewVegasWalkOrder</c>). Read for Fallout 3 and New Vegas plugins.
/// </summary>
public sealed record DialogueInfoLink : IReflectedEsmModel
{
    /// <summary>The quest of the QSTI before the INFC, or null when none comes before it.</summary>
    public uint? QuestFormId { get; init; }

    /// <summary>The INFO the INFC names.</summary>
    public uint InfoFormId { get; init; }

    /// <summary>The INFX value after the INFC (the desired index), or null when none follows.</summary>
    public int? Index { get; init; }
}
