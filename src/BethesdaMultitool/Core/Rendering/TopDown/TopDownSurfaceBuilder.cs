using System.Numerics;
using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Rendering.TopDown;

/// <summary>
///     Collects a top view's surfaces from lowered model documents (textured 2D maps design, section 3.1): the walk of the
///     default scene, the facing test, the materials and the image decode, into a <see cref="TopDownSurfaceSet" />.
/// </summary>
/// <remarks>
///     <para>
///         <b>Walk.</b> From the roots of the document's default scene (or, without one, every node no node lists as a
///         child), each node once, its world transform its local transform times its parent's, the instance's transform
///         at the root. A node that is not visible, a billboard node and a camera-facing or sky node are skipped with
///         every node under them (visibility and facing are inherited); a primitive whose purpose is not render is
///         skipped. Where the adapter lays billboards flat (<see cref="TopDownBuildOptions.LayBillboard" />), a
///         billboard node it lays has its own mesh walked at the laid transform (its triangles marked
///         <see cref="TopDownTriangle.LaidBillboard" />) and only the nodes under it are skipped. A skinned primitive
///         is taken in its bind pose: its stored positions at the instance's transform, the node chain ignored, as glTF
///         skinning ignores a skinned mesh's node; morph targets at weight 0. The walk is Battlespire's
///         (<c>BattlespireWorldSurfaces.Draws</c>), which the Battlespire slice replaces with this one.
///     </para>
///     <para>
///         <b>Kept triangles.</b> Those whose front faces up (<see cref="TopDownFacing" />), each projected through the map's
///         own frame (<see cref="TopDownProjection" />) with its texture coordinates (set 0, after the binding's transform)
///         and vertex colors. The tie priority comes from the adapter (<see cref="TopDownBuildOptions.TiePriority" />).
///     </para>
///     <para>
///         <b>Materials.</b> One per document material used, with its alpha mode, cutoff, base color factor, sampler wraps
///         and vertex color routing; its base texture's PNG is decoded once per document image
///         (<see cref="TopDownImage.Decode" />). A material whose base texture reads another coordinate set paints its
///         factor; one with source layers paints its base texture; both are counted, as is an image that does not decode
///         (its material paints its factor). A primitive without a material takes glTF's default: white, OPAQUE,
///         single-sided.
///     </para>
///     <para>
///         <b>Outside the ladder.</b> A kept triangle whose map bounding box leaves the ladder's bounds on any side is
///         kept and counted (<see cref="TopDownCensus.TrianglesOutsideLadder" />, a laid billboard's apart in
///         <see cref="TopDownCensus.LaidBillboardTrianglesOutsideLadder" />): the rasterizer draws only the part
///         inside, so an adapter's test can demand none.
///     </para>
/// </remarks>
internal sealed class TopDownSurfaceBuilder
{
    private const string DefaultMaterialName = "(default material)";

    private readonly TopDownCensus _census = new();
    private readonly List<(Vector4 A, Vector4 B, Vector4 C)> _colors = [];
    private readonly List<TopDownImage?> _images = [];
    private readonly List<TopDownMaterial> _materials = [];
    private readonly TopDownBuildOptions _options;
    private readonly TopDownProjection _projection;
    private readonly List<TopDownTriangle> _triangles = [];
    // A model may be placed many times. Its immutable materials and decoded images are independent of placement.
    // Keep this index only for the build lifetime; the completed surface set retains no input documents.
    private readonly Dictionary<ModelDocument, (Dictionary<int, int> Materials, Dictionary<int, int> Images)>
        _documentResources = new(ReferenceEqualityComparer.Instance);

    /// <summary>Creates a builder.</summary>
    /// <param name="projection">The map's projection.</param>
    /// <param name="options">The adapter's options.</param>
    public TopDownSurfaceBuilder(TopDownProjection projection, TopDownBuildOptions options)
    {
        ArgumentNullException.ThrowIfNull(projection);
        ArgumentNullException.ThrowIfNull(options);
        _projection = projection;
        _options = options;
    }

    /// <summary>The census so far.</summary>
    public TopDownCensus Census => _census;

    /// <summary>Records an instance whose model failed to load or lower; the set holds none of its faces.</summary>
    /// <param name="modelKey">The instance's model key.</param>
    /// <param name="reason">Why it failed.</param>
    public void Fail(string modelKey, string reason)
    {
        ArgumentNullException.ThrowIfNull(modelKey);
        ArgumentNullException.ThrowIfNull(reason);
        _census.Instances++;
        _census.Fail(modelKey, reason);
    }

