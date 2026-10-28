using System.Globalization;
using System.Numerics;
using SharpGLTF.Geometry;
using SharpGLTF.Geometry.VertexTypes;
using SharpGLTF.Materials;
using SharpGLTF.Memory;
using SharpGLTF.Scenes;
using SharpGLTF.Schema2;

namespace BethesdaMultitool.Core.Formats.Xngine.Mesh;

/// <summary>
///     A decoded texture as PNG bytes plus its pixel size, used to normalise texel UVs. An optional
///     <paramref name="Name" /> names the GLB material (a Battlespire BSI stem such as
///     <c>wall35</c>); without one the material is named by its (archive, record) pair.
/// </summary>
internal sealed record XnGineTexturePng(byte[] Png, int Width, int Height, string? Name = null)
{
    /// <summary>Whether the material masks the image's alpha (a cutout at 0.5) rather than drawing it opaque.</summary>
    public bool AlphaMask { get; init; }

    /// <summary>Whether the material bypasses lighting; false preserves the ordinary classic material route.</summary>
    public bool Unlit { get; init; }
}

/// <summary>One placed copy of a mesh: the mesh and its transform in the game's Y-down space.</summary>
internal sealed record XnGineMeshInstance(XnGineTriangleMesh Mesh, Matrix4x4 Transform, string Name);

/// <summary>
///     Writes a decomposed XnGine mesh as a GLB: one primitive per texture, materials named after
///     the texture archive/record, base-colour images attached when a provider supplies them.
///     Texel UVs divide by the texture size (or the game's usual 64 when no texture is available).
///     <para>
///         ⚑ <b>The frame is the half turn about X</b> (<see cref="XnGineGlbFrame.HalfTurnAboutX" />). FALL.EXE,
///         GAME.EXE and RG.EXE display their native frame (+X right, +Y down, +Z into the screen at zero camera
///         angles) right-handed (RE-26, RE-27, RG-C1, 2026-10-06), so a vertex goes out as <c>(x, -y, -z)</c>, its
///         normal likewise, and every triangle keeps the decomposer's index order, which follows the stored corner
///         order the engines draw as the front. The map is proper, so a GLB is the game's model and not its mirror
///         image.
///     </para>
///     <para>
///         ⛔ Until 2026-10-06 this exporter negated Y alone and exchanged each triangle's second and third index.
///         That wrote every standalone mesh, every Battlespire level and every Redguard map as the MIRROR IMAGE of
///         the game's (the Daggerfall block assemblers carried a compensating reflection of their own, since removed).
///         Arena's voxel levels keep the Y flip through <see cref="XnGineGlbFrame.ArenaYFlip" />, which since 2026-10-07
///         keeps the stored corner order as well: the Arena assembly stores its faces reflected with their built order,
///         so the exchange it used to inherit from this rule fronted every Arena triangle away from its normal.
///     </para>
/// </summary>
internal static class XnGineMeshGlbExporter
{
    /// <summary>Texel size assumed for UV normalisation when no texture is supplied.</summary>
    public const int DefaultTextureSize = 64;

