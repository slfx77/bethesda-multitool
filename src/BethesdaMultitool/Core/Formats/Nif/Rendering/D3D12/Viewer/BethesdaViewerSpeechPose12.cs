using System.Numerics;
using System.Collections.ObjectModel;
using BethesdaMultitool.Core.Actors.Dialogue;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Export;
using BethesdaMultitool.Core.Formats.Nif.Rendering.FaceGen;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Core.Media.Audio.Lip;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12.Viewer;

/// <summary>One source-bound speech attachment, sampled serially by the native renderer's existing frame path.</summary>
/// <remarks>The caller retains all source owners. A missing audio position permanently detaches this opening.</remarks>
internal sealed class BethesdaViewerSpeechPose12
{
    private readonly ActorSpeechPlayback? _playback;
    private readonly DecodedBethesdaViewerScene12 _scene;
    private readonly int? _headNode;
    private readonly bool[] _headNodes;
    private Func<TimeSpan?>? _audioPosition;
    private ActorSpeechFrame? _lastFrame;
    private TimeSpan? _lastPosition;
    private readonly ActorSpeechTransportState? _transport;
    private bool _lastStopped;
    private readonly BethesdaViewerAnimationClockPolicy.Window idleWindow;
    internal BethesdaViewerAnimationClip? ResponseIdle { get; }
    internal bool UsesRestForIdle => ResponseIdle is not null && _transport?.SamplesResponseIdle != true;
    internal float BodyClock(float ordinaryClock)
    {
        if (ResponseIdle is not { } idle) return ordinaryClock;
        var seconds = (float)AudioPosition.TotalSeconds;
        return idle.Loops
            ? idleWindow.RawOriginSeconds + seconds
            : BethesdaViewerAnimationClockPolicy.GetSeekClock(idleWindow, seconds);
    }

