namespace BethesdaMultitool.Core.Formats.Esm.Models.Dialogue.Scenes;

/// <summary>
///     One of the player's choices in a Fallout 76 Player Dialogue action, from its ESCE and the ESCS after it. An
///     action holds as many as it needs, up to 17 in SeventySix.esm, where Fallout 4 has its four slots.
/// </summary>
public sealed record Fallout76SceneChoice : IReflectedEsmModel
{
    /// <summary>ESCE, xEdit's "Dialogue Exit"; null when not stored or zero. Most such topics are empty.</summary>
    public uint? ExitTopicFormId { get; init; }

    /// <summary>
    ///     ESCS, xEdit's "Choice"; null when not stored or zero. One INFO of this topic holds what the player picks
    ///     (its prompt), what the NPC says to it and the scene that starts then.
    /// </summary>
    public uint? ChoiceTopicFormId { get; init; }
}
