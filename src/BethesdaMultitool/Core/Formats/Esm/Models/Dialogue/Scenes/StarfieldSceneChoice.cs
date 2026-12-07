namespace BethesdaMultitool.Core.Formats.Esm.Models.Dialogue.Scenes;

/// <summary>One Starfield player dialogue choice, from ESCE through ESCS.</summary>
public sealed record StarfieldSceneChoice : IReflectedEsmModel
{
    public uint? PlayerTopicFormId { get; init; }
    public uint? NpcTopicFormId { get; init; }
    public uint? PlayerSubtypeFormId { get; init; }
    public uint? NpcSubtypeFormId { get; init; }
    public uint? StartSceneFormId { get; init; }
    public uint? PhaseIndex { get; init; }
    public string? PhaseName { get; init; }
}
