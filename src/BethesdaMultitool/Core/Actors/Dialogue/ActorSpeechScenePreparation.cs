using System.Collections.ObjectModel;
using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Media.Audio.Lip;
using BethesdaMultitool.Core.Media.Audio.Dialogue;

namespace BethesdaMultitool.Core.Actors.Dialogue;

/// <summary>An owned full-actor scene and the exact source-generation speech destinations within it.</summary>
internal sealed class ActorSpeechScenePreparation
{
    private ActorSpeechScenePreparation(BethesdaViewerScene scene, ActorSpeechRig rig, long sourceGeneration,
        Dictionary<int, ActorSpeechGeometryBinding> bindings, IReadOnlyList<string> issues,
        ActorSpeechHeadTarget? headTarget)
    {
        Scene = scene;
        Rig = rig;
        SourceGeneration = sourceGeneration;
        HeadTarget = headTarget;
        Bindings = new ReadOnlyDictionary<int, ActorSpeechGeometryBinding>(bindings);
        Issues = Array.AsReadOnly(issues.ToArray());
        UnsupportedFacialChannels = Array.AsReadOnly(Enumerable.Range(0, ActorSpeechRig.FacialChannelCount)
            .Where(channel => !CarriesCompleteChannel(channel)).ToArray());
    }

    internal BethesdaViewerScene Scene { get; }
    internal ActorSpeechRig Rig { get; }
    internal long SourceGeneration { get; }
    /// <summary>The exact authored head IK target, when the source-specific motion rules have been admitted.</summary>
    internal ActorSpeechHeadTarget? HeadTarget { get; }
    internal IReadOnlyDictionary<int, ActorSpeechGeometryBinding> Bindings { get; }
    internal IReadOnlyList<string> Issues { get; }
    internal IReadOnlyList<int> UnsupportedFacialChannels { get; }

