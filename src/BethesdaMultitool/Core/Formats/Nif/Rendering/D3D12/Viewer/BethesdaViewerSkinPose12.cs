using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Skinning;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12.Viewer;

/// <summary>Dynamic skin scratch, preserving the game's blend rule and current pre-skin streams on every pose.</summary>
internal sealed class BethesdaViewerSkinPose12
{
    private readonly bool _usesLinearSkinning;
    private readonly float[] _localBitangents;
    private readonly float[] _localNormals;
    private readonly float[] _localPositions;
    private readonly float[] _localTangents;
    private readonly NifSkinningMath.DualQuaternion[] _dualQuaternions;
    private readonly (int BoneIdx, float Weight)[][] _influences;
    private readonly Matrix4x4[] _inverseBindMatrices;
    private readonly int[] _jointNodeIndices;
    private readonly float[] _posedBitangents;
    private readonly float[] _posedNormals;
    private readonly float[] _posedPositions;
    private readonly float[] _posedTangents;
    private readonly Matrix4x4[] _skinMatrices;

    internal BethesdaViewerSkinPose12(
        DecodedBethesdaViewerSkinBinding12 skin,
        DecodedVertices12 vertices,
        int nodeCount,
        BethesdaGame game)
    {
        _usesLinearSkinning = UsesLinearSkinning(game);
        if (skin.JointNodeIndices.Length == 0 ||
            skin.JointNodeIndices.Length != skin.InverseBindMatrices.Length)
        {
            throw new InvalidDataException("Animation skin has inconsistent joint/inverse-bind counts.");
        }

        if (skin.PerVertexInfluences.Length != vertices.Length)
        {
            throw new InvalidDataException("Animation skin influence count does not match its vertices.");
        }

        _jointNodeIndices = skin.JointNodeIndices;
        _inverseBindMatrices = skin.InverseBindMatrices;
        foreach (var nodeIndex in _jointNodeIndices)
        {
            if ((uint)nodeIndex >= (uint)nodeCount)
            {
                throw new InvalidDataException($"Animation skin addresses invalid joint node {nodeIndex}.");
            }
        }

        _influences = FilterInfluences(skin.PerVertexInfluences, _jointNodeIndices.Length);
        _skinMatrices = new Matrix4x4[_jointNodeIndices.Length];
        _dualQuaternions = new NifSkinningMath.DualQuaternion[_jointNodeIndices.Length];
        var streamLength = vertices.Length * 3;
        _localPositions = new float[streamLength];
        _localNormals = new float[streamLength];
        _localTangents = new float[streamLength];
        _localBitangents = new float[streamLength];
        _posedPositions = new float[streamLength];
        _posedNormals = new float[streamLength];
        _posedTangents = new float[streamLength];
        _posedBitangents = new float[streamLength];
    }

