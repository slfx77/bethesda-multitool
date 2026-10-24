using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Appearance;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;
using BethesdaMultitool.Core.Games;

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
        if (appearance.Game == BethesdaGame.Skyrim)
        {
            return PlanOriginalSkyrim(appearance);
        }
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

    /// <summary>Retains authored expression HDPTs in source order. The loader still proves which exact EDID children
    /// exist in the selected baked NIF; a retained RACE default is not promoted to an active carrier here.</summary>
    private static ActorSpeechPartPlan PlanOriginalSkyrim(NpcAppearance appearance)
    {
        if (string.IsNullOrWhiteSpace(appearance.FaceGenNifPath) || appearance.BaseHeadPartFormId is not { } faceId)
        {
            throw new NotSupportedException("Original Skyrim speech binding requires the selected baked NPC NIF and Face HDPT identity.");
        }
        var faces = appearance.HeadParts.Where(part => part.FormId == faceId).ToArray();
        if (faces.Length != 1 || faces[0].Definition.PartType != SkyrimHeadPartType.Face ||
            faces[0].Definition.HasMalformedMorphReferences || !HasExactOwner(faces[0], faceId))
        {
            throw new NotSupportedException("Original Skyrim speech binding requires one well-formed selected Face HDPT.");
        }
        var expressions = faces[0].Definition.Morphs.Where(morph => morph.Type == 1).ToArray();
        var tri = expressions.Length == 1 ? NpcAppearancePathDeriver.AsMeshPath(expressions[0].Path) : null;
        if (string.IsNullOrWhiteSpace(tri))
        {
            throw new NotSupportedException("Original Skyrim Face HDPT requires one authored expression TRI; no filename is substituted.");
        }
        var requests = new List<ActorSpeechPartRequest>();
        var others = new List<string>();
        foreach (var part in appearance.HeadParts)
        {
            var expressionsForPart = part.Definition.Morphs.Where(morph => morph.Type == 1).ToArray();
            if (part.FormId != faceId && expressionsForPart.Length == 0 && !part.Definition.HasMalformedMorphReferences)
            {
                if (part.MeshPath is { } path) others.Add(path);
                continue;
            }
            requests.Add(new ActorSpeechPartRequest(part.FormId == faceId ? ActorSpeechPartKind.Head
                    : ActorSpeechPartKind.AuthoredHeadPart, appearance.FaceGenNifPath,
                expressionsForPart.Length == 1 ? NpcAppearancePathDeriver.AsMeshPath(expressionsForPart[0].Path) : null)
                { HeadPart = part });
        }
        return new ActorSpeechPartPlan(requests.ToArray(), [], others.ToArray());
    }

    /// <summary>Completes the actual baked-child lookup before an expression payload is opened.
    /// A default without a matching child remains inactive; every declared active source must be exact.</summary>
    internal static (int Shape, int Data)? ResolveBakedCarrier(ActorSpeechPartRequest request, byte[] baked,
        CancellationToken cancellationToken = default, NifInfo? parsedNif = null)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var part = request.HeadPart ?? throw new NotSupportedException("The expression carrier has no selected HDPT owner.");
        if (part.Definition.HasNonAsciiEditorId)
            throw new NotSupportedException("An expression HDPT EDID contains non-ASCII source bytes; no replacement name is used.");
        var geometry = ActorSpeechPartSource.FindBakedGeometry(baked, part.Definition.EditorId, cancellationToken, parsedNif);
        if (geometry is null && part.IsRaceDefaultOnly && request.Kind != ActorSpeechPartKind.Head) return null;
        if (geometry is null || !HasExactOwner(part, part.FormId) || part.Definition.HasMalformedMorphReferences ||
            request.TriPath is null || part.Definition.Morphs.Count(morph => morph.Type == 1) != 1)
            throw new NotSupportedException($"Declared expression HDPT {part.FormId:X8} lacks an exact owner, baked child or authored role-1 TRI.");
        return geometry;
    }

    /// <summary>Matches the resolver's actual identity namespace without inventing a standalone load order.</summary>
    internal static bool HasExactOwner(NpcHeadPartSource face, uint id)
    {
        var owner = face.Owner;
        if (owner.Signature != "HDPT" || string.IsNullOrWhiteSpace(owner.FilePath) ||
            string.IsNullOrWhiteSpace(owner.Plugin) || owner.RecordOffset is not >= 0)
        {
            return false;
        }
        return owner.Status switch
        {
            "Selected" => owner.LoadOrderFormId == id,
            "StoredBytes" or "MappedRecord" => owner.LoadOrderFormId is null && owner.FileLocalFormId == id,
            _ => false
        };
    }

    /// <summary>The composition's own head TRI: the appearance's BaseHeadTriPath as given, or null when it names none.</summary>
    private static string? CompositionHeadTriPath(NpcAppearance appearance) =>
        string.IsNullOrWhiteSpace(appearance.BaseHeadTriPath) ? null : appearance.BaseHeadTriPath;
}
