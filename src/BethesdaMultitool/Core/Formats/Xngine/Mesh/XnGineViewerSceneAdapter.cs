using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Export;

namespace BethesdaMultitool.Core.Formats.Xngine.Mesh;

/// <summary>
///     A material's texture as the viewer wants it: the lookup path its pixels are registered
///     under (a generated texture on the scene, or a path the texture sources resolve) and the
///     pixel size the mesh's texel UVs are divided by.
/// </summary>
internal sealed record XnGineViewerTexture(string Path, int Width, int Height)
{
    /// <summary>Whether the texture bypasses lighting; false preserves ordinary classic materials.</summary>
    public bool Unlit { get; init; }
}

/// <summary>
///     Adapts a decoded classic (XnGine) mesh into the <see cref="GlbScene" /> the native viewer
///     consumes, so Arena/Daggerfall/Battlespire/Redguard geometry can be inspected in the GUI and
///     not merely exported to a file.
///     <para>
///         ⚠ <b>This is NOT the same target space as the GLB file exporter.</b>
///         <see cref="XnGineMeshGlbExporter" /> writes glTF, which is Y-up, and gets there by the
///         half turn about X, <c>(x, -y, -z)</c>. The viewer is not glTF: its camera builds its view
///         matrix with <c>Vector3.UnitZ</c> as the up vector, i.e. the Z-up NIF basis, and
///         <c>GltfCoordinateAdapter</c> applies the Y-up rotation only when a NIF scene is written
///         out. Feeding this adapter's output through the exporter's map, or vice versa, lays
///         every classic mesh on its side.
///     </para>
///     <para>
///         The mapping: XnGine geometry is <b>Y-down</b>, +X right and +Z into the screen, the frame
///         FALL.EXE, GAME.EXE and RG.EXE display right-handed (RE-26, RE-27, RG-C1, 2026-10-06). The
///         viewer wants X right, Y forward, Z up. So <c>(x, y, z)</c> becomes <c>(x, z, -y)</c>, a
///         -90 degree rotation about X. Its determinant is +1, a proper rotation, so
///         <b>winding is preserved and the triangle indices are NOT reversed</b>.
///     </para>
///     <para>
///         ⚑ <b>The pane and the GLB show the same model.</b> Carried into glTF's Y-up frame by
///         <c>GltfCoordinateAdapter</c>'s own -90 degree turn about X, this adapter's
///         <c>(x, z, -y)</c> becomes <c>(x, -y, -z)</c>, exactly the exporter's half turn. Until
///         2026-10-06 the exporter negated Y alone, so the two disagreed by a reflection.
///     </para>
///     <para>
///         ⚑ <b>Arena states its own frame</b>, as it does for its GLB (<see cref="XnGineGlbFrame.ArenaYFlip" />):
///         a stored point <c>(x, y, z)</c> becomes <c>(x, -z, -y)</c>, which <c>GltfCoordinateAdapter</c>'s turn carries
///         to the Arena GLB's <c>(x, -y, z)</c>, so the pane shows the same model as the GLB, the proper image of the
///         game (<c>docs/formats/arena-orientation-20261007.md</c>): +X east, +Y north, +Z up. The pane's camera is
///         right-handed and Z-up (<c>BethesdaSceneViewerCamera.GetFrame</c>: <c>CreateLookAt</c> with up +Z and a
///         right-handed perspective, so screen right is forward x up), so facing north it draws east on the right, as
///         A.EXE does. That map reflects the stored coordinates, which undoes the reflection the Arena assembly stored
///         its built faces through, so the triangle indices are kept in this frame too and each face fronts the side it
///         was built to front.
///         ⛔ Until 2026-10-07 Arena went through the XnGine rotation <c>(x, z, -y)</c>: the pane showed every Arena
///         level as the MIRROR IMAGE of the game (facing north, east on the left) with every face fronting into the
///         solid or under the floor, so the pane's back-face culling (single-sided materials, counter-clockwise front)
///         hid floors and walls from the walkable side and showed them from behind.
///     </para>
/// </summary>
internal static class XnGineViewerSceneAdapter
{
    /// <summary>
    ///     Largest vertex count a single sub-mesh may contribute.
    ///     <see cref="RenderableSubmesh.Triangles" /> is <c>ushort[]</c>, so an index above this
    ///     cannot be represented. Classic meshes are far below it — the largest Daggerfall record is
    ///     in the low thousands of points — but a malformed archive must fail loudly rather than
    ///     silently wrap an index and draw garbage.
    /// </summary>
    public const int MaximumVerticesPerSubMesh = ushort.MaxValue;

    /// <summary>Converts a classic mesh into a viewer scene, one mesh part per textured sub-mesh.</summary>
    /// <param name="mesh">The decomposed triangle mesh.</param>
    /// <param name="sceneName">Node name for the mesh root.</param>
    /// <param name="texturePathFor">
    ///     Optional resolver from (archive, record) to a diffuse texture path. Classic meshes carry
    ///     texture INDICES, not paths, so without this the scene renders untextured — which is the
    ///     honest result for a game whose textures are not decoded yet.
    /// </param>
    public static GlbScene ToViewerScene(
        XnGineTriangleMesh mesh, string sceneName, Func<int, int, string?>? texturePathFor = null)
    {
        return ToViewerScene(mesh, sceneName, PathOnly(texturePathFor));
    }

