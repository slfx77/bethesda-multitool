using System.Collections.ObjectModel;
using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;

namespace BethesdaMultitool.Core.Actors.Dialogue;

/// <summary>An owned full-actor scene and the exact source-generation speech destinations within it.</summary>
internal sealed class ActorSpeechScenePreparation
{
    private ActorSpeechScenePreparation(BethesdaViewerScene scene, ActorSpeechRig rig, long sourceGeneration,
        Dictionary<int, ActorSpeechGeometryBinding> bindings, IReadOnlyList<string> issues)
    {
        Scene = scene;
        Rig = rig;
        SourceGeneration = sourceGeneration;
        Bindings = new ReadOnlyDictionary<int, ActorSpeechGeometryBinding>(bindings);
        Issues = Array.AsReadOnly(issues.ToArray());
        UnsupportedFacialChannels = Array.AsReadOnly(Enumerable.Range(0, ActorSpeechRig.FacialChannelCount)
            .Where(channel => !bindings.Values.Any(binding => rig.GetCarriers(channel).Contains(binding.Kind)))
            .ToArray());
    }

    internal BethesdaViewerScene Scene { get; }
    internal ActorSpeechRig Rig { get; }
    internal long SourceGeneration { get; }
    internal IReadOnlyDictionary<int, ActorSpeechGeometryBinding> Bindings { get; }
    internal IReadOnlyList<string> Issues { get; }
    internal IReadOnlyList<int> UnsupportedFacialChannels { get; }

    /// <summary>Uses stable final mesh indices and exact source/shape/topology/rest proof, never mesh display names.</summary>
    internal static ActorSpeechScenePreparation Create(BethesdaViewerScene scene, ActorSpeechRig rig,
        long sourceGeneration, IReadOnlyList<ActorSpeechSceneSource> sources, ActorSpeechSceneCapture capture,
        IReadOnlyList<string> sourceIssues, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var bindings = new Dictionary<int, ActorSpeechGeometryBinding>();
        var issues = new List<string>(sourceIssues);
        foreach (var source in sources)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var part = rig.Parts.Single(candidate => candidate.Kind == source.Source.Kind);
            if (part.Status != ActorSpeechPartStatus.Bound)
            {
                issues.Add($"{part.Kind}: {part.Reason}");
                continue;
            }
            var candidates = new List<(int Index, ActorSpeechGeometryBinding Binding)>();
            string? rejection = null;
            for (var index = 0; index < scene.MeshParts.Count; index++)
            {
                var destination = scene.MeshParts[index];
                var mesh = destination.Submesh;
                if (!SamePath(mesh.SourceNifPath, source.MeshPath) || mesh.SourceBlockIndex < 0)
                {
                    continue;
                }
                var rest = Positions(mesh.Positions);
                var triangles = mesh.Triangles.Select(value => (int)value).ToArray();
                try
                {
                    ActorSpeechGeometryBinding binding;
                    if (destination.Skin is null)
                    {
                        var captured = capture.Parts.Where(candidate => SamePath(candidate.Path, source.MeshPath) &&
                            candidate.ShapeBlockIndex == mesh.SourceBlockIndex &&
                            candidate.MatchesDestination(rest, triangles)).ToArray();
                        if (captured.Length != 1)
                        {
                            throw new InvalidDataException("Rigid destination has no unique captured assembly.");
                        }
                        binding = ActorSpeechGeometryBinding.CreateCapturedRigid(rig, sourceGeneration, source.Source,
                            captured[0], rest, triangles, cancellationToken);
                    }
                    else
                    {
                        // Legacy extraction retains the original geometry vertex domain. The validator proves its
                        // complete oriented topology and every shaped rest coordinate before accepting this map.
                        var map = Enumerable.Range(0, rest.Length).ToArray();
                        binding = ActorSpeechGeometryBinding.Create(rig, sourceGeneration, part.Kind,
                            source.Source.NifArray, source.Source.NifLocator, mesh.SourceBlockIndex,
                            rest, triangles, map, cancellationToken);
                    }
                    candidates.Add((index, binding));
                }
                catch (InvalidDataException exception)
                {
                    rejection ??= exception.Message;
                }
            }
            if (candidates.Count != 1 || bindings.ContainsKey(candidates[0].Index))
            {
                issues.Add($"{part.Kind}: destination is absent or ambiguous; {rejection ?? "no unique original shape"}");
                continue;
            }
            bindings.Add(candidates[0].Index, candidates[0].Binding);
        }
        if (!bindings.Values.Any(binding => binding.Kind == ActorSpeechPartKind.Head))
        {
            throw new NotSupportedException("The full actor has no exact bound head speech destination: " +
                                            string.Join("; ", issues));
        }
        var missingCarriers = Enumerable.Range(0, ActorSpeechRig.FacialChannelCount)
            .Where(channel => !bindings.Values.Any(binding => rig.GetCarriers(channel).Contains(binding.Kind)))
            .ToArray();
        if (missingCarriers.Length > 0)
        {
            issues.Add("No attached destination carries facial channels " + string.Join(", ", missingCarriers) + ".");
        }
        scene.SourceNotes.AddRange(issues.Select(issue => "Speech preparation: " + issue));
        scene.SourceNotes.Add(rig.UsesBakedNeutral
            ? "Original Skyrim baked neutral is preserved; other HDPT targets, head-transform tracks 30-32 and native speech clock remain gated."
            : "Speech head-transform tracks 30-32 are retained but not applied; FaceGen coefficient basis is unverified.");
        cancellationToken.ThrowIfCancellationRequested();
        return new ActorSpeechScenePreparation(scene, rig, sourceGeneration, bindings, issues);
    }

    internal static Vector3[] Positions(ReadOnlySpan<float> positions)
    {
        if (positions.Length % 3 != 0)
        {
            throw new InvalidDataException("Actor mesh positions are not complete XYZ vertices.");
        }
        var result = new Vector3[positions.Length / 3];
        for (var vertex = 0; vertex < result.Length; vertex++)
        {
            result[vertex] = new Vector3(positions[vertex * 3], positions[vertex * 3 + 1], positions[vertex * 3 + 2]);
        }
        return result;
    }

    internal static bool SamePath(string? first, string second) => first is not null &&
        string.Equals(first.Replace('/', '\\'), second.Replace('/', '\\'), StringComparison.OrdinalIgnoreCase);
}

/// <summary>The original resolved bytes for one explicitly planned appearance part.</summary>
internal sealed record ActorSpeechSceneSource(string MeshPath, ActorSpeechPartSource Source, string? TriPath = null);