    public static void Write(
        XnGineTriangleMesh mesh,
        string outputPath,
        Func<int, int, XnGineTexturePng?>? textureProvider = null)
    {
        ArgumentNullException.ThrowIfNull(mesh);
        ArgumentNullException.ThrowIfNull(outputPath);

        var directory = Path.GetDirectoryName(outputPath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        Build(mesh, textureProvider).SaveGLB(outputPath);
    }

    public static byte[] WriteToBytes(XnGineTriangleMesh mesh,
        Func<int, int, XnGineTexturePng?>? textureProvider = null)
    {
        ArgumentNullException.ThrowIfNull(mesh);

        using var stream = new MemoryStream();
        Build(mesh, textureProvider).WriteGLB(stream);
        return stream.ToArray();
    }

    /// <summary>
    ///     Writes a whole scene: many placed instances of (possibly shared) meshes, each with its
    ///     own transform. The transform is expected in the meshes' own Y-down space; the map to
    ///     glTF's Y-up frame is applied here by conjugating it, so vertices go out mapped once and one
    ///     mesh can be instanced many times.
    /// </summary>
    /// <param name="sceneName">The glTF scene name.</param>
    /// <param name="instances">The placed meshes.</param>
    /// <param name="outputPath">The GLB to write.</param>
    /// <param name="textureProvider">(archive, record) to an image, or null for untextured materials.</param>
    /// <param name="frame">The source engine's frame: every XnGine scene takes the default; Arena states its own.</param>
    public static void WriteScene(
        string sceneName,
        IEnumerable<XnGineMeshInstance> instances,
        string outputPath,
        Func<int, int, XnGineTexturePng?>? textureProvider = null,
        XnGineGlbFrame frame = XnGineGlbFrame.HalfTurnAboutX)
    {
        ArgumentNullException.ThrowIfNull(sceneName);
        ArgumentNullException.ThrowIfNull(instances);
        ArgumentNullException.ThrowIfNull(outputPath);

        var directory = Path.GetDirectoryName(outputPath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        BuildScene(sceneName, instances, textureProvider, frame).SaveGLB(outputPath);
    }

    /// <summary>The scene form of <see cref="WriteScene" />, as bytes.</summary>
    /// <param name="sceneName">The glTF scene name.</param>
    /// <param name="instances">The placed meshes.</param>
    /// <param name="textureProvider">(archive, record) to an image, or null for untextured materials.</param>
    /// <param name="frame">The source engine's frame: every XnGine scene takes the default; Arena states its own.</param>
    public static byte[] WriteSceneToBytes(
        string sceneName,
        IEnumerable<XnGineMeshInstance> instances,
        Func<int, int, XnGineTexturePng?>? textureProvider = null,
        XnGineGlbFrame frame = XnGineGlbFrame.HalfTurnAboutX)
    {
        ArgumentNullException.ThrowIfNull(sceneName);
        ArgumentNullException.ThrowIfNull(instances);

        using var stream = new MemoryStream();
        BuildScene(sceneName, instances, textureProvider, frame).WriteGLB(stream);
        return stream.ToArray();
    }

    private static ModelRoot BuildScene(
        string sceneName,
        IEnumerable<XnGineMeshInstance> instances,
        Func<int, int, XnGineTexturePng?>? textureProvider,
        XnGineGlbFrame frame)
    {
        // The meshes are built already mapped, like the single-mesh path, so a vertex reaching the
        // scene is v*B (row vectors). Placing it with B*M*B lands it at (v*M)*B: the placement done in
        // the game's own Y-down space, then mapped once. Both frames are their own inverse (B*B = I),
        // and the conjugation keeps the placement's determinant, so a proper placement stays proper.
        var basis = frame == XnGineGlbFrame.ArenaYFlip
            ? Matrix4x4.CreateScale(1, -1, 1)
            : Matrix4x4.CreateScale(1, -1, -1);
        var scene = new SceneBuilder(sceneName);
        var built =
            new Dictionary<XnGineTriangleMesh, MeshBuilder<VertexPositionNormal, VertexTexture1, VertexEmpty>>();

        foreach (var instance in instances)
        {
            if (!built.TryGetValue(instance.Mesh, out var meshBuilder))
            {
                meshBuilder = BuildMesh(instance.Mesh, textureProvider, frame);
                built[instance.Mesh] = meshBuilder;
            }

            scene.AddRigidMesh(meshBuilder, basis * instance.Transform * basis);
        }

        return scene.ToGltf2();
    }

    private static ModelRoot Build(XnGineTriangleMesh mesh, Func<int, int, XnGineTexturePng?>? textureProvider)
    {
        var scene = new SceneBuilder("mesh_" + mesh.ObjectId.ToString(CultureInfo.InvariantCulture));
        scene.AddRigidMesh(BuildMesh(mesh, textureProvider, XnGineGlbFrame.HalfTurnAboutX), Matrix4x4.Identity);
        return scene.ToGltf2();
    }

    private static MeshBuilder<VertexPositionNormal, VertexTexture1, VertexEmpty> BuildMesh(
        XnGineTriangleMesh mesh,
        Func<int, int, XnGineTexturePng?>? textureProvider,
        XnGineGlbFrame frame)
    {
        var meshName = "mesh_" + mesh.ObjectId.ToString(CultureInfo.InvariantCulture);
        var meshBuilder = new MeshBuilder<VertexPositionNormal, VertexTexture1, VertexEmpty>(meshName);

        foreach (var subMesh in mesh.SubMeshes)
        {
            if (subMesh.TriangleCount == 0)
            {
                continue;
            }

            var texture = textureProvider?.Invoke(subMesh.TextureArchive, subMesh.TextureRecord);
            var material = CreateMaterial(subMesh, texture);
            var scaleU = 1f / (texture?.Width ?? DefaultTextureSize);
            var scaleV = 1f / (texture?.Height ?? DefaultTextureSize);
            var primitive = meshBuilder.UsePrimitive(material);

            for (var i = 0; i + 2 < subMesh.Indices.Count; i += 3)
            {
                var first = Vertex(subMesh.Vertices[subMesh.Indices[i]], scaleU, scaleV, frame);
                var second = Vertex(subMesh.Vertices[subMesh.Indices[i + 1]], scaleU, scaleV, frame);
                var third = Vertex(subMesh.Vertices[subMesh.Indices[i + 2]], scaleU, scaleV, frame);

                // Both frames keep the stored corner order. The half turn is a rotation, so the stored orientation is
                // kept as it is; the Arena Y flip undoes the reflection the assembly stored its built faces through,
                // which restores the order they were built in (see XnGineGlbFrame.ArenaYFlip).
                primitive.AddTriangle(first, second, third);
            }
        }

        return meshBuilder;
    }

    private static MaterialBuilder CreateMaterial(XnGineSubMesh subMesh, XnGineTexturePng? texture)
    {
        var name = texture?.Name ?? string.Create(CultureInfo.InvariantCulture,
            $"TEXTURE.{subMesh.TextureArchive:D3}#{subMesh.TextureRecord}");
        var material = new MaterialBuilder(name).WithDoubleSide(true);
        if (texture?.Unlit == true)
        {
            material.WithUnlitShader();
        }
        else
        {
            material.WithMetallicRoughnessShader().WithMetallicRoughness(0f, 1f);
        }

        if (texture is not null)
        {
            material.WithBaseColor(ImageBuilder.From(new MemoryImage(texture.Png)));
            if (texture.AlphaMask)
            {
                material.WithAlpha(SharpGLTF.Materials.AlphaMode.MASK, 0.5f);
            }
        }

        return material;
    }

    private static (VertexPositionNormal, VertexTexture1) Vertex(
        XnGineVertex vertex, float scaleU, float scaleV, XnGineGlbFrame frame)
    {
        // Exact negations, written out rather than multiplied, so a zero component keeps the sign the
        // negation gives it and Arena's output stays bit for bit what it was.
        Vector3 position;
        Vector3 normal;
        if (frame == XnGineGlbFrame.ArenaYFlip)
        {
            position = new Vector3(vertex.Position.X, -vertex.Position.Y, vertex.Position.Z);
            normal = new Vector3(vertex.Normal.X, -vertex.Normal.Y, vertex.Normal.Z);
        }
        else
        {
            position = new Vector3(vertex.Position.X, -vertex.Position.Y, -vertex.Position.Z);
            normal = new Vector3(vertex.Normal.X, -vertex.Normal.Y, -vertex.Normal.Z);
        }

        // A squared length is never negative, so "not positive" is exactly "no normal authored".
        if (normal.LengthSquared() <= 0)
        {
            normal = Vector3.UnitY;
        }

        return (
            new VertexPositionNormal(position, normal),
            new VertexTexture1(new Vector2(vertex.TexelUv.X * scaleU, vertex.TexelUv.Y * scaleV)));
    }
}
