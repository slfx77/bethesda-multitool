using System.Numerics;
using BethesdaMultitool.Core.Formats.Redguard;
using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Modeling.Scene.Redguard;

/// <summary>Converts one selected 3dfx pose to the units and basis used by the RGM placement transforms.</summary>
internal static class RedguardFxSceneMesh
{
    /// <summary>The model format recorded on RGM mesh provenance rows for 3dfx geometry.</summary>
    internal const string Format = "bmt.redguard.fxmesh";

    /// <summary>Reads the selected raw or compiled frame and binds its materials in source surface order.</summary>
    /// <param name="bytes">The bounded ROB payload or loose file.</param>
    /// <param name="fileName">Source mesh name and extension, which select the frame encoding.</param>
    /// <param name="name">The scene's label for this mesh or actor still.</param>
    /// <param name="frame">The zero-based frame to place.</param>
    /// <param name="provenance">The source occurrence and digest of the original mesh bytes.</param>
    /// <param name="art">The selected world's 3dfx materials.</param>
    /// <param name="token">Cancels frame reading, surface binding and vertex conversion.</param>
    /// <returns>The mesh document in the RGM scene basis.</returns>
    internal static ModelDocument Read(byte[] bytes, string fileName, string name, int frame,
        SceneSourceProvenance provenance, RedguardFxSceneArt art, CancellationToken token)
    {
        var mesh = Redguard3dfxMeshReader.Read(bytes, fileName, frame, token);
        var keys = mesh.SubMeshes.Select(static part => (part.TextureArchive, part.TextureRecord)).ToArray();
        var bound = art.Bind(keys, token);
        var primitives = new ScenePrimitive[mesh.SubMeshes.Count];
        var axes = new Vector3(1, -1, -1);
        for (var i = 0; i < primitives.Length; i++)
        {
            var surface = mesh.SubMeshes[i];
            var (width, height) = bound.Sizes[i];
            var size = new Vector2(width, height);
            var vertices = new SceneVertex[surface.Vertices.Count];
            var authoredNormals = true;
            for (var j = 0; j < vertices.Length; j++)
            {
                if ((j & 1023) == 0)
                {
                    token.ThrowIfCancellationRequested();
                }

                var vertex = surface.Vertices[j];
                // The hardware reader returns game-world units. RGM places meshes in 1/256 world units under Q.
                vertices[j] = new SceneVertex(vertex.Position * axes * 256f, vertex.Normal * axes, Vector4.One,
                    vertex.TexelUv / size);
                authoredNormals &= vertex.Normal != Vector3.Zero;
            }

            // The source repeats the face normal at all corners. When a surface lacks a direction, derive its
            // geometric normals during rendering so a zero vector cannot invalidate the placed scene.
            primitives[i] = new ScenePrimitive(bound.Materials[i].Name, vertices, surface.Indices, i,
                normalMode: authoredNormals ? SceneNormalMode.Vertex : SceneNormalMode.Flat)
            {
                NormalProvenance = new SceneNormalProvenance(authoredNormals
                    ? SceneNormalProvenanceKind.Authored
                    : SceneNormalProvenanceKind.Flat)
            };
        }

        var node = new SceneNode(name, Matrix4x4.Identity, meshIndex: 0) { Role = SceneNodeRole.Transform };
        return new ModelDocument(Format, name, [new SceneDefinition(name, [0])], [node],
            [new SceneMesh(name, primitives)], materials: bound.Materials, images: bound.Images, samplers: bound.Samplers,
            diagnostics: bound.Diagnostics, units: RedguardSceneUnits.Units, sourceBasis: RedguardSceneUnits.Basis,
            sourceIdentity: provenance.RelativePath)
        {
            SourceProvenance = provenance
        };
    }
}
