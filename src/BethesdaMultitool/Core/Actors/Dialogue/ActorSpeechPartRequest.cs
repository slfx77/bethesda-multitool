namespace BethesdaMultitool.Core.Actors.Dialogue;

/// <summary>One face part to load: its kind and the virtual paths of its NIF and TRI.</summary>
/// <param name="Kind">The face part.</param>
/// <param name="NifPath">The NIF's virtual path, as the actor's composition names it.</param>
/// <param name="TriPath">
///     The TRI's virtual path. For the head it is the appearance's BaseHeadTriPath exactly as the composition's morph
///     loader takes it, and null when the appearance names none (the part then has no TRI to bind); for every other part
///     it is the .tri beside the NIF.
/// </param>
public sealed record ActorSpeechPartRequest(ActorSpeechPartKind Kind, string NifPath, string? TriPath)
{
    /// <summary>The exact authored record whose EDID selects an existing baked child; null for legacy part plans.</summary>
    internal BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly.NpcHeadPartSource? HeadPart { get; init; }
}