    /// <summary>
    ///     The textured form of the single-mesh conversion: the resolver also states each texture's
    ///     pixel size, and the mesh's texel UVs are divided by it so the viewer samples the image
    ///     the way the GLB exporter does. ⚠ Without the size the UVs stay in texels, which is right
    ///     for an untextured scene and wrong for a textured one.
    /// </summary>
    public static GlbScene ToViewerScene(
        XnGineTriangleMesh mesh, string sceneName, Func<int, int, XnGineViewerTexture?>? textureFor)
    {
        ArgumentNullException.ThrowIfNull(mesh);
        ArgumentNullException.ThrowIfNull(sceneName);

        // GlbScene's constructor already owns index 0 as "SceneRoot"; the mesh hangs UNDER it.
        // Adding another parentless root here would leave the scene with two, which is not what any
        // consumer walking from RootNodeIndex expects.
        var scene = new GlbScene();
        var rootIndex = scene.AddNode(
            sceneName, GlbScene.RootNodeIndex, Matrix4x4.Identity, Matrix4x4.Identity,
            GlbNodeKind.Attachment, sceneName);

        for (var i = 0; i < mesh.SubMeshes.Count; i++)
        {
            var subMesh = mesh.SubMeshes[i];
            if (subMesh.Vertices.Count == 0 || subMesh.Indices.Count < 3)
            {
                // Empty sub-meshes are normal in these archives (placeholder records), not an error.
                continue;
            }

            if (subMesh.Vertices.Count > MaximumVerticesPerSubMesh)
            {
                throw new InvalidDataException(
                    $"Sub-mesh {i} of mesh {mesh.ObjectId} has {subMesh.Vertices.Count} vertices, " +
                    $"above the {MaximumVerticesPerSubMesh} a 16-bit index can address.");
            }

            scene.MeshParts.Add(new GlbMeshPart
            {
                Name = $"{sceneName}_sub{i:D2}",
                NodeIndex = rootIndex,
                Submesh = BuildSubmesh(subMesh, textureFor, XnGineGlbFrame.HalfTurnAboutX)
            });
        }

        return scene;
    }

    /// <summary>
    ///     Assembles a whole level: many placed instances of (possibly shared) meshes.
    ///     <para>
    ///         ⚠ The placement transform arrives in the meshes' OWN Y-down space, while the vertices
    ///         this adapter emits are already rotated into the viewer's Z-up basis. Applying M
    ///         directly would rotate an already-rotated vertex. The transform is therefore
    ///         CONJUGATED. ⚠ <c>System.Numerics</c> is ROW-vector (<c>v * M</c>), so the order is
    ///         <c>R⁻¹ * M * R</c> and NOT the <c>R * M * R⁻¹</c> of column-vector textbooks —
    ///         writing the textbook form compiles, runs, and places every object wrongly. It is
    ///         chosen so that a viewer-space vertex <c>v*R</c> lands at <c>(v*M)*R</c>: the
    ///         placement done in the game's space, converted once. The GLB exporter does the same
    ///         with its half turn (<c>Q*M*Q</c>), where Q being its own inverse hides the ordering
    ///         question; here R is a quarter turn, so the inverse is a genuine inverse and the order is
    ///         visible.
    ///     </para>
    /// </summary>
    public static GlbScene ToViewerScene(
        string sceneName, IEnumerable<XnGineMeshInstance> instances, Func<int, int, string?>? texturePathFor = null)
    {
        return ToViewerScene(sceneName, instances, PathOnly(texturePathFor));
    }

    /// <summary>The textured form of the level assembly; see the single-mesh overload for the UV rule.</summary>
    /// <param name="sceneName">The level's name, for the error raised when nothing is placed.</param>
    /// <param name="instances">The placed meshes, each with its transform in the meshes' own stored space.</param>
    /// <param name="textureFor">(archive, record) to a texture and its size, or null for an untextured scene.</param>
    /// <param name="frame">
    ///     The frame the instances are stored in, as the GLB exporter is told it: every XnGine level takes the default,
    ///     Arena's voxel levels state <see cref="XnGineGlbFrame.ArenaYFlip" /> (see the type remarks).
    /// </param>
    /// <returns>The viewer scene, one node per instance under the root.</returns>
    public static GlbScene ToViewerScene(
        string sceneName, IEnumerable<XnGineMeshInstance> instances, Func<int, int, XnGineViewerTexture?>? textureFor,
        XnGineGlbFrame frame = XnGineGlbFrame.HalfTurnAboutX)
    {
        ArgumentNullException.ThrowIfNull(sceneName);
        ArgumentNullException.ThrowIfNull(instances);

        var (toViewer, fromViewer) = ViewerBasis(frame);

        var scene = new GlbScene();
        var placed = 0;
        foreach (var instance in instances)
        {
            var local = fromViewer * instance.Transform * toViewer;
            var nodeIndex = scene.AddNode(
                instance.Name, GlbScene.RootNodeIndex, local, local, GlbNodeKind.Attachment);

            for (var i = 0; i < instance.Mesh.SubMeshes.Count; i++)
            {
                var subMesh = instance.Mesh.SubMeshes[i];
                if (subMesh.Vertices.Count is 0 or > MaximumVerticesPerSubMesh || subMesh.Indices.Count < 3)
                {
                    continue;
                }

                scene.MeshParts.Add(new GlbMeshPart
                {
                    Name = $"{instance.Name}_sub{i:D2}",
                    NodeIndex = nodeIndex,
                    Submesh = BuildSubmesh(subMesh, textureFor, frame)
                });
            }

            placed++;
        }

        if (placed == 0)
        {
            throw new InvalidDataException($"Level '{sceneName}' placed no meshes.");
        }

        return scene;
    }