    internal BethesdaViewerSpeechPose12(BethesdaViewerScene sourceScene, DecodedBethesdaViewerScene12 scene,
        ActorSpeechPlayback playback, IReadOnlyDictionary<int, ActorSpeechGeometryBinding> bindings,
        Func<TimeSpan?> audioPosition, ActorSpeechHeadTarget? headTarget = null,
        ActorSpeechTransportState? transport = null, BethesdaViewerAnimationClip? responseIdle = null)
    {
        ArgumentNullException.ThrowIfNull(sourceScene);
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(playback);
        ArgumentNullException.ThrowIfNull(bindings);
        ArgumentNullException.ThrowIfNull(audioPosition);
        _scene = scene;
        _headNodes = new bool[scene.Nodes.Count];
        if (headTarget is not null)
        {
            headTarget.ValidateSource(sourceScene, playback.SourceGeneration);
            if (playback.FnvHeadSettings is null ||
                (uint)headTarget.NodeIndex >= (uint)scene.Nodes.Count ||
                scene.Nodes.Count != sourceScene.Nodes.Count)
            {
                throw new InvalidDataException("Head speech requires the explicit matching PC profile and decoded skeleton.");
            }
            var node = scene.Nodes[headTarget.NodeIndex];
            if (node.Role != BethesdaViewerNodeRole.Skeleton || node.SourceBlockIndex != headTarget.SourceBlockIndex ||
                !string.Equals(node.LookupName, headTarget.NodeName, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidDataException("The decoded speech head lost its original skeleton identity.");
            }
            _headNode = headTarget.NodeIndex;
            for (var index = 0; index < scene.Nodes.Count; index++)
            {
                var parent = scene.Nodes[index].ParentIndex;
                if (parent is < 0 || parent >= index)
                {
                    throw new InvalidDataException("Head speech requires the existing parent-first skeleton.");
                }
                _headNodes[index] = index == _headNode || (parent is int p && _headNodes[p]);
            }
        }
        if (bindings.Count == 0)
        {
            throw new InvalidDataException("Speech playback has no proved native mesh destinations.");
        }
        var copy = new Dictionary<int, ActorSpeechGeometryBinding>();
        foreach (var (partIndex, binding) in bindings)
        {
            if ((uint)partIndex >= (uint)scene.MeshParts.Count || binding is null ||
                binding.SourceGeneration != playback.SourceGeneration)
            {
                throw new InvalidDataException("Speech destination does not belong to this scene/source generation.");
            }
            binding.ValidatePlayback(playback);
            var part = scene.MeshParts[partIndex].Submesh;
            binding.ValidateDestination(part.Vertices.Select(static vertex => vertex.Position).ToArray(),
                part.Indices.Select(static index => (int)index).ToArray());
            copy.Add(partIndex, binding);
        }
        _playback = playback;
        Bindings = new ReadOnlyDictionary<int, ActorSpeechGeometryBinding>(copy);
        _audioPosition = audioPosition;
        _transport = transport;
        ResponseIdle = responseIdle;
        if (responseIdle is not null) idleWindow = BethesdaViewerAnimationClockPolicy.Resolve(responseIdle);
    }

    /// <summary>A separately qualified body gesture shares the audio clock without creating facial destinations.</summary>
    internal BethesdaViewerSpeechPose12(DecodedBethesdaViewerScene12 scene, BethesdaViewerAnimationClip responseIdle,
        Func<TimeSpan?> audioPosition, ActorSpeechTransportState transport)
    {
        _scene = scene;
        _headNodes = new bool[scene.Nodes.Count];
        Bindings = new Dictionary<int, ActorSpeechGeometryBinding>();
        ResponseIdle = responseIdle;
        idleWindow = BethesdaViewerAnimationClockPolicy.Resolve(responseIdle);
        _audioPosition = audioPosition;
        _transport = transport;
    }

    internal IReadOnlyDictionary<int, ActorSpeechGeometryBinding> Bindings { get; }
    internal bool IsAttached => _audioPosition is not null;
    internal TimeSpan AudioPosition { get; private set; }

    /// <summary>Marks the target and its descendants without changing unrelated body-clip admission.</summary>
    internal void IncludeHeadNodes(Span<bool> affectedNodes)
    {
        if (affectedNodes.Length != _headNodes.Length)
        {
            throw new ArgumentException("Head and body node domains differ.", nameof(affectedNodes));
        }
        for (var index = 0; index < _headNodes.Length; index++)
        {
            affectedNodes[index] |= _headNodes[index];
        }
    }

    /// <summary>Identifies every rigid attachment or skin that consumes the modified head hierarchy.</summary>
    internal bool AffectsHeadPart(DecodedBethesdaViewerMeshPart12 part) => part.Skin is { } skin
        ? skin.JointNodeIndices.Any(index => (uint)index < (uint)_headNodes.Length && _headNodes[index])
        : _headNodes[part.NodeIndex ?? BethesdaViewerScene.RootNodeIndex];

    /// <summary>
    /// Restores the complete pre-speech body pose on every frame, including a scene with no clip, then applies
    /// the optional head offset. Facial vertices subsequently follow the existing morph, skin and stitch path.
    /// </summary>
    internal static void PrepareNodeWorlds(DecodedBethesdaViewerScene12 scene,
        BethesdaViewerAnimationPoseEvaluator? evaluator, BethesdaViewerSpeechPose12? speech, float clockSeconds,
        Span<Matrix4x4> nodeWorlds, Span<bool> visibility, ActorSpeechFrame? frame)
    {
        ArgumentNullException.ThrowIfNull(scene);
        if (nodeWorlds.Length != scene.Nodes.Count || visibility.Length != scene.Nodes.Count ||
            (speech is not null && !ReferenceEquals(scene, speech._scene)))
        {
            throw new InvalidDataException("Speech node preparation requires the exact decoded scene domain.");
        }
        for (var index = 0; index < scene.Nodes.Count; index++)
        {
            nodeWorlds[index] = scene.Nodes[index].WorldTransform;
        }
        visibility.Fill(true);
        if (speech?.UsesRestForIdle != true)
        {
            evaluator?.EvaluateNodeWorlds(clockSeconds, nodeWorlds);
            evaluator?.EvaluateNodeVisibility(clockSeconds, visibility);
        }
        if (speech is { IsAttached: true } && frame is not null)
        {
            speech.ApplyHeadPose(nodeWorlds, frame);
        }
    }

    private void ApplyHeadPose(Span<Matrix4x4> nodeWorlds, ActorSpeechFrame frame)
    {
        if (_headNode is not int head || _playback is null)
        {
            return;
        }
        if (frame.SourceGeneration != _playback.SourceGeneration || !ReferenceEquals(frame.Rig, _playback.Rig))
        {
            throw new InvalidOperationException("Head speech sample belongs to another source or rig.");
        }
        if (FnvPcSpeechHeadMotion.CreateOffset(frame.Weights.Span) == Quaternion.Identity)
        {
            return; // Neutral/reset keeps the complete original matrix without a decomposition round trip.
        }
        var bodyHead = nodeWorlds[head];
        if (!IsFinite(bodyHead) || !Matrix4x4.Decompose(bodyHead, out var scale, out var rotation, out var translation) ||
            !Matrix4x4.Invert(bodyHead, out var inverseHead))
        {
            throw new InvalidDataException("Head speech requires an invertible posed scale/rotation/translation matrix.");
        }
        var posedHead = Matrix4x4.CreateScale(scale) * Matrix4x4.CreateFromQuaternion(
            FnvPcSpeechHeadMotion.ComposeModelRotation(rotation, frame.Weights.Span));
        posedHead.Translation = translation;
        var delta = inverseHead * posedHead;
        for (var index = head; index < nodeWorlds.Length; index++)
        {
            if (!_headNodes[index])
            {
                continue;
            }
            // Row-vector worlds: preserve each descendant's current body-pose transform relative to the head.
            var value = index == head ? posedHead : nodeWorlds[index] * delta;
            if (!IsFinite(value))
            {
                throw new InvalidDataException("Head speech produced a non-finite descendant transform.");
            }
            nodeWorlds[index] = value;
        }
    }

    private static bool IsFinite(Matrix4x4 value) =>
        float.IsFinite(value.M11) && float.IsFinite(value.M12) && float.IsFinite(value.M13) && float.IsFinite(value.M14) &&
        float.IsFinite(value.M21) && float.IsFinite(value.M22) && float.IsFinite(value.M23) && float.IsFinite(value.M24) &&
        float.IsFinite(value.M31) && float.IsFinite(value.M32) && float.IsFinite(value.M33) && float.IsFinite(value.M34) &&
        float.IsFinite(value.M41) && float.IsFinite(value.M42) && float.IsFinite(value.M43) && float.IsFinite(value.M44);

    /// <summary>Uses only the original audio clock; repeated positions pause, backward positions replay the existing cursor.</summary>
    internal bool TrySample(out ActorSpeechFrame? frame)
    {
        frame = null;
        if (_transport?.IsRetired == true)
        {
            Detach();
            return false;
        }
        if (_audioPosition is not { } provider)
        {
            return false;
        }
        var position = provider();
        if (position is null)
        {
            Detach();
            return false;
        }
        AudioPosition = position.Value;
        if (_playback is null) return true;
        var stopped = _transport?.IsStopped == true;
        if (_lastFrame is null || _lastStopped != stopped || (!stopped && _lastPosition != AudioPosition))
        {
            _lastFrame = stopped
                ? _playback.Reset(_playback.SourceGeneration)
                : _playback.Sample(_playback.SourceGeneration, AudioPosition);
        }
        _lastPosition = AudioPosition;
        _lastStopped = stopped;
        frame = _lastFrame;
        return true;
    }

    /// <summary>Resets retained speech history before releasing the borrowed clock provider.</summary>
    internal void Detach()
    {
        _audioPosition = null;
        _lastPosition = null;
        _lastFrame = null;
        if (_playback is not null) _ = _playback.Reset(_playback.SourceGeneration);
    }
}

/// <summary>Reconstructs one exact destination's local N/T/B after speech, before any skin or rigid transform.</summary>
internal sealed class BethesdaViewerSpeechPartPose12
{
    private readonly ActorSpeechGeometryBinding _binding;
    private readonly GpuMeshUploader.GpuVertex[] _rest;
    private readonly RenderableSubmesh _geometry;
    private readonly GpuMeshUploader.GpuVertex[] _cachedLocal;
    private readonly bool _isEye;
    private ActorSpeechFrame? _lastFrame;

