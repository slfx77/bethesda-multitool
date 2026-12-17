// SPDX-License-Identifier: 0BSD
namespace BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;

/// <summary>
///     One entry of a Fallout 4 or 76 race's subgraph table (SAKD, STKD, SGNM and SAPT, closed by SRAF): the behavior
///     graph and the animation folders, in search order, of an actor that carries every one of its actor keywords.
/// </summary>
/// <param name="ActorKeywords">The keywords the actor must carry (SAKD).</param>
/// <param name="TargetKeywords">The keywords the actor's target must carry (STKD).</param>
/// <param name="BehaviorGraph">The behavior graph, relative to the meshes folder (SGNM).</param>
/// <param name="AnimationFolders">The folders searched for a clip, first to last, relative to the meshes folder (SAPT).</param>
/// <param name="Role">0 for the body's own movement (MT); then weapons, furniture, linking and the Pip-Boy.</param>
/// <param name="FirstPerson">Whether the entry is for the first-person view.</param>
internal sealed record FalloutSubgraph(
    IReadOnlyList<uint> ActorKeywords,
    IReadOnlyList<uint> TargetKeywords,
    string? BehaviorGraph,
    IReadOnlyList<string> AnimationFolders,
    ushort Role,
    bool FirstPerson);