    /// <summary>Adds one lowered model at an instance transform (see the type remarks).</summary>
    /// <param name="document">The model, lowered as the 3D view lowers it (no layer set, no source form).</param>
    /// <param name="transform">The instance's model-to-document transform.</param>
    /// <param name="cancellationToken">Cancels between nodes.</param>
    public void Add(ModelDocument document, Matrix4x4 transform, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(document);
        _census.Instances++;
        if (!_documentResources.TryGetValue(document, out var resources))
        {
            resources = (new Dictionary<int, int>(), new Dictionary<int, int>());
            _documentResources.Add(document, resources);
        }
        var visited = new bool[document.Nodes.Count];
        var stack = new Stack<(int Node, Matrix4x4 Parent)>();
        var roots = Roots(document);
        for (var k = roots.Count - 1; k >= 0; k--)
        {
            stack.Push((roots[k], transform));
        }

        while (stack.Count > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var (index, parent) = stack.Pop();
            if (index < 0 || index >= visited.Length || visited[index])
            {
                continue;
            }

            visited[index] = true;
            var node = document.Nodes[index];
            if (!node.Visible)
            {
                _census.HiddenNodes += 1 + MarkSubtree(document, node, visited);
                continue;
            }

            if (node.Billboard is not null || (node.Presentation is { } presentation &&
                                                (presentation.IsSky || presentation.Billboard != SceneBillboardMode.None)))
            {
                if (Laid(document, node, parent) is { } laid)
                {
                    _census.LaidBillboardNodes++;
                    _census.BillboardNodes += MarkSubtree(document, node, visited);
                    foreach (var primitive in document.Meshes[laid.Mesh].Primitives)
                    {
                        AddPrimitive(document, node, primitive, laid.Transform, laid.Transform, resources.Materials,
                            resources.Images, true);
                    }

                    continue;
                }

                _census.BillboardNodes += 1 + MarkSubtree(document, node, visited);
                continue;
            }

            var world = node.LocalTransform * parent;
            if (node.MeshIndex is { } mesh && mesh >= 0 && mesh < document.Meshes.Count)
            {
                foreach (var primitive in document.Meshes[mesh].Primitives)
                {
                    AddPrimitive(document, node, primitive, world, transform, resources.Materials, resources.Images,
                        false);
                }
            }

            for (var k = node.Children.Count - 1; k >= 0; k--)
            {
                stack.Push((node.Children[k], world));
            }
        }
    }

    /// <summary>Builds the immutable set (bins, direct path, census).</summary>
    /// <param name="cancellationToken">Cancels the build.</param>
    /// <returns>The set.</returns>
    public TopDownSurfaceSet Build(CancellationToken cancellationToken = default)
    {
        return new TopDownSurfaceSet(_projection, _options, [.. _triangles], [.. _materials], [.. _images],
            [.. _colors], _census, cancellationToken);
    }

    private static List<int> Roots(ModelDocument document)
    {
        if (document.DefaultSceneIndex >= 0 && document.DefaultSceneIndex < document.Scenes.Count)
        {
            return [.. document.Scenes[document.DefaultSceneIndex].RootNodeIndices];
        }

        var children = new HashSet<int>(document.Nodes.SelectMany(static node => node.Children));
        return [.. Enumerable.Range(0, document.Nodes.Count).Where(index => !children.Contains(index))];
    }

    /// <summary>Marks every node under a skipped node as visited; returns how many it marked.</summary>
    private static int MarkSubtree(ModelDocument document, SceneNode node, bool[] visited)
    {
        var marked = 0;
        var stack = new Stack<int>(node.Children);
        while (stack.Count > 0)
        {
            var index = stack.Pop();
            if (index < 0 || index >= visited.Length || visited[index])
            {
                continue;
            }

            visited[index] = true;
            marked++;
            foreach (var child in document.Nodes[index].Children)
            {
                stack.Push(child);
            }
        }

        return marked;
    }