    /// <summary>Copies the resting mesh that every frame starts from.</summary>
    /// <param name="rest">The vertices of the silent face.</param>
    /// <param name="indices">Its triangles.</param>
    /// <param name="binding">The speech shapes of the mesh.</param>
    /// <param name="isEye">A Skyrim eye, whose third axis is the direction from the eyeball and stays.</param>
    internal BethesdaViewerSpeechPartPose12(DecodedVertices12 rest, ushort[] indices,
        ActorSpeechGeometryBinding binding, bool isEye = false)
    {
        _binding = binding;
        _isEye = isEye;
        _rest = rest.ToArray();
        _cachedLocal = new GpuMeshUploader.GpuVertex[rest.Length];
        var positions = new float[checked(rest.Length * 3)];
        var normals = new float[positions.Length];
        var uvs = new float[checked(rest.Length * 2)];
        for (var vertex = 0; vertex < rest.Length; vertex++)
        {
            uvs[vertex * 2] = rest[vertex].TexCoord.X;
            uvs[vertex * 2 + 1] = rest[vertex].TexCoord.Y;
        }
        _geometry = new RenderableSubmesh
        {
            Positions = positions, Normals = normals, UVs = uvs, Triangles = (ushort[])indices.Clone()
        };
    }

    /// <summary>Changes only P/N/T/B; source UVs, colors, indices and material semantics stay on the existing vertex stream.</summary>
    internal void Apply(ActorSpeechFrame frame, Span<GpuMeshUploader.GpuVertex> vertices)
    {
        if (vertices.Length != _rest.Length)
        {
            throw new InvalidDataException("Speech vertex domain changed after native preparation.");
        }
        if (ReferenceEquals(frame, _lastFrame))
        {
            _cachedLocal.AsSpan().CopyTo(vertices);
            return;
        }
        var positions = _binding.GetPose(frame);
        if (positions.Length != vertices.Length)
        {
            throw new InvalidDataException("Speech frame has a different destination domain.");
        }
        var changed = false;
        for (var vertex = 0; vertex < positions.Length; vertex++)
        {
            changed |= positions[vertex] != _rest[vertex].Position;
            Write(_geometry.Positions, vertex, positions[vertex]);
            Write(_geometry.Normals!, vertex, _rest[vertex].Normal);
        }
        if (!changed)
        {
            _rest.AsSpan().CopyTo(vertices);
            Cache(frame, vertices);
            return; // Exact neutral/rest reset preserves authored bump vectors without a normalization round trip.
        }
        FaceGenMeshMorpher.RecalculateNormals(_geometry);
        var tangents = NpcGlbTangentBuilder.BuildTangents(_geometry)
            ?? throw new InvalidDataException("Speech destination cannot rebuild its tangent frame.");
        for (var vertex = 0; vertex < vertices.Length; vertex++)
        {
            var normal = Read(_geometry.Normals!, vertex);
            var value = tangents[vertex];
            var tangent = new Vector3(value.X, value.Y, value.Z);
            vertices[vertex].Position = positions[vertex];
            vertices[vertex].Normal = normal;
            vertices[vertex].Tangent = tangent;
            vertices[vertex].Bitangent = _isEye
                ? _rest[vertex].Bitangent
                : -Vector3.Cross(normal, tangent) * value.W; // along V, against glTF's axis
        }
        Cache(frame, vertices);
    }

    private void Cache(ActorSpeechFrame frame, ReadOnlySpan<GpuMeshUploader.GpuVertex> vertices)
    {
        vertices.CopyTo(_cachedLocal);
        _lastFrame = frame;
    }

    private static void Write(float[] target, int vertex, Vector3 value)
    {
        var offset = vertex * 3;
        target[offset] = value.X;
        target[offset + 1] = value.Y;
        target[offset + 2] = value.Z;
    }

    private static Vector3 Read(float[] source, int vertex)
    {
        var offset = vertex * 3;
        return new Vector3(source[offset], source[offset + 1], source[offset + 2]);
    }
}
