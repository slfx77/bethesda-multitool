using System.Numerics;
using BethesdaMultitool.Core.Formats.VanBuren;
using BethesdaMultitool.Core.Rendering.TopDown;
using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Worlds.VanBuren;

/// <summary>
///     A level's own geometry and its placed objects as model documents: triangles in the 3D view's frame, one
///     primitive for each material, and for a level two layer sets with the surfaces the game shows and hides with a
///     roof.
/// </summary>
/// <remarks>
///     <para>
///         <b>Frame.</b> The stored world is left-handed with Y up and clockwise fronts. A document exchanges Y and Z,
///         which makes it right-handed with Z up, and exchanges each triangle's last two corners, which keeps its
///         front.
///     </para>
///     <para>
///         <b>Light.</b> Nothing is baked into a picture: the light map stays a texture of its own on the second
///         coordinate, and the vertex color holds the rest of the product, so the draw route multiplies per pixel as
///         the game does (<see cref="VanBurenLevelShading" />). The vertex color is white where the shader reads the
///         light map alone, else the stored color. An object has no light map, and its stored color is multiplied by
///         the map's color, which the level's own surfaces do not take (<see cref="VanBurenShader" />); the lights that
///         objects carry are not drawn.
///     </para>
///     <para>
///         <b>Buildings.</b> The game hides the roof of the building somebody stands in, shows the surfaces cut open
///         under it and fades its walls to 40%. All roofs are one layer set here and all cutaways another, so a level
///         opens as the game loads it, with every roof on; the walls stay solid in either state.
///     </para>
/// </remarks>
internal static class VanBurenWorldSceneModel
{
    /// <summary>The format id of a level's document.</summary>
    public const string LevelFormat = "bmt.van-buren.level";

    /// <summary>The format id of an object's document.</summary>
    public const string ObjectFormat = "bmt.van-buren.object";

    /// <summary>The layer set of the roofs, on when a level opens.</summary>
    public const string RoofSet = "van-buren.roofs";

    /// <summary>The layer set of the surfaces that stand in for a hidden roof, off when a level opens.</summary>
    public const string CutawaySet = "van-buren.cutaways";

    /// <summary>The kind both layer sets state.</summary>
    public const string LayerKind = "bmt.van-buren.building";

    /// <summary>What a triangle belongs to, in the order of the document's nodes after the root.</summary>
    private enum Part
    {
        Surfaces,
        Roofs,
        Cutaways
    }

    /// <summary>Builds the document of a level.</summary>
    /// <param name="level">The level, which has a scene.</param>
    /// <param name="pictures">Its pictures (<see cref="VanBurenWorldLevel.Pictures" />).</param>
    /// <param name="cancellationToken">Cancels the build.</param>
    /// <returns>The document.</returns>
    /// <exception cref="ArgumentException">The level has no scene.</exception>
    public static ModelDocument Level(VanBurenWorldLevel level, TopDownImage?[] pictures,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(level);
        ArgumentNullException.ThrowIfNull(pictures);
        if (level.Scene is not { } scene)
        {
            throw new ArgumentException(level.File.Stem + " has no scene to draw.", nameof(level));
        }

        var gathered = new Gathered(new VanBurenSceneMaterialList(pictures, scene.TextureNames),
            VanBurenVertexLight.White);
        var shaders = scene.Materials.Select(static material => VanBurenShader.Of(material.Shader)).ToArray();
        foreach (var leaf in scene.Leaves)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var vertices = scene.Buffers[leaf.Buffer];
            foreach (var run in leaf.Runs)
            {
                var shader = shaders[run.Material];
                if (!shader.Drawn)
                {
                    continue;
                }

                var (picture, page) = VanBurenWorldLevel.PicturesOf(scene, shader, run, pictures);
                for (var at = run.Start; at < run.Start + run.Count; at += 3)
                {
                    var flags = new VanBurenSurfaceFlags(leaf.Flags[at / 3]);
                    if (PartOf(flags) is not { } part)
                    {
                        continue;
                    }

                    var primitive = gathered.Primitive(part, shader, scene.Materials[run.Material].Blended,
                        flags.TwoSided, picture, page);
                    // The last two corners change places, as the remarks say.
                    Add(primitive, leaf.Buffer, leaf.Indices[at], vertices);
                    Add(primitive, leaf.Buffer, leaf.Indices[at + 2], vertices);
                    Add(primitive, leaf.Buffer, leaf.Indices[at + 1], vertices);
                }
            }
        }