    /// <summary>Adapts a path-only resolver: no size, so UVs stay in texel units.</summary>
    private static Func<int, int, XnGineViewerTexture?>? PathOnly(Func<int, int, string?>? texturePathFor)
    {
        if (texturePathFor is null)
        {
            return null;
        }

        return (archive, record) =>
        {
            var path = texturePathFor(archive, record);
            return path is null ? null : new XnGineViewerTexture(path, 0, 0);
        };
    }

    /// <summary>
    ///     Carries a stored Y-down vector into the viewer's Z-up basis in the frame its source states: the XnGine
    ///     rotation <c>(x, z, -y)</c> by default, or Arena's <c>(x, -z, -y)</c> (see the type remarks).
    /// </summary>
    /// <param name="classic">The stored point or direction.</param>
    /// <param name="frame">The frame it is stored in.</param>
    /// <returns>The vector in the viewer's basis.</returns>
    public static Vector3 ToViewerSpace(Vector3 classic, XnGineGlbFrame frame = XnGineGlbFrame.HalfTurnAboutX)
    {
        return frame == XnGineGlbFrame.ArenaYFlip
            ? new Vector3(classic.X, -classic.Z, -classic.Y)
            : new Vector3(classic.X, classic.Z, -classic.Y);
    }

    /// <summary>
    ///     The row-vector matrices of <see cref="ToViewerSpace" /> for a frame and of its inverse, used to conjugate a
    ///     placement. Arena's map exchanges two axes with both signs flipped, so it is its own inverse and exact.
    /// </summary>
    private static (Matrix4x4 ToViewer, Matrix4x4 FromViewer) ViewerBasis(XnGineGlbFrame frame)
    {
        if (frame == XnGineGlbFrame.ArenaYFlip)
        {
            // Rows are the images of the stored X, Y and Z axes: (1, 0, 0), (0, 0, -1) and (0, -1, 0).
            var arena = new Matrix4x4(
                1, 0, 0, 0,
                0, 0, -1, 0,
                0, -1, 0, 0,
                0, 0, 0, 1);
            return (arena, arena);
        }

        return (Matrix4x4.CreateRotationX(-MathF.PI / 2), Matrix4x4.CreateRotationX(MathF.PI / 2));
    }

    private static RenderableSubmesh BuildSubmesh(
        XnGineSubMesh subMesh, Func<int, int, XnGineViewerTexture?>? textureFor, XnGineGlbFrame frame)
    {
        var texture = textureFor?.Invoke(subMesh.TextureArchive, subMesh.TextureRecord);
        var scaleU = texture is { Width: > 0 } ? 1f / texture.Width : 1f;
        var scaleV = texture is { Height: > 0 } ? 1f / texture.Height : 1f;

        var count = subMesh.Vertices.Count;
        var positions = new float[count * 3];
        var normals = new float[count * 3];
        var uvs = new float[count * 2];

        for (var v = 0; v < count; v++)
        {
            var vertex = subMesh.Vertices[v];
            var position = ToViewerSpace(vertex.Position, frame);
            var normal = ToViewerSpace(vertex.Normal, frame);

            positions[v * 3] = position.X;
            positions[v * 3 + 1] = position.Y;
            positions[v * 3 + 2] = position.Z;

            normals[v * 3] = normal.X;
            normals[v * 3 + 1] = normal.Y;
            normals[v * 3 + 2] = normal.Z;

            uvs[v * 2] = vertex.TexelUv.X * scaleU;
            uvs[v * 2 + 1] = vertex.TexelUv.Y * scaleV;
        }

        // Winding is carried through unchanged in both frames: the XnGine basis change is a rotation, and Arena's
        // reflection undoes the one its assembly stored through (see the type remarks).
        var triangles = new ushort[subMesh.Indices.Count];
        for (var i = 0; i < subMesh.Indices.Count; i++)
        {
            triangles[i] = (ushort)subMesh.Indices[i];
        }

        return new RenderableSubmesh
        {
            Positions = positions,
            Triangles = triangles,
            Normals = normals,
            UVs = uvs,
            ShapeName = $"archive{subMesh.TextureArchive}_record{subMesh.TextureRecord}",
            DiffuseTexturePath = texture?.Path,
            IsEmissive = texture?.Unlit == true
        };
    }
}