    /// <summary>
    ///     The laid transform and mesh of a billboard node the adapter lays flat
    ///     (<see cref="TopDownBuildOptions.LayBillboard" />), or null to skip the node: no adapter rule, no typed
    ///     billboard, no mesh, or the rule declines it.
    /// </summary>
    private (Matrix4x4 Transform, int Mesh)? Laid(ModelDocument document, SceneNode node, Matrix4x4 parent)
    {
        if (_options.LayBillboard is not { } lay || node.Billboard is null || node.MeshIndex is not { } mesh ||
            mesh < 0 || mesh >= document.Meshes.Count)
        {
            return null;
        }

        return lay(document, node, node.LocalTransform * parent) is { } transform ? (transform, mesh) : null;
    }

    private void AddPrimitive(ModelDocument document, SceneNode node, ScenePrimitive primitive, Matrix4x4 world,
        Matrix4x4 instance, Dictionary<int, int> materials, Dictionary<int, int> images, bool laidBillboard)
    {
        if (primitive.Purpose != ScenePrimitivePurpose.Render)
        {
            _census.NonRenderPrimitives++;
            return;
        }

        var skinned = node.SkinIndex is not null && primitive.SkinInfluences is not null;
        var placement = skinned ? instance : world;
        var sign = TopDownFacing.FrontSign(placement, skinned, document.ReflectedFaces);
        var materialIndex = Material(document, primitive.MaterialIndex, materials, images);
        var material = _materials[materialIndex];
        var triangles = primitive.Indices.Count / 3;
        _census.TrianglesSeen += triangles;
        if (skinned && !material.DoubleSided && document.ReflectedFaces?.Rule == SceneReflectedFaceRule.AuthoredFront)
        {
            _census.RefusedSkinTriangles += triangles;
        }

        if (sign == 0)
        {
            _census.DroppedByReflectionRule += triangles;
            return;
        }

        var positions = new Vector3[primitive.Vertices.Count];
        for (var k = 0; k < positions.Length; k++)
        {
            positions[k] = Vector3.Transform(primitive.Vertices[k].Position, placement);
        }

        var image = material.Image >= 0 ? _images[material.Image] : null;
        var bothSides = _options.DrawsBothSides && material.DoubleSided;
        var up = _projection.UpDirection;
        for (var t = 0; t + 2 < primitive.Indices.Count; t += 3)
        {
            var i0 = primitive.Indices[t];
            var i1 = primitive.Indices[t + 1];
            var i2 = primitive.Indices[t + 2];
            if ((uint)i0 >= (uint)positions.Length || (uint)i1 >= (uint)positions.Length ||
                (uint)i2 >= (uint)positions.Length)
            {
                _census.DroppedByFacing++;
                continue;
            }

            if (!TopDownFacing.FacesUp(positions[i0], positions[i1], positions[i2], sign, up, bothSides))
            {
                _census.DroppedByFacing++;
                continue;
            }

            var triangle = Triangle(primitive, materialIndex, i0, i1, i2, positions, laidBillboard);
            if (_options.TiePriority is { } priority)
            {
                var (duDx, duDy, dvDx, dvDy) = triangle.Gradients();
                triangle = triangle with
                {
                    TiePriority = priority(new TopDownTriangleTraits(material.Name, triangle.IsHorizontal, duDx, duDy,
                        dvDx, dvDy))
                };
            }

            if (TopDownRasterizer.IsMinified(triangle, image, _options.Ladder.FinestPixelsPerUnit))
            {
                _census.MinifiedTriangles++;
            }

            if (TopDownSurfaceSet.LeavesLadder(triangle, _options.Ladder))
            {
                if (laidBillboard)
                {
                    _census.LaidBillboardTrianglesOutsideLadder++;
                }
                else
                {
                    _census.TrianglesOutsideLadder++;
                }
            }

            _triangles.Add(triangle);
            _census.TrianglesKept++;
            _census.Material(material.Name).Triangles++;
        }
    }

    private TopDownTriangle Triangle(ScenePrimitive primitive, int materialIndex, int i0, int i1, int i2,
        Vector3[] positions, bool laidBillboard)
    {
        var a = _projection.ToMap(positions[i0]);
        var b = _projection.ToMap(positions[i1]);
        var c = _projection.ToMap(positions[i2]);
        var material = _materials[materialIndex];
        var (u0, v0) = Texture(primitive.Vertices[i0], material);
        var (u1, v1) = Texture(primitive.Vertices[i1], material);
        var (u2, v2) = Texture(primitive.Vertices[i2], material);
        var colorA = primitive.Vertices[i0].Color;
        var colorB = primitive.Vertices[i1].Color;
        var colorC = primitive.Vertices[i2].Color;
        var colors = -1;
        if (!colorA.Equals(Vector4.One) || !colorB.Equals(Vector4.One) || !colorC.Equals(Vector4.One))
        {
            _colors.Add((colorA, colorB, colorC));
            colors = _colors.Count - 1;
        }

        return new TopDownTriangle(a.X, a.Y, b.X, b.Y, c.X, c.Y, _projection.Height(positions[i0]),
            _projection.Height(positions[i1]), _projection.Height(positions[i2]), u0, v0, u1, v1, u2, v2, materialIndex,
            colors, 0, laidBillboard);
    }

