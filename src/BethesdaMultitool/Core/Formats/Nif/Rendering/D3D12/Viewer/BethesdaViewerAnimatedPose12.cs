#if WINDOWS_GUI
using System.Numerics;
using BethesdaMultitool.Core.Actors.Dialogue;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Animation;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using Vortice.Direct3D12;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12.Viewer;

/// <summary>
///     Per-frame native-viewer pose streamer. Static material/index resources remain in the scene
///     mesh; only parts affected by the selected node clip (plus seam-connected parts) are rewritten
///     into the shared frame ring and exposed through <see cref="CachedSubmesh12.AnimatedVertexBufferView" />.
/// </summary>
internal sealed class BethesdaViewerAnimatedPose12
{
    private readonly BethesdaViewerAnimationPoseEvaluator? _evaluator;
    private readonly CachedNifMesh12 _mesh;
    private readonly Matrix4x4[] _nodeWorlds;
    private readonly uint[] _partByteOffsets;
    private readonly PartScratch[] _parts;
    private readonly uint _totalUploadBytes;
    private readonly GpuMeshUploader.GpuVertex[][] _verticesByPart;
    private readonly bool[] _supportedParts;
    private readonly DecodedBethesdaViewerScene12 _scene;

    internal BethesdaViewerAnimatedPose12(
        DecodedBethesdaViewerScene12 scene,
        CachedNifMesh12 mesh,
        BethesdaViewerAnimationClip? clip,
        BethesdaViewerSpeechPose12? speech = null)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(mesh);

        _scene = scene;
        _mesh = mesh;
        _nodeWorlds = scene.Nodes.Select(static node => node.WorldTransform).ToArray();
        _evaluator = clip is null ? null : new BethesdaViewerAnimationPoseEvaluator(
            scene.Nodes.Select(static node => node.LocalTransform).ToArray(),
            scene.Nodes.Select(static node => node.ParentIndex).ToArray(),
            clip);

        var affectedNodes = clip is null ? new bool[scene.Nodes.Count] : ResolveAffectedNodes(scene, clip);
        var affectedParts = ResolveAffectedParts(scene, affectedNodes);
        var morphsByPart = (clip?.GeometryMorphTracks ?? [])
            .ToDictionary(static track => track.MeshPartIndex, static track => track.Morph);
        foreach (var partIndex in morphsByPart.Keys) affectedParts[partIndex] = true;
        if (speech is not null)
        {
            foreach (var partIndex in speech.Bindings.Keys)
            {
                if (morphsByPart.ContainsKey(partIndex))
                {
                    throw new InvalidDataException("Speech and an authored geometry morph cannot both replace the same part.");
                }
                affectedParts[partIndex] = true;
            }
        }
        ExpandBoundaryClosure(scene, affectedParts);

        var cachedBySource = new CachedSubmesh12?[scene.MeshParts.Count];
        foreach (var cached in mesh.Submeshes)
        {
            var sourceIndex = cached.MaterializationSourceIndex;
            if ((uint)sourceIndex < (uint)cachedBySource.Length && cached.IndexCount > 0)
            {
                cachedBySource[sourceIndex] = cached;
            }
        }

        var parts = new List<PartScratch>();
        _verticesByPart = new GpuMeshUploader.GpuVertex[scene.MeshParts.Count][];
        _supportedParts = new bool[scene.MeshParts.Count];
        for (var partIndex = 0; partIndex < scene.MeshParts.Count; partIndex++)
        {
            var source = scene.MeshParts[partIndex];
            var cached = cachedBySource[partIndex];
            if (!affectedParts[partIndex] ||
                cached is null ||
                BethesdaViewerNativeSkyPolicy.IsDedicatedRawNifLayer(
                    scene.Purpose,
                    source.NativeSemantics.SkyType) ||
                source.Submesh.Vertices.Length == 0 ||
                source.Submesh.Indices.Length == 0)
            {
                // Dedicated raw sky copies its own camera-centred geometry and never consumes the
                // cached submesh VBV. Do not claim playback for a clip whose only affected geometry
                // is on that route. Water and other diverted geometry have no cached source entry.
                _verticesByPart[partIndex] = [];
                continue;
            }

            var scratch = new PartScratch(
                partIndex,
                source.NodeIndex,
                cached,
                source.Submesh.Vertices,
                source.Skin,
                source.NativeSemantics.TintColor,
                source.Submesh.StarfieldMaterialColor.IsVertexLerp || source.NativeSemantics.IsFaceGen ||
                source.Submesh.OriginalSkyrimSkin is not null,
                scene.Nodes.Count,
                morphsByPart.GetValueOrDefault(partIndex),
                source.Submesh.Indices,
                speech?.Bindings.GetValueOrDefault(partIndex),
                source.Submesh.OriginalSkyrimSkin?.ModelSpaceNormals == true);
            parts.Add(scratch);
            _verticesByPart[partIndex] = scratch.WorkingVertices;
            _supportedParts[partIndex] = true;
        }

