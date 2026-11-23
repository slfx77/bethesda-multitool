using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Export;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Skinning;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;

/// <summary>Bakes explicitly selected authored skin weights into static actor geometry.</summary>
internal static class FalloutActorBindPose
{
    internal static void Bake(RenderableSubmesh mesh, NifExportExtractor.ExtractedSkinBinding skin,
        IReadOnlyDictionary<string, Matrix4x4> boneWorlds, CancellationToken token)
    {
        if (skin.PerVertexInfluences.Length != mesh.VertexCount)
        {
            throw new InvalidDataException("Fallout actor geometry and skin vertex counts differ.");
        }
        var matrices = new Matrix4x4[skin.BoneNames.Length];
        for (var i = 0; i < matrices.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            if (!boneWorlds.TryGetValue(skin.BoneNames[i], out var world))
            {
                throw new NotSupportedException($"The selected race skeleton has no unambiguous joint '{skin.BoneNames[i]}'.");
            }
            matrices[i] = skin.InverseBindMatrices[i] * world;
            RequireFinite(matrices[i]);
        }
        NifSkinningMath.ApplySkinningPositions(mesh.Positions, skin.PerVertexInfluences, matrices, mesh.Positions);
        if (mesh.Normals is { } normals)
        {
            NifSkinningMath.ApplySkinningNormals(normals, skin.PerVertexInfluences, matrices, normals);
        }
        if (mesh.Tangents is { } tangents)
        {
            NifSkinningMath.ApplySkinningNormals(tangents, skin.PerVertexInfluences, matrices, tangents);
        }
        if (mesh.Bitangents is { } bitangents)
        {
            NifSkinningMath.ApplySkinningNormals(bitangents, skin.PerVertexInfluences, matrices, bitangents);
        }
        if (mesh.Positions.Any(static value => !float.IsFinite(value)))
        {
            throw new InvalidDataException("Fallout actor bind geometry is not finite.");
        }
        mesh.BindPosePositions = null;
        mesh.LocalBounds = null;
    }

    private static void RequireFinite(Matrix4x4 matrix)
    {
        var determinant = matrix.GetDeterminant();
        if (!float.IsFinite(determinant) || determinant == 0 ||
            !float.IsFinite(matrix.M41) || !float.IsFinite(matrix.M42) || !float.IsFinite(matrix.M43))
        {
            throw new InvalidDataException("Fallout actor skin contains a non-finite or singular transform.");
        }
    }
}