        return gathered.ToDocument(LevelFormat, VanBurenWorldCatalogBuilder.Label(level.File.Stem), level.EntryId,
        [
            new SceneLayerSet(RoofSet, "Roofs", [1 + (int)Part.Roofs], true, LayerKind),
            new SceneLayerSet(CutawaySet, "Surfaces shown when a roof is off", [1 + (int)Part.Cutaways], false,
                LayerKind)
        ], cancellationToken);
    }

    /// <summary>Builds the document of a placed object.</summary>
    /// <param name="placed">The object.</param>
    /// <param name="identity">The document's source identity.</param>
    /// <param name="light">The light where it stands (<see cref="VanBurenWorldLevel.LightOn" />).</param>
    /// <param name="readPicture">Reads the picture a texture name means, or returns null.</param>
    /// <param name="cancellationToken">Cancels the build.</param>
    /// <returns>The document, or null when the game draws none of the model.</returns>
    public static ModelDocument? Object(VanBurenWorldPlacedModel placed, string identity, VanBurenVertexLight light,
        Func<string, TopDownImage?> readPicture, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(placed);
        ArgumentNullException.ThrowIfNull(light);
        ArgumentNullException.ThrowIfNull(readPicture);
        var meshes = placed.Meshes;
        var names = meshes.SelectMany(static mesh => mesh.Groups)
            .SelectMany(static group => group.Textures.Take(1)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var pictures = names.ConvertAll(name => readPicture(name));
        var gathered = new Gathered(new VanBurenSceneMaterialList(pictures, names), light);
        for (var mesh = 0; mesh < meshes.Count; mesh++)
        {
            var vertices = meshes[mesh].Vertices;
            foreach (var group in meshes[mesh].Groups)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var shader = VanBurenShader.Of(group.Shader);
                if (!shader.Drawn || group.Indices.Length == 0)
                {
                    continue;
                }

                var picture = shader.Textured && group.Textures.Count > 0
                    ? names.FindIndex(name => name.Equals(group.Textures[0], StringComparison.OrdinalIgnoreCase))
                    : -1;
                var primitive = gathered.Primitive(Part.Surfaces, shader,
                    group.BlendState.Equals("ALPHABLEND", StringComparison.OrdinalIgnoreCase), group.TwoSided,
                    picture >= 0 && pictures[picture] is null ? -1 : picture, -1);
                for (var at = 0; at + 2 < group.Indices.Length; at += 3)
                {
                    Add(primitive, mesh, group.Indices[at], vertices);
                    Add(primitive, mesh, group.Indices[at + 2], vertices);
                    Add(primitive, mesh, group.Indices[at + 1], vertices);
                }
            }
        }

        return gathered.Empty
            ? null
            : gathered.ToDocument(ObjectFormat, placed.Model, identity, [], cancellationToken);
    }

    /// <summary>
    ///     Which part a triangle belongs to, or null for one the game never shows: a cutaway that is also a roof is
    ///     hidden at load and goes when the building opens.
    /// </summary>
    private static Part? PartOf(VanBurenSurfaceFlags flags)
    {
        if (flags.Cutaway)
        {
            return flags.Roof ? null : Part.Cutaways;
        }

        return flags.Roof ? Part.Roofs : Part.Surfaces;
    }

    private static void Add(VanBurenScenePrimitive primitive, int buffer, int index, VanBurenSceneVertex[] vertices)
    {
        var vertex = vertices[index];
        var color = new Vector4((vertex.Color >> 16) & 0xFF, (vertex.Color >> 8) & 0xFF, vertex.Color & 0xFF,
            vertex.Color >> 24) / 255f;
        primitive.Add(buffer, index,
            new VanBurenSceneCorner(vertex.Position, vertex.Normal, color, vertex.Texture, vertex.Light));
    }

    private static void Add(VanBurenScenePrimitive primitive, int mesh, int index,
        IReadOnlyList<VanBurenB3DVertex> vertices)
    {
        var vertex = vertices[index];
        primitive.Add(mesh, index,
            new VanBurenSceneCorner(vertex.Position, vertex.Normal, vertex.Colour, vertex.TexCoord, default));
    }

    /// <summary>What keeps two triangles out of one primitive.</summary>
    private readonly record struct Key(Part Part, int Material, bool VertexLight, bool VertexAlpha);

    /// <summary>The primitives of a document, by what sets them apart.</summary>
    private sealed class Gathered(VanBurenSceneMaterialList materials, VanBurenVertexLight light)
    {
        private readonly Dictionary<Key, VanBurenScenePrimitive> _primitives = [];

        public bool Empty => _primitives.Count == 0;

        public VanBurenScenePrimitive Primitive(Part part, VanBurenShader shader, bool blended, bool twoSided,
            int picture, int page)
        {
            var key = new Key(part, materials.Add(shader, blended, twoSided, picture, page),
                page < 0 || !shader.BakedAlone,
                (blended || shader.AlphaTested) && shader.Alpha != VanBurenAlphaSource.Texture);
            if (!_primitives.TryGetValue(key, out var primitive))
            {
                primitive = new VanBurenScenePrimitive(key.VertexLight ? light : null, key.VertexAlpha);
                _primitives.Add(key, primitive);
            }

            return primitive;
        }

        /// <summary>The document: a root with one node for each part; a part without triangles has no mesh.</summary>
        public ModelDocument ToDocument(string format, string name, string identity,
            IReadOnlyList<SceneLayerSet> layerSets, CancellationToken cancellationToken)
        {
            var meshes = new List<SceneMesh>();
            var nodes = new List<SceneNode>
            {
                new(name, Matrix4x4.Identity, [1, 2, 3]) { Role = SceneNodeRole.Transform }
            };
            foreach (var part in Enum.GetValues<Part>())
            {
                var label = part.ToString().ToLowerInvariant();
                var members = _primitives.Where(pair => pair.Key.Part == part).ToArray();
                int? mesh = members.Length > 0 ? meshes.Count : null;
                if (mesh is not null)
                {
                    meshes.Add(new SceneMesh(label,
                    [
                        .. members.Select(pair =>
                            pair.Value.ToScene(materials.Materials[pair.Key.Material], pair.Key.Material))
                    ]));
                }

                nodes.Add(new SceneNode(label, Matrix4x4.Identity, meshIndex: mesh)
                {
                    Role = SceneNodeRole.Transform
                });
            }

            return new ModelDocument(format, name, [new SceneDefinition(name, [0])], nodes, meshes,
                materials.Materials, materials.Images(cancellationToken), VanBurenSceneMaterialList.Samplers,
                sourceIdentity: identity, units: VanBurenWorldFrame.DocumentUnits,
                sourceBasis: VanBurenWorldFrame.Basis, layerSets: layerSets);
        }
    }
}
