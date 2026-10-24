using System.Numerics;
using System.Collections.ObjectModel;
using BethesdaMultitool.Core.Actors.Dialogue;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Export;
using BethesdaMultitool.Core.Formats.Nif.Rendering.FaceGen;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12.Viewer;

/// <summary>One source-bound speech attachment, sampled serially by the native renderer's existing frame path.</summary>
/// <remarks>The caller retains all source owners. A missing audio position permanently detaches this opening.</remarks>
internal sealed class BethesdaViewerSpeechPose12
{
    private readonly ActorSpeechPlayback _playback;
    private Func<TimeSpan?>? _audioPosition;
    private ActorSpeechFrame? _lastFrame;
    private TimeSpan? _lastPosition;

    internal BethesdaViewerSpeechPose12(DecodedBethesdaViewerScene12 scene, ActorSpeechPlayback playback,
        IReadOnlyDictionary<int, ActorSpeechGeometryBinding> bindings, Func<TimeSpan?> audioPosition)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(playback);
        ArgumentNullException.ThrowIfNull(bindings);
        ArgumentNullException.ThrowIfNull(audioPosition);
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
    }

    internal IReadOnlyDictionary<int, ActorSpeechGeometryBinding> Bindings { get; }
    internal bool IsAttached => _audioPosition is not null;
    internal TimeSpan AudioPosition { get; private set; }

    /// <summary>Uses only the original audio clock; repeated positions pause, backward positions replay the existing cursor.</summary>
    internal bool TrySample(out ActorSpeechFrame? frame)
    {
        frame = null;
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
        if (_lastPosition != AudioPosition)
        {
            _lastFrame = _playback.Sample(_playback.SourceGeneration, AudioPosition);
            _lastPosition = AudioPosition;
        }
        frame = _lastFrame;
        return true;
    }

    /// <summary>Resets retained speech history before releasing the borrowed clock provider.</summary>
    internal void Detach()
    {
        _audioPosition = null;
        _lastPosition = null;
        _lastFrame = null;
        _ = _playback.Reset(_playback.SourceGeneration);
    }
}

/// <summary>Reconstructs one exact destination's local N/T/B after speech, before any skin or rigid transform.</summary>
internal sealed class BethesdaViewerSpeechPartPose12
{
    private readonly ActorSpeechGeometryBinding _binding;
    private readonly GpuMeshUploader.GpuVertex[] _rest;
    private readonly RenderableSubmesh _geometry;
    private readonly GpuMeshUploader.GpuVertex[] _cachedLocal;
    private ActorSpeechFrame? _lastFrame;

    internal BethesdaViewerSpeechPartPose12(GpuMeshUploader.GpuVertex[] rest, ushort[] indices,
        ActorSpeechGeometryBinding binding)
    {
        _binding = binding;
        _rest = (GpuMeshUploader.GpuVertex[])rest.Clone();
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
            vertices[vertex].Bitangent = Vector3.Cross(normal, tangent) * value.W;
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