        _parts = parts.ToArray();
        if (speech is not null && speech.Bindings.Keys.Any(part => !_supportedParts[part]))
        {
            throw new InvalidDataException("A speech destination has no supported dynamic native material route.");
        }
        _partByteOffsets = new uint[_parts.Length];
        var uploadBytes = 0u;
        for (var index = 0; index < _parts.Length; index++)
        {
            uploadBytes = AlignUp(uploadBytes, 16u);
            _partByteOffsets[index] = uploadBytes;
            uploadBytes = checked(uploadBytes + VertexByteCount(_parts[index]));
        }
        _totalUploadBytes = uploadBytes;
    }

    internal BethesdaViewerAnimationClip? Clip => _evaluator?.Clip;

    internal bool HasAnimatedGeometry => _parts.Length > 0;

    /// <summary>
    ///     Clears stale ring addresses, evaluates one pose, and publishes all affected VBVs only
    ///     after every ring allocation succeeds. A tight ring therefore falls back coherently to
    ///     the static pose instead of tearing seam-connected parts across two times.
    /// </summary>
    internal bool Update(
        int frameIndex,
        GpuRingBuffer12 ring,
        float clockSeconds,
        bool enabled,
        ActorSpeechFrame? speechFrame = null)
    {
        foreach (var cached in _mesh.Submeshes)
        {
            cached.AnimatedVertexBufferView = null;
        }

        if (!enabled || _parts.Length == 0)
        {
            return false;
        }

        _evaluator?.EvaluateNodeWorlds(clockSeconds, _nodeWorlds);
        foreach (var part in _parts)
        {
            part.Pose(_nodeWorlds, clockSeconds, speechFrame);
        }

        BethesdaViewerScenePoseMaterializer12.ApplyBoundaryStitchGroups(
            _scene,
            _verticesByPart,
            _supportedParts,
            warnings: null);

        // One batch reservation makes ring admission atomic. If it cannot fit, TryAllocate leaves
        // the bump pointer untouched so the static material passes keep their constant-buffer
        // budget; a series of successful part allocations followed by one failure would not.
        if (!ring.TryAllocate(
                frameIndex,
                _totalUploadBytes,
                out var upload,
                alignment: 16))
        {
            return false;
        }

        for (var index = 0; index < _parts.Length; index++)
        {
            var part = _parts[index];
            var byteOffset = _partByteOffsets[index];
            var byteCount = VertexByteCount(part);
            unsafe
            {
                var destination = new Span<GpuMeshUploader.GpuVertex>(
                    (void*)(upload.CpuPtr + checked((int)byteOffset)),
                    part.WorkingVertices.Length);
                part.WorkingVertices.AsSpan().CopyTo(destination);
            }

            part.CachedSubmesh.AnimatedVertexBufferView = new VertexBufferView
            {
                BufferLocation = upload.GpuAddress + byteOffset,
                SizeInBytes = byteCount,
                StrideInBytes = (uint)GpuMeshUploader.GpuVertexSize
            };
        }

        return true;
    }

    private static uint VertexByteCount(PartScratch part)
    {
        return checked((uint)(part.WorkingVertices.Length * GpuMeshUploader.GpuVertexSize));
    }

    private static uint AlignUp(uint value, uint alignment)
    {
        return checked(value + alignment - 1u) & ~(alignment - 1u);
    }

    private static bool[] ResolveAffectedNodes(
        DecodedBethesdaViewerScene12 scene,
        BethesdaViewerAnimationClip clip)
    {
        var affected = new bool[scene.Nodes.Count];
        foreach (var track in clip.NodeTracks)
        {
            if ((uint)track.NodeIndex < (uint)affected.Length)
            {
                affected[track.NodeIndex] = true;
            }
        }

        for (var nodeIndex = 0; nodeIndex < scene.Nodes.Count; nodeIndex++)
        {
            var parentIndex = scene.Nodes[nodeIndex].ParentIndex;
            if (parentIndex is int parent && (uint)parent < (uint)nodeIndex && affected[parent])
            {
                affected[nodeIndex] = true;
            }
        }

        return affected;
    }

    private static bool[] ResolveAffectedParts(
        DecodedBethesdaViewerScene12 scene,
        bool[] affectedNodes)
    {
        var affected = new bool[scene.MeshParts.Count];
        for (var partIndex = 0; partIndex < scene.MeshParts.Count; partIndex++)
        {
            var part = scene.MeshParts[partIndex];
            if (part.Skin is { } skin)
            {
                affected[partIndex] = skin.JointNodeIndices.Any(
                    nodeIndex => (uint)nodeIndex < (uint)affectedNodes.Length && affectedNodes[nodeIndex]);
            }
            else
            {
                var nodeIndex = part.NodeIndex ?? BethesdaViewerScene.RootNodeIndex;
                affected[partIndex] = (uint)nodeIndex < (uint)affectedNodes.Length &&
                                      affectedNodes[nodeIndex];
            }
        }

        return affected;
    }

    private static void ExpandBoundaryClosure(
        DecodedBethesdaViewerScene12 scene,
        bool[] affectedParts)
    {
        var changed = true;
        while (changed)
        {
            changed = false;
            foreach (var group in scene.BoundaryStitchGroups)
            {
                var touchesAnimation = group.Vertices.Any(address =>
                    (uint)address.MeshPartIndex < (uint)affectedParts.Length &&
                    affectedParts[address.MeshPartIndex]);
                if (!touchesAnimation)
                {
                    continue;
                }

                foreach (var address in group.Vertices)
                {
                    if ((uint)address.MeshPartIndex < (uint)affectedParts.Length &&
                        !affectedParts[address.MeshPartIndex])
                    {
                        affectedParts[address.MeshPartIndex] = true;
                        changed = true;
                    }
                }
            }
        }
    }

    private sealed class PartScratch
    {
        private readonly int? _nodeIndex;
        private readonly GpuMeshUploader.GpuVertex[] _sourceVertices;
        private readonly BethesdaViewerSkinPose12? _skin;
        private readonly NifGeometryMorphData? _morph;
        private readonly BethesdaViewerSpeechPartPose12? _speech;
        private readonly float[] _morphWeights;
        private readonly (float R, float G, float B)? _tint;
        private readonly bool _preserveRawVertexColor;
        private readonly bool _modelBasis;

        internal PartScratch(
            int meshPartIndex,
            int? nodeIndex,
            CachedSubmesh12 cachedSubmesh,
            GpuMeshUploader.GpuVertex[] sourceVertices,
            DecodedBethesdaViewerSkinBinding12? skin,
            (float R, float G, float B)? tint,
            bool preserveRawVertexColor,
            int nodeCount,
            NifGeometryMorphData? morph,
            ushort[] indices,
            ActorSpeechGeometryBinding? speech,
            bool modelBasis)
        {
            MeshPartIndex = meshPartIndex;
            _nodeIndex = nodeIndex;
            CachedSubmesh = cachedSubmesh;
            _sourceVertices = sourceVertices;
            _tint = tint;
            _preserveRawVertexColor = preserveRawVertexColor;
            _modelBasis = modelBasis;
            WorkingVertices = new GpuMeshUploader.GpuVertex[sourceVertices.Length];
            _skin = skin is null ? null : new BethesdaViewerSkinPose12(skin, sourceVertices, nodeCount);
            _morph = morph;
            _speech = speech is null ? null : new BethesdaViewerSpeechPartPose12(sourceVertices, indices, speech);
            _morphWeights = morph is null ? [] : new float[morph.Targets.Length];
            if (morph is not null && (skin is not null ||
                !BethesdaViewerGeometryMorphPolicy.MatchesBase(morph, sourceVertices)))
            {
                throw new InvalidDataException("Animated morph requires its admitted unskinned source vertex binding.");
            }
        }

        internal int MeshPartIndex { get; }

        internal CachedSubmesh12 CachedSubmesh { get; }

        internal GpuMeshUploader.GpuVertex[] WorkingVertices { get; }

        internal void Pose(ReadOnlySpan<Matrix4x4> nodeWorlds, float clockSeconds, ActorSpeechFrame? speechFrame)
        {
            _sourceVertices.AsSpan().CopyTo(WorkingVertices);
            if (_morph is not null)
            {
                BethesdaViewerGeometryMorphPolicy.Pose(_morph, clockSeconds, WorkingVertices, _morphWeights);
            }
            if (_speech is not null && speechFrame is not null)
            {
                _speech.Apply(speechFrame, WorkingVertices);
            }
            if (_modelBasis)
            {
                BethesdaViewerOriginalSkyrimSkin12.SetModelBasis(WorkingVertices);
            }
            if (_skin is not null)
            {
                _skin.Pose(nodeWorlds, WorkingVertices, _modelBasis);
            }
            else
            {
                var nodeIndex = _nodeIndex ?? BethesdaViewerScene.RootNodeIndex;
                if ((uint)nodeIndex >= (uint)nodeWorlds.Length)
                {
                    throw new InvalidDataException(
                        $"Animated mesh part {MeshPartIndex} addresses invalid node {nodeIndex}.");
                }

                BethesdaViewerScenePoseMaterializer12.TransformRigid(
                    WorkingVertices,
                    nodeWorlds[nodeIndex],
                    _modelBasis);
            }

            BethesdaViewerScenePoseMaterializer12.ApplyNativeTint(
                WorkingVertices,
                _tint,
                _preserveRawVertexColor);
            for (var vertexIndex = 0; vertexIndex < WorkingVertices.Length; vertexIndex++)
            {
                var vertex = WorkingVertices[vertexIndex];
                if (!IsFinite(vertex.Position) ||
                    !IsFinite(vertex.Normal) ||
                    !IsFinite(vertex.Tangent) ||
                    !IsFinite(vertex.Bitangent))
                {
                    throw new InvalidDataException(
                        $"Animated mesh part {MeshPartIndex}, vertex {vertexIndex} produced non-finite geometry.");
                }
            }
        }

        private static bool IsFinite(Vector3 value)
        {
            return float.IsFinite(value.X) && float.IsFinite(value.Y) && float.IsFinite(value.Z);
        }
    }


}
#endif
