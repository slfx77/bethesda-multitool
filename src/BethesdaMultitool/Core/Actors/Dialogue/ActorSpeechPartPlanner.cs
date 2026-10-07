using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Appearance;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;

namespace BethesdaMultitool.Core.Actors.Dialogue;

/// <summary>Reads an actor's face parts the way its composition does, for a speech rig.</summary>
/// <remarks>
///     <para>
///         NpcCompositionPlanner.BuildHeadPlan places the base head, then the race face parts ear, mouth, lower teeth,
///         upper teeth and tongue, then the left and right eyes, each taken from the same <see cref="NpcAppearance" />
///         properties, the face parts and eyes skipped when blank. This reader follows that selection and order without
///         changing the planner (ActorSpeechPartPlannerTests runs the planner itself as the control); a blank head path
///         names no mesh here. It keeps the ear, hair and head-part meshes visible as
///         <see cref="ActorSpeechPartPlan.OtherHeadMeshes" /> because the checked speech table
///         (Shared docs/m5-lip-clock-binding.md:102-110) binds none of them.
///     </para>
///     <para>
///         The head's TRI is exactly the composition's: <see cref="NpcAppearance.BaseHeadTriPath" />, which
///         NpcHeadMorphTargetLoader takes as given and without which it loads no head morph target. That path is set by
///         NpcAppearanceFactory, whose rule is <see cref="NpcAppearancePathDeriver.DeriveHeadTriPath" /> (the .tri beside
///         the head's .nif) whenever it names a head mesh; an appearance that carries no head TRI is planned with none
///         rather than a guessed one. The composition loads no TRI for the other parts, so each of those takes the
///         factory's rule applied to its own mesh, the .tri beside its .nif, which is where every shipped Fallout 3/New
///         Vegas human part keeps its TRI. Whether a file exists is the loader's question, not this reader's.
///     </para>
/// </remarks>
internal static class ActorSpeechPartPlanner
{
    /// <summary>Lists the speech parts an appearance names, in the composition planner's order.</summary>
    /// <param name="appearance">The resolved appearance the composition planner also reads.</param>
    /// <returns>The part requests, the absent kinds and the other head meshes.</returns>
    /// <exception cref="ArgumentNullException">The appearance is null.</exception>
    internal static ActorSpeechPartPlan Plan(NpcAppearance appearance)
    {
        ArgumentNullException.ThrowIfNull(appearance);
        (ActorSpeechPartKind Kind, string? Nif)[] parts =
        [
            (ActorSpeechPartKind.Head, appearance.BaseHeadNifPath),
            (ActorSpeechPartKind.Mouth, appearance.MouthNifPath),
            (ActorSpeechPartKind.TeethLower, appearance.LowerTeethNifPath),
            (ActorSpeechPartKind.TeethUpper, appearance.UpperTeethNifPath),
            (ActorSpeechPartKind.Tongue, appearance.TongueNifPath),
            (ActorSpeechPartKind.EyeLeft, appearance.LeftEyeNifPath),
            (ActorSpeechPartKind.EyeRight, appearance.RightEyeNifPath)
        ];
        var requests = new List<ActorSpeechPartRequest>();
        var absent = new List<ActorSpeechPartKind>();
        foreach (var (kind, nif) in parts)
        {
            if (string.IsNullOrWhiteSpace(nif))
            {
                absent.Add(kind);
                continue;
            }

            var triPath = kind == ActorSpeechPartKind.Head
                ? CompositionHeadTriPath(appearance)
                : NpcAppearancePathDeriver.DeriveHeadTriPath(nif);
            requests.Add(new ActorSpeechPartRequest(kind, nif, triPath));
        }

        var others = new List<string>();
        if (!string.IsNullOrWhiteSpace(appearance.EarNifPath))
        {
            others.Add(appearance.EarNifPath);
        }

        if (!string.IsNullOrWhiteSpace(appearance.HairNifPath))
        {
            others.Add(appearance.HairNifPath);
        }

        foreach (var path in appearance.HeadPartNifPaths ?? [])
        {
            if (!string.IsNullOrWhiteSpace(path))
            {
                others.Add(path);
            }
        }

        return new ActorSpeechPartPlan(requests.ToArray(), absent.ToArray(), others.ToArray());
    }

    /// <summary>The composition's own head TRI: the appearance's BaseHeadTriPath as given, or null when it names none.</summary>
    private static string? CompositionHeadTriPath(NpcAppearance appearance) =>
        string.IsNullOrWhiteSpace(appearance.BaseHeadTriPath) ? null : appearance.BaseHeadTriPath;
}