    /// <summary>A vertex's texture coordinates through the material's binding transform (identity without one).</summary>
    private static (double U, double V) Texture(SceneVertex vertex, TopDownMaterial material)
    {
        var uv = material.TextureTransform is { } matrix ? Vector2.Transform(vertex.TexCoord, matrix) : vertex.TexCoord;
        return (uv.X, uv.Y);
    }

    /// <summary>The set material of a document material, created on first use.</summary>
    private int Material(ModelDocument document, int? index, Dictionary<int, int> materials,
        Dictionary<int, int> images)
    {
        var key = index is { } value && value >= 0 && value < document.Materials.Count ? value : -1;
        if (materials.TryGetValue(key, out var known))
        {
            return known;
        }

        TopDownMaterial material;
        if (key < 0)
        {
            material = new TopDownMaterial(DefaultMaterialName, SceneAlphaMode.Opaque, 0.5f, Vector4.One, -1,
                SceneTextureWrap.Repeat, SceneTextureWrap.Repeat, false, TopDownVertexColors.Gltf);
        }
        else
        {
            material = Convert(document, document.Materials[key], images);
        }

        _materials.Add(material);
        materials.Add(key, _materials.Count - 1);
        return _materials.Count - 1;
    }

    private TopDownMaterial Convert(ModelDocument document, SceneMaterial source, Dictionary<int, int> images)
    {
        var image = -1;
        var wrapU = SceneTextureWrap.Repeat;
        var wrapV = SceneTextureWrap.Repeat;
        if (source.Texture is { } binding)
        {
            if (binding.EffectiveTextureCoordinateSet != 0)
            {
                _census.OtherCoordinateSetMaterials++;
            }
            else
            {
                image = Image(document, binding.ImageIndex, images);
                if (binding.SamplerIndex >= 0 && binding.SamplerIndex < document.Samplers.Count)
                {
                    var sampler = document.Samplers[binding.SamplerIndex];
                    wrapU = sampler.WrapU;
                    wrapV = sampler.WrapV;
                }
            }
        }

        if (source.Layers.Count > 0)
        {
            _census.LayeredMaterials++;
        }

        var vertexColors = TopDownVertexColors.Gltf;
        if (source.RenderState?.VertexColorUse is { } use)
        {
            _census.RoutedVertexColorMaterials++;
            vertexColors = new TopDownVertexColors(use.Source == SceneVertexColorSource.AmbientDiffuse,
                use.UseAlphaForOpacity, use.NeutralScale);
        }

        Matrix3x2? transform = null;
        if (image >= 0 && source.Texture?.Transform is { } textureTransform)
        {
            try
            {
                transform = textureTransform.ToMatrix();
            }
            catch (InvalidDataException)
            {
                // A transform with a non-finite parameter maps nothing: the material paints its factor, counted.
                image = -1;
                _census.UndecodedImages++;
            }
        }

        return new TopDownMaterial(source.Name, source.AlphaMode, source.AlphaCutoff, source.BaseColor, image, wrapU,
            wrapV, source.DoubleSided, vertexColors)
        {
            TextureTransform = transform
        };
    }

    /// <summary>The set image of a document image, decoded on first use; -1 when it does not decode.</summary>
    private int Image(ModelDocument document, int index, Dictionary<int, int> images)
    {
        if (images.TryGetValue(index, out var known))
        {
            return known;
        }

        TopDownImage? decoded = null;
        if (index >= 0 && index < document.Images.Count && document.Images[index].Source is null)
        {
            try
            {
                decoded = TopDownImage.Decode(document.Images[index].LegacyContent);
            }
            catch (InvalidDataException)
            {
                decoded = null;
            }
        }

        if (decoded is null)
        {
            _census.UndecodedImages++;
        }

        _images.Add(decoded);
        images.Add(index, _images.Count - 1);
        return _images.Count - 1;
    }
}
