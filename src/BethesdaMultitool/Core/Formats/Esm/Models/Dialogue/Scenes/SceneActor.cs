namespace BethesdaMultitool.Core.Formats.Esm.Models.Dialogue.Scenes;

/// <summary>A Starfield scene actor as stored in the scene-level ALID, LNAM and DNAM fields.</summary>
public sealed record SceneActor : IReflectedEsmModel
{
    public int AliasId { get; init; }
    public string? AliasName { get; init; }
    public uint? Flags { get; init; }
    public uint? BehaviourFlags { get; init; }
}
