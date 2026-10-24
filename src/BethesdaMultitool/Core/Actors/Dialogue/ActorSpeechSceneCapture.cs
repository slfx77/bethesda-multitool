using System.Numerics;
using System.Security.Cryptography;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Geometry;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Inspection;

namespace BethesdaMultitool.Core.Actors.Dialogue;

/// <summary>Captures the actual rigid face-part assembly before its owned mesh is copied into the full actor.</summary>
/// <remarks>No transform is fitted from coordinates. Initial skin/graph transforms come from the same original NIF
/// and extractor policy; subsequent matrices are reported by the actual attachment operations.</remarks>
internal sealed class ActorSpeechSceneCapture
{
    private readonly List<ActorSpeechRigidProjection> _parts = [];

    internal IReadOnlyList<ActorSpeechRigidProjection> Parts => _parts;

    internal void CaptureRigid(string path, byte[] bytes, NifInfo nif, NifRenderableModel model,
        IReadOnlyList<Matrix4x4> appliedTransforms)
    {
        var children = new Dictionary<int, List<int>>();
        var geometry = new Dictionary<int, int>();
        var properties = new Dictionary<int, List<int>>();
        var skins = new Dictionary<int, int>();
        NifSceneGraphWalker.ClassifyBlocks(bytes, nif, children, geometry, properties, skins);
        var world = new Dictionary<int, Matrix4x4>();
        NifSceneGraphWalker.ComputeWorldTransforms(bytes, nif, children, world);
        var skinning = NifSkinningExtractor.BuildShapeSkinningData(bytes, nif, skins, geometry, world);
        var hash = Convert.ToHexString(SHA256.HashData(bytes));
        foreach (var submesh in model.Submeshes)
        {
            var shape = submesh.SourceBlockIndex;
            if (!geometry.TryGetValue(shape, out var dataBlock))
            {
                continue;
            }

            skinning.TryGetValue(shape, out var skin);
            _parts.Add(new ActorSpeechRigidProjection(path, hash, shape, dataBlock, submesh.Positions,
                submesh.Triangles.Select(value => (int)value).ToArray(), world.GetValueOrDefault(shape, Matrix4x4.Identity),
                skin.PerVertexInfluences, skin.BoneSkinMatrices, appliedTransforms));
        }
    }
}

/// <summary>One source-identified rigid destination and its authored extraction/attachment deformation path.</summary>
internal sealed class ActorSpeechRigidProjection
{
    private readonly float[] _neutral;
    private readonly int[] _triangles;
    private readonly Matrix4x4 _initialTransform;
    private readonly (int BoneIdx, float Weight)[][]? _influences;
    private readonly Matrix4x4[]? _skinMatrices;
    private readonly Matrix4x4[] _attachments;

    internal ActorSpeechRigidProjection(string path, string nifHash, int shape, int dataBlock,
        float[] neutral, int[] triangles, Matrix4x4 initialTransform,
        (int BoneIdx, float Weight)[][]? influences, Matrix4x4[]? skinMatrices,
        IReadOnlyList<Matrix4x4> attachments)
    {
        Path = path;
        NifHash = nifHash;
        ShapeBlockIndex = shape;
        DataBlockIndex = dataBlock;
        _neutral = (float[])neutral.Clone();
        _triangles = (int[])triangles.Clone();
        _initialTransform = initialTransform;
        _influences = influences?.Select(row => ((int BoneIdx, float Weight)[])row.Clone()).ToArray();
        _skinMatrices = skinMatrices is null ? null : (Matrix4x4[])skinMatrices.Clone();
        _attachments = attachments.ToArray();
    }

    internal string Path { get; }
    internal string NifHash { get; }
    internal int ShapeBlockIndex { get; }
    internal int DataBlockIndex { get; }

    internal bool MatchesDestination(ReadOnlySpan<Vector3> positions, ReadOnlySpan<int> triangles)
    {
        if (positions.Length * 3 != _neutral.Length || !triangles.SequenceEqual(_triangles))
        {
            return false;
        }
        for (var vertex = 0; vertex < positions.Length; vertex++)
        {
            if (positions[vertex] != new Vector3(_neutral[vertex * 3], _neutral[vertex * 3 + 1], _neutral[vertex * 3 + 2]))
            {
                return false;
            }
        }
        return true;
    }

    /// <summary>Projects only expression displacement, retaining the exact assembled neutral including EGM rounding
    /// and compatibility inset. A neutral sample is bit-identical to that assembly, never a transform round trip.</summary>
    internal Vector3[] GetPose(ReadOnlySpan<Vector3> pose, ReadOnlySpan<Vector3> rest,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (pose.Length != rest.Length || pose.Length * 3 != _neutral.Length)
        {
            throw new InvalidDataException("Captured face-part vertex domain changed.");
        }
        var projectedPose = Project(pose, cancellationToken);
        var projectedRest = Project(rest, cancellationToken);
        var result = new Vector3[pose.Length];
        for (var vertex = 0; vertex < result.Length; vertex++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var offset = vertex * 3;
            var position = new Vector3(_neutral[offset], _neutral[offset + 1], _neutral[offset + 2]) +
                           new Vector3(projectedPose[offset] - projectedRest[offset],
                               projectedPose[offset + 1] - projectedRest[offset + 1],
                               projectedPose[offset + 2] - projectedRest[offset + 2]);
            if (!float.IsFinite(position.X) || !float.IsFinite(position.Y) || !float.IsFinite(position.Z))
            {
                throw new InvalidDataException("Captured face-part projection is not finite.");
            }
            result[vertex] = position;
        }
        return result;
    }

    private float[] Project(ReadOnlySpan<Vector3> positions, CancellationToken cancellationToken)
    {
        var flat = new float[checked(positions.Length * 3)];
        for (var vertex = 0; vertex < positions.Length; vertex++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            flat[vertex * 3] = positions[vertex].X;
            flat[vertex * 3 + 1] = positions[vertex].Y;
            flat[vertex * 3 + 2] = positions[vertex].Z;
        }
        var result = _influences is not null && _skinMatrices is not null
            ? NifSkinningExtractor.ApplySkinningPositions(flat, _influences, _skinMatrices)
            : NifGeometryTransformUtils.TransformPositions(flat, _initialTransform);
        foreach (var attachment in _attachments)
        {
            cancellationToken.ThrowIfCancellationRequested();
            result = NifGeometryTransformUtils.TransformPositions(result, attachment);
        }
        cancellationToken.ThrowIfCancellationRequested();
        return result;
    }
}
