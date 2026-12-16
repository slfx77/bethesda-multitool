using System.Globalization;
using System.Numerics;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Formats.Esm.Analysis.Geometry;
using BethesdaMultitool.Core.Modeling.Xngine;
using SharpGLTF.Geometry;
using SharpGLTF.Geometry.VertexTypes;
using SharpGLTF.Materials;
using SharpGLTF.Memory;
using SharpGLTF.Scenes;
using SharpGLTF.Schema2;
using AlphaMode = SharpGLTF.Materials.AlphaMode;

namespace BethesdaMultitool.Core.Formats.VanBuren;

/// <summary>
///     Writes a decoded <see cref="VanBurenB3DFile" /> as a GLB, the way <c>Xngine.Mesh.XnGineMeshGlbExporter</c>
///     does: a <see cref="SceneBuilder" /> holding one rigid mesh per B3D mesh, one primitive per
///     triangle group, built from <c>MeshBuilder&lt;VertexPositionNormal, VertexColor1Texture1, VertexEmpty&gt;</c>.
///     <para>
///         ⚑ <b>Y is already up</b>, so Y passes through untouched. Measured 2026-09-08 on the
///         881 converted (character/item/prop) meshes: the Y minimum is ≥ 0 — the mesh stands on the
///         floor — on <b>715 of 881</b>, against <b>10 of 881</b> for X and <b>82 of 881</b> for Z,
///         which straddle zero. The source-form population agrees the odd axis is Y (tiles fill the
///         positive XZ quadrant: X min ≥ 0 on 2,916/3,031, Z on 2,923/3,031, Y on 202/3,031).
///     </para>
///     <para>
///         ⚑⚑ <b>The stored frame is LEFT-handed and the export mirrors Z and reverses the winding.</b>
///         Three witnesses, none of them the exporter: (1) every retail scene's token-<c>05</c> string
///         is <c>LEFT_HANDED</c> (3,912/3,912), and the engine READS it — <c>FUN_00529490</c> compares
///         that string against <c>"LEFT_HANDED"</c> (<c>0x671f54</c>) and, only when it does NOT match,
///         negates the node translation's third component and the rotation axis before building its
///         D3D transform; (2) on the 135 skinned meshes with both <c>L …</c> and <c>R …</c> bones the
///         vertices weighted to the <c>L</c> bones lie at −X on 135/135, and every body whose head
///         sits ≥ 0.5 units from its pelvis along Z (the 15 quadrupeds; the 75 bipeds are vertically
///         stacked and give no reading) faces +Z, 15/15 — a body facing +Z with its left at −X is
///         left-handed (in a right-handed frame its left would be +X); (3) the triangle winding is
///         one-signed: <c>cross(b−a, c−a) · n</c> on the raw coordinates is &gt; 0 on 814,750 of 816,372
///         triangles (1,526 &lt; 0, 96 degenerate), the majority on 3,912/3,912 meshes — i.e. seen from
///         outside the faces wind CLOCKWISE in the stored left-handed frame (Direct3D's default front).
///         glTF is right-handed with counter-clockwise front faces, so the exporter writes
///         (x, y, −z), (nx, ny, −nz) and (a, c, b): the Z mirror is the axis the engine's own
///         handedness correction negates, and the index swap keeps the normals on the front side.
///         ⚠ Which of X and Z to mirror is a convention either way; Z follows the engine. ⚠ The
///         material stays double-sided whatever the group states (<see cref="VanBurenB3DGroup.TwoSided" />).
///     </para>
///     <para>
///         ⚠ Node transforms never occur on retail meshes (0 of 3,912 carry a <c>0x0D</c> token), so
///         none is applied. ⚠ Skinning is exposed on the model but NOT written: the GLB is rigid, in
///         bind pose.
///     </para>
///     <para>
///         <b>Surface</b>: as <see cref="VanBurenModelSurface" /> has it. A tested group is a glTF <c>MASK</c> at one
///         half, which draws 128 of 255 and not 127, as the game's test does; a blended one is <c>BLEND</c>; the alpha
///         that the shader does not read is written as 1. ⚠ glTF has no blend that adds light: an <c>ADD</c> group is
///         a <c>BLEND</c> too, and the material's extras keep the game's own two words. The game multiplies stored
///         values where glTF multiplies linear ones, so the vertex colors are written linear (in bytes, which moves the
///         darkest by up to 6 of 255). The material is named after the <c>.tga</c> the group names; with a build's
///         <see cref="VanBurenModelTextures" /> it holds the picture too, and a person's coordinates address it
///         (<see cref="VanBurenJoinedPicture" />). A group that the game never shows is left out, unless nothing else
///         is there to write.
///     </para>
/// </summary>
internal static class VanBurenB3DGlbExporter
{
    /// <summary>Writes every mesh of the file to <paramref name="outputPath" />, creating the directory if needed.</summary>
    /// <param name="file">The model.</param>
    /// <param name="outputPath">The GLB to write.</param>
    /// <param name="textures">What finds its pictures, or null for a GLB without any.</param>
    /// <returns>Which picture was used, or why there is none.</returns>
    public static IReadOnlyList<string> Write(VanBurenB3DFile file, string outputPath,
        VanBurenModelTextures? textures = null)
    {
        ArgumentNullException.ThrowIfNull(file);
        ArgumentNullException.ThrowIfNull(outputPath);

        var directory = Path.GetDirectoryName(outputPath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var pictures = new VanBurenModelPictures(textures);
        Build(file, pictures).SaveGLB(outputPath);
        return pictures.Notes;
    }

    /// <summary>The same export, as bytes.</summary>
    public static byte[] WriteToBytes(VanBurenB3DFile file, VanBurenModelTextures? textures = null)
    {
        ArgumentNullException.ThrowIfNull(file);

        using var stream = new MemoryStream();
        Build(file, new VanBurenModelPictures(textures)).WriteGLB(stream);
        return stream.ToArray();
    }

    private static ModelRoot Build(VanBurenB3DFile file, VanBurenModelPictures pictures)
    {
        var scene = new SceneBuilder(file.MeshName ?? file.Name);
        var anyDrawn = file.Meshes.SelectMany(static mesh => mesh.Groups).Any(IsDrawn);
        var index = 0;
        foreach (var mesh in VanBurenJoinedPicture.MeshesOf(file))
        {
            scene.AddRigidMesh(BuildMesh(mesh, index++, anyDrawn, pictures), Matrix4x4.Identity);
        }

        return scene.ToGltf2();
    }

    private static MeshBuilder<VertexPositionNormal, VertexColor1Texture1, VertexEmpty> BuildMesh(VanBurenB3DMesh mesh,
        int index, bool drawnOnly, VanBurenModelPictures pictures)
    {
        var name = string.IsNullOrEmpty(mesh.NodeName)
            ? string.Create(CultureInfo.InvariantCulture, $"mesh_{index}")
            : mesh.NodeName;
        var builder = new MeshBuilder<VertexPositionNormal, VertexColor1Texture1, VertexEmpty>(name);
        var groupIndex = 0;
        foreach (var group in mesh.Groups.Where(group => !drawnOnly || IsDrawn(group)))
        {
            var materialName = group.Textures.Count > 0 ? group.Textures[0] : group.Name;
            if (group.Textures.Count == 0 && string.IsNullOrEmpty(materialName))
            {
                materialName = string.Create(CultureInfo.InvariantCulture, $"group_{groupIndex}");
            }

            var picture = pictures.Find(group, VanBurenShader.Of(group.Shader));
            var surface = VanBurenModelSurface.Of(mesh, group, picture is not null);
            var primitive = builder.UsePrimitive(Material(materialName, group, surface, picture, pictures));
            var indices = group.Indices;
            for (var i = 0; i + 2 < indices.Length; i += 3)
            {
                // Left-handed source, right-handed target: mirror Z (in Vertex) and swap b/c.
                primitive.AddTriangle(
                    Vertex(mesh.Vertices[indices[i]], surface),
                    Vertex(mesh.Vertices[indices[i + 2]], surface),
                    Vertex(mesh.Vertices[indices[i + 1]], surface));
            }

            groupIndex++;
        }

        return builder;
    }

    private static bool IsDrawn(VanBurenB3DGroup group)
    {
        return VanBurenShader.Of(group.Shader).Drawn;
    }

    private static MaterialBuilder Material(string name, VanBurenB3DGroup group, in VanBurenModelSurface surface,
        VanBurenModelPicture? picture, VanBurenModelPictures pictures)
    {
        var material = new MaterialBuilder(name)
            .WithDoubleSide(true)
            .WithMetallicRoughnessShader()
            .WithMetallicRoughness(0f, 1f);
        material.Extras = new JsonObject
        {
            ["vanBurenShader"] = JsonValue.Create(group.Shader),
            ["vanBurenBlend"] = JsonValue.Create(group.BlendState)
        };
        if (picture is not null)
        {
            var texture = pictures.Used[pictures.Use(picture, surface)];
            material.WithBaseColor(ImageBuilder.From(
                new MemoryImage(PngWriter.EncodeRgba(texture.Pixels, texture.Width, texture.Height)), picture.Name));
        }

        if (surface.Blended)
        {
            material.WithAlpha(AlphaMode.BLEND);
        }
        else if (surface.Tested)
        {
            material.WithAlpha(AlphaMode.MASK, 0.5f);
        }

        return material;
    }

    private static (VertexPositionNormal, VertexColor1Texture1) Vertex(VanBurenB3DVertex vertex,
        in VanBurenModelSurface surface)
    {
        // Every retail normal is unit length (1,275,078/1,275,078), so this only guards synthetic input.
        var normal = vertex.Normal;
        if (normal.LengthSquared() <= 0)
        {
            normal = Vector3.UnitY;
        }

        normal = Vector3.Normalize(normal);
        var p = vertex.Position;
        var color = surface.Color(vertex.Colour);
        return (
            new VertexPositionNormal(new Vector3(p.X, p.Y, -p.Z), new Vector3(normal.X, normal.Y, -normal.Z)),
            new VertexColor1Texture1(
                new Vector4(XnGineModelTextures.SrgbToLinear(VanBurenModelSurface.ToByte(color.X)),
                    XnGineModelTextures.SrgbToLinear(VanBurenModelSurface.ToByte(color.Y)),
                    XnGineModelTextures.SrgbToLinear(VanBurenModelSurface.ToByte(color.Z)), color.W),
                vertex.TexCoord));
    }
}