    internal void Pose(
        ReadOnlySpan<Matrix4x4> nodeWorlds,
        Span<GpuMeshUploader.GpuVertex> vertices,
        bool modelBasis = false)
    {
        if (vertices.Length * 3 != _localPositions.Length)
        {
            throw new InvalidDataException("Animated skin vertex domain changed after preparation.");
        }
        for (var vertexIndex = 0; vertexIndex < vertices.Length; vertexIndex++)
        {
            Write(_localPositions, vertexIndex, vertices[vertexIndex].Position);
            Write(_localNormals, vertexIndex, vertices[vertexIndex].Normal);
            Write(_localTangents, vertexIndex, vertices[vertexIndex].Tangent);
            Write(_localBitangents, vertexIndex, vertices[vertexIndex].Bitangent);
        }
        for (var jointIndex = 0; jointIndex < _jointNodeIndices.Length; jointIndex++)
        {
            _skinMatrices[jointIndex] =
                _inverseBindMatrices[jointIndex] * nodeWorlds[_jointNodeIndices[jointIndex]];
        }

        if (!_usesLinearSkinning && NifSkinningMath.AnalyzeDualQuaternionCompatibility(_skinMatrices).CanUse)
        {
            NifSkinningMath.BuildDualQuaternions(_skinMatrices, _dualQuaternions);
            NifSkinningMath.ApplySkinningPositionsDqs(
                _localPositions, _influences, _dualQuaternions, _posedPositions);
            NifSkinningMath.ApplySkinningNormalsDqs(
                _localNormals, _influences, _dualQuaternions, _posedNormals, normalizeResults: !modelBasis);
            NifSkinningMath.ApplySkinningNormalsDqs(
                _localTangents, _influences, _dualQuaternions, _posedTangents, normalizeResults: !modelBasis);
            NifSkinningMath.ApplySkinningNormalsDqs(
                _localBitangents, _influences, _dualQuaternions, _posedBitangents, normalizeResults: !modelBasis);
        }
        else
        {
            NifSkinningMath.ApplySkinningPositions(
                _localPositions, _influences, _skinMatrices, _posedPositions);
            NifSkinningMath.ApplySkinningNormals(
                _localNormals, _influences, _skinMatrices, _posedNormals, normalizeResults: !modelBasis);
            NifSkinningMath.ApplySkinningNormals(
                _localTangents, _influences, _skinMatrices, _posedTangents, normalizeResults: !modelBasis);
            NifSkinningMath.ApplySkinningNormals(
                _localBitangents, _influences, _skinMatrices, _posedBitangents, normalizeResults: !modelBasis);
        }

        for (var vertexIndex = 0; vertexIndex < vertices.Length; vertexIndex++)
        {
            var position = Read(_posedPositions, vertexIndex);
            var normal = Read(_posedNormals, vertexIndex);
            var tangent = Read(_posedTangents, vertexIndex);
            var bitangent = Read(_posedBitangents, vertexIndex);
            if (!IsFinite(position) || !IsFinite(normal) ||
                !IsFinite(tangent) || !IsFinite(bitangent))
            {
                throw new InvalidDataException(
                    $"Animated vertex {vertexIndex} produced a non-finite pose.");
            }

            vertices[vertexIndex].Position = position;
            vertices[vertexIndex].Normal = normal;
            vertices[vertexIndex].Tangent = tangent;
            vertices[vertexIndex].Bitangent = bitangent;
        }
    }

    /// <summary>
    /// FO3/FNV's recovered skinned draw blends bone matrices for positions and directions;
    /// rigid transforms do not authorize substituting a dual-quaternion blend.
    /// See docs/formats/fnv-skinned-draw-20261008.md, sections 3 and 9.
    /// Morrowind blends linearly too (read, MW-ACTORS-READS B R11-2 and rule 12: Morrowind.exe's software deform
    /// 0x6fa000 adds weight x (M p + T) per bone, and weight x (M n) for normals, with the weights as stored; Steam
    /// executable of 2026-6-15, not read for the Xbox executable).
    /// Oblivion PSP blends linearly as RenderWare's skin does, a weighted sum of bone matrices; that its GE program does
    /// is Inferred from the stored skins (docs/formats/reference/oblivion-psp.md), not read.
    /// Other games retain their existing rule pending their own engine qualification.
    /// </summary>
    internal static bool UsesLinearSkinning(BethesdaGame game) =>
        game is BethesdaGame.Fallout3 or BethesdaGame.FalloutNewVegas or BethesdaGame.Morrowind or
            BethesdaGame.OblivionPsp;

    private static (int BoneIdx, float Weight)[][] FilterInfluences(
        (int BoneIdx, float Weight)[][] source,
        int jointCount)
    {
        var result = new (int BoneIdx, float Weight)[source.Length][];
        for (var vertexIndex = 0; vertexIndex < source.Length; vertexIndex++)
        {
            var positive = new List<(int BoneIdx, float Weight)>(source[vertexIndex].Length);
            foreach (var influence in source[vertexIndex])
            {
                if ((uint)influence.BoneIdx >= (uint)jointCount ||
                    !float.IsFinite(influence.Weight) ||
                    influence.Weight < 0f)
                {
                    throw new InvalidDataException(
                        $"Animated vertex {vertexIndex} has an invalid bone influence.");
                }

                if (influence.Weight > 0f)
                {
                    positive.Add(influence);
                }
            }

            result[vertexIndex] = positive.ToArray();
        }

        return result;
    }

    private static void Write(float[] stream, int vertexIndex, Vector3 value)
    {
        var offset = vertexIndex * 3;
        stream[offset] = value.X;
        stream[offset + 1] = value.Y;
        stream[offset + 2] = value.Z;
    }

    private static Vector3 Read(float[] stream, int vertexIndex)
    {
        var offset = vertexIndex * 3;
        return new Vector3(stream[offset], stream[offset + 1], stream[offset + 2]);
    }

    private static bool IsFinite(Vector3 value)
    {
        return float.IsFinite(value.X) && float.IsFinite(value.Y) && float.IsFinite(value.Z);
    }
}