    /// <summary>Uses stable final mesh indices and exact source/shape/topology/rest proof, never mesh display names.</summary>
    internal static ActorSpeechScenePreparation Create(BethesdaViewerScene scene, ActorSpeechRig rig,
        long sourceGeneration, IReadOnlyList<ActorSpeechSceneSource> sources, ActorSpeechSceneCapture capture,
        IReadOnlyList<string> sourceIssues, CancellationToken cancellationToken = default,
        ActorSpeechHeadTarget? headTarget = null)
    {
        cancellationToken.ThrowIfCancellationRequested();
        headTarget?.ValidateSource(scene, sourceGeneration, cancellationToken);
        var bindings = new Dictionary<int, ActorSpeechGeometryBinding>();
        var issues = new List<string>(sourceIssues);
        foreach (var source in sources)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var part = rig.Parts.Single(candidate => ReferenceEquals(candidate.Source, source.Source));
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
                        binding = ActorSpeechGeometryBinding.Create(rig, sourceGeneration, part,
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
            .Where(channel => rig.GetCarrierParts(channel).Count == 0 || rig.GetCarrierParts(channel)
                .Any(part => !bindings.Values.Any(binding => ReferenceEquals(binding.Part, part))))
            .ToArray();
        if (missingCarriers.Length > 0)
        {
            issues.Add("No attached destination carries facial channels " + string.Join(", ", missingCarriers) + ".");
        }
        scene.SourceNotes.AddRange(issues.Select(issue => "Speech preparation: " + issue));
        scene.SourceNotes.Add(rig.UsesBakedNeutral
            ? "Skyrim authored EDID carriers preserve the selected LE or SE baked neutral and exact expression TRI topology. Facial tracks apply differential morphs before the original skin binding. Head tracks use exact TRI names; absent head morphs have no effect. Unsupported or incomplete morph bindings still refuse playback. Selected INI overrides and head-bone motion are not reproduced."
            : headTarget is not null && scene.Game == BethesdaGame.Fallout3
                ? "FO3 PC 1.7.0.4 speech tracks 30-32 use the witnessed engine defaults 2.0 and the selected BPTD head IK target. Selected INI overrides are not reproduced. Preview replay cadence remains explicit; runtime gesture/gaze layers are not reproduced. FaceGen coefficient basis is unverified."
            : headTarget is not null
                ? "FNV PC 1.4 speech tracks 30-32 use the witnessed INI axis mapping and the selected BPTD head IK target. Playback retains either the engine defaults 2.0 or an explicitly selected settings snapshot; automatic INI precedence is not inferred. Preview replay cadence remains explicit; runtime gesture/gaze layers are not reproduced. FaceGen coefficient basis is unverified."
                : "Speech head-transform tracks 30-32 are retained but not applied; FaceGen coefficient basis is unverified.");
        cancellationToken.ThrowIfCancellationRequested();
        return new ActorSpeechScenePreparation(scene, rig, sourceGeneration, bindings, issues, headTarget);
    }

    /// <summary>Checks every decoded row, not just the first audible sample, before any Skyrim scene is attached.</summary>
    internal void ValidateOriginalSkyrimTimeline(LipTimeline timeline, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(timeline);
        cancellationToken.ThrowIfCancellationRequested();
        if (Scene.Game != BethesdaGame.Skyrim || !Rig.UsesBakedNeutral || timeline.Flags != 0x0D || timeline.FrameCount <= 0)
        {
            throw new NotSupportedException("Original Skyrim playback requires its complete supported source timeline and baked actor rig.");
        }
        if (Rig.Parts.Any(part => part.Status != ActorSpeechPartStatus.Bound ||
                !Bindings.Values.Any(binding => ReferenceEquals(binding.Part, part))))
        {
            throw new NotSupportedException("A declared active HDPT expression carrier has no exact attached destination.");
        }
        for (var row = 0; row < timeline.FrameCount; row++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            for (var channel = 0; channel < ActorSpeechRig.ChannelCount; channel++)
            {
                var weight = timeline.GetValue(row, channel);
                if (!float.IsFinite(weight)) throw new InvalidDataException("The source timeline has a nonfinite weight.");
                if (weight == 0f) continue;
                // LE has no vanilla HeadPitch/Roll/Yaw TRI morphs. Missing names are native no-ops, but a
                // modded match must satisfy the same exact, complete carrier proof as every other morph.
                if (channel >= ActorSpeechRig.FacialChannelCount &&
                    Rig.Parts.All(part => part.Channels[channel].Status == ActorSpeechChannelStatus.Missing)) continue;
                if (!CarriesCompleteChannel(channel))
                {
                    throw new NotSupportedException($"Original Skyrim timeline row {row} track {LipTimeline.Tracks[channel].Name} has no complete supported actor binding.");
                }
            }
        }
    }

    /// <summary>Joins a selected INFO response to this explicit speaker; matching a voice bucket alone is insufficient.</summary>
    internal static void ValidateOriginalSkyrimVoice(DialogueAudioCandidate candidate, DialogueAudioIdentity response,
        uint selectedSpeaker, uint? declaredSpeaker, string actorVoiceType)
    {
        ArgumentNullException.ThrowIfNull(candidate);
        ArgumentNullException.ThrowIfNull(response);
        if (!DialogueAudioPayload.IsFuz(candidate.Audio.Path) || string.IsNullOrWhiteSpace(response.Plugin) ||
            !string.Equals(candidate.Plugin, response.Plugin, StringComparison.OrdinalIgnoreCase) ||
            (candidate.OriginalInfoFormId & 0x00FFFFFF) != (response.OriginalInfoFormId & 0x00FFFFFF) ||
            candidate.ResponseNumber != response.ResponseNumber || declaredSpeaker is { } speaker && speaker != selectedSpeaker ||
            string.IsNullOrWhiteSpace(actorVoiceType) ||
            !string.Equals(candidate.VoiceType, actorVoiceType, StringComparison.OrdinalIgnoreCase))
        {
            throw new NotSupportedException("The selected FUZ response does not belong to the selected INFO/speaker voice identity.");
        }
    }

    private bool CarriesCompleteChannel(int channel) => Rig.GetCarrierParts(channel).Count > 0 &&
        Rig.Parts.All(part => part.Status == ActorSpeechPartStatus.Bound &&
            part.Channels[channel].Status is ActorSpeechChannelStatus.Mapped or ActorSpeechChannelStatus.Missing) &&
        Rig.GetCarrierParts(channel).All(part => Bindings.Values.Any(binding => ReferenceEquals(binding.Part, part)));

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
