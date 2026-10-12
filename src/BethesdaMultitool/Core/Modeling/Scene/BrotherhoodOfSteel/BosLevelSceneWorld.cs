using System.Globalization;
using System.Numerics;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Core.Modeling.Scene.BrotherhoodOfSteel;

/// <summary>
///     Builds a level's world document (BoS level plan, slice S4, "World document"), which the composition places once at
///     identity (<see cref="BosLevelSceneComposition" />).
/// </summary>
/// <remarks>
///     <para>
///         Nodes: node 0 is the level root; under it, in element order, one node per drawn element
///         (<c>element:&lt;i&gt;</c>, transform [R | R p / 4], <see cref="BosLevelSceneUnits.ElementMatrix" />) or water
///         element (<c>water:&lt;i&gt;</c>, <see cref="BosLevelSceneUnits.WaterMatrix" />), then the <c>markers</c> node
///         holding one non-drawing Marker node per placement that is a position (<c>placement:&lt;k&gt;</c>,
///         <see cref="BosLevelSceneFormat.MarkerRule" />).
///     </para>
///     <para>
///         Meshes and materials: every drawn element has its own mesh (one primitive) and, when textured, its own material
///         and image (each descriptor is used by one element, spec 4.2); untextured elements share one untextured material;
///         water elements share one unit-quad mesh and one blend material. Each distinct packet is decoded once and its
///         arrays built once per texture size (<see cref="BosLevelSceneGeometry" />); every element that names it copies
///         them into its primitive. All materials are double-sided and lit (metallic 0, roughness 1); element materials are
///         opaque (alpha meaning not established, spec 17.2), the water's is blended.
///     </para>
/// </remarks>
internal static class BosLevelSceneWorld
{
    /// <summary>The material name every untextured element shares.</summary>
    public const string UntexturedMaterialName = "untextured";

    /// <summary>The water material's and the water quad mesh's name.</summary>
    public const string WaterName = "water";

    /// <summary>The name of the node holding every marker.</summary>
    public const string MarkersNodeName = "markers";

    /// <summary>The unit water quad, in the z = 0 plane, counter-clockwise seen from +Z: u along +X, v along +Y (Assumed).</summary>
    private static readonly SceneVertex[] WaterQuad =
    [
        new(Vector3.Zero, Vector3.UnitZ, Vector4.One, Vector2.Zero),
        new(Vector3.UnitX, Vector3.UnitZ, Vector4.One, Vector2.UnitX),
        new(new Vector3(1f, 1f, 0f), Vector3.UnitZ, Vector4.One, Vector2.One),
        new(Vector3.UnitY, Vector3.UnitZ, Vector4.One, Vector2.UnitY)
    ];

    /// <summary>The water quad's two triangles, counter-clockwise seen from +Z.</summary>
    private static readonly int[] WaterIndices = [0, 1, 2, 0, 2, 3];

    /// <summary>The name of an element's node, mesh and material.</summary>
    /// <param name="index">The element index.</param>
    /// <returns><c>element:&lt;index&gt;</c>.</returns>
    public static string ElementName(int index)
    {
        return "element:" + index.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>The name of a water element's node.</summary>
    /// <param name="index">The element index.</param>
    /// <returns><c>water:&lt;index&gt;</c>.</returns>
    public static string WaterNodeName(int index)
    {
        return "water:" + index.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>The name of a placement's marker node.</summary>
    /// <param name="index">The placement index.</param>
    /// <returns><c>placement:&lt;index&gt;</c>.</returns>
    public static string PlacementName(int index)
    {
        return "placement:" + index.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>Builds the world document (see the type remarks).</summary>
    /// <param name="inputs">The loaded level.</param>
    /// <param name="purpose">The read's purpose (an inspection read decodes no pixel).</param>
    /// <param name="codec">Every pixel operation.</param>
    /// <param name="cancellationToken">Cancels the build.</param>
    /// <returns>The world document and what went into it.</returns>
    public static BosLevelSceneWorldResult Build(BosLevelSceneInputs inputs, ModelReadPurpose purpose,
        IBosLevelSceneTextureCodec codec, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        ArgumentNullException.ThrowIfNull(codec);
        var world = inputs.Level.World;
        var state = new BuildState(new BosLevelSceneTextures(inputs, purpose, codec, cancellationToken));
        state.Nodes.Add(new SceneNode(inputs.Name, Matrix4x4.Identity));
        var outcomes = new List<BosLevelSceneElementOutcome>(world.Elements.Count);
        foreach (var element in world.Elements)
        {
            cancellationToken.ThrowIfCancellationRequested();
            outcomes.Add(element.IsWater ? AddWater(state, element) : AddElement(state, world, element));
        }

        var markersNode = state.Nodes.Count;
        state.Nodes.Add(new SceneNode(MarkersNodeName, Matrix4x4.Identity));
        var placementNodes = new Dictionary<int, int>();
        var markerChildren = new List<int>();
        foreach (var placement in inputs.Placements?.Entries ?? [])
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!placement.IsPosition)
            {
                continue;
            }

            placementNodes.Add(placement.Index, state.Nodes.Count);
            markerChildren.Add(state.Nodes.Count);
            state.Nodes.Add(new SceneNode(PlacementName(placement.Index), BosLevelSceneUnits.MarkerMatrix(placement))
            {
                Role = SceneNodeRole.Marker
            });
        }

        state.Nodes[markersNode] = new SceneNode(MarkersNodeName, Matrix4x4.Identity, markerChildren)
        {
            Role = SceneNodeRole.Transform
        };
        state.RootChildren.Add(markersNode);
        state.Nodes[0] = new SceneNode(inputs.Name, Matrix4x4.Identity, state.RootChildren)
        {
            Role = SceneNodeRole.Transform
        };
        var document = new ModelDocument(BosLevelSceneFormat.WorldFormatId, inputs.Name,
            [new SceneDefinition(inputs.Name, [0])], state.Nodes, state.Meshes, state.Materials,
            state.Textures.Images, BosLevelSceneTextures.Samplers, units: BosLevelSceneUnits.Units,
            sourceBasis: BosLevelSceneUnits.Basis, palettes: state.Textures.Palettes);
        return new BosLevelSceneWorldResult
        {
            Document = document,
            Elements = outcomes,
            Packets = state.Packets,
            Arrays = state.Arrays,
            MarkersNode = markersNode,
            PlacementNodes = placementNodes,
            Textures = state.Textures,
            WaterImage = state.WaterImage,
            WaterReason = state.WaterReason
        };
    }

    /// <summary>One drawable element: its node, mesh and material, or why it is not drawn.</summary>
    private static BosLevelSceneElementOutcome AddElement(BuildState state, BosWorldFile world, BosWorldElement element)
    {
        var packet = state.Packet(world, element);
        if (packet.Problem is { } problem)
        {
            return new BosLevelSceneElementOutcome
            {
                Element = element.Index,
                Kind = BosLevelSceneElementKind.Refused,
                Packet = packet,
                Reason = "the packet does not decode: " + problem
            };
        }

        var texture = state.Textures.Bind(element);
        var key = (packet.Offset, texture.Width, texture.Height);
        if (!state.Arrays.TryGetValue(key, out var arrays))
        {
            arrays = BosLevelSceneGeometry.BuildMesh(packet, texture.Width, texture.Height);
            state.Arrays.Add(key, arrays);
        }

        if (arrays.Triangles == 0)
        {
            return new BosLevelSceneElementOutcome
            {
                Element = element.Index,
                Kind = BosLevelSceneElementKind.Refused,
                Packet = packet,
                Arrays = arrays,
                Texture = texture,
                Reason = "the packet keeps no triangle (every drawn strip triangle repeats a pool vertex)"
            };
        }

        state.Charge(arrays.Vertices.Length);
        var name = ElementName(element.Index);
        int material;
        if (texture.ImageIndex is { } image)
        {
            state.Materials.Add(Material(name, image, SceneAlphaMode.Opaque));
            material = state.Materials.Count - 1;
        }
        else
        {
            material = state.UntexturedMaterial();
        }

        state.Meshes.Add(new SceneMesh(name, [
            new ScenePrimitive(name, arrays.Vertices, arrays.Indices, material)
            {
                NormalProvenance = arrays.NormalProvenance
            }
        ]));
        var node = state.Nodes.Count;
        state.Nodes.Add(new SceneNode(name, BosLevelSceneUnits.ElementMatrix(element), meshIndex: state.Meshes.Count - 1)
        {
            Role = SceneNodeRole.Transform
        });
        state.RootChildren.Add(node);
        return new BosLevelSceneElementOutcome
        {
            Element = element.Index,
            Kind = texture.ImageIndex is null ? BosLevelSceneElementKind.Untextured : BosLevelSceneElementKind.Textured,
            Node = node,
            Mesh = state.Meshes.Count - 1,
            Material = material,
            Reason = texture.UntexturedReason,
            Packet = packet,
            Arrays = arrays,
            Texture = texture
        };
    }

    /// <summary>One water element: a flat quad over its square (<see cref="BosLevelSceneFormat.WaterRule" />).</summary>
    private static BosLevelSceneElementOutcome AddWater(BuildState state, BosWorldElement element)
    {
        var square = BosLevelSceneWaterSquare.Of(element);
        if (square.Side <= 0)
        {
            return new BosLevelSceneElementOutcome
            {
                Element = element.Index,
                Kind = BosLevelSceneElementKind.Refused,
                Water = square,
                Reason = string.Create(CultureInfo.InvariantCulture,
                    $"the water square's side round(maxX - minX) is {square.Side}, so it covers nothing")
            };
        }

        state.Charge(WaterQuad.Length);
        var (mesh, material) = state.Water();
        var node = state.Nodes.Count;
        state.Nodes.Add(new SceneNode(WaterNodeName(element.Index),
            BosLevelSceneUnits.WaterMatrix(square.CornerX, square.CornerY, square.Side, square.Height), meshIndex: mesh)
        {
            Role = SceneNodeRole.Transform
        });
        state.RootChildren.Add(node);
        return new BosLevelSceneElementOutcome
        {
            Element = element.Index,
            Kind = BosLevelSceneElementKind.Water,
            Node = node,
            Mesh = mesh,
            Material = material,
            Water = square,
            Reason = state.WaterReason
        };
    }

    /// <summary>A double-sided, lit material (metallic 0, roughness 1), white, bound to an image or none.</summary>
    private static SceneMaterial Material(string name, int? image, SceneAlphaMode alphaMode)
    {
        var texture = image is { } index ? new SceneTextureBinding(index, 0) : (SceneTextureBinding?)null;
        return new SceneMaterial(name, Vector4.One, texture, alphaMode, 0.5f, doubleSided: true, unlit: false)
        {
            LightingModel = SceneLightingModel.MetallicRoughness,
            MetallicFactor = 0f,
            RoughnessFactor = 1f
        };
    }

    /// <summary>The collections one build fills and the shared rows it creates on first need.</summary>
    private sealed class BuildState(BosLevelSceneTextures textures)
    {
        private int? _untextured;
        private (int Mesh, int Material)? _water;

        public BosLevelSceneTextures Textures { get; } = textures;

        public List<SceneNode> Nodes { get; } = [];

        public List<SceneMesh> Meshes { get; } = [];

        public List<SceneMaterial> Materials { get; } = [];

        public List<int> RootChildren { get; } = [];

        public Dictionary<int, BosLevelScenePacket> Packets { get; } = new();

        public Dictionary<(int Offset, int Width, int Height), BosLevelScenePacketMesh> Arrays { get; } = new();

        public int? WaterImage { get; private set; }

        /// <summary>Vertices the drawn elements' primitives hold so far, within <see cref="BosLevelSceneFormat.MaximumVertices" />.</summary>
        public long Vertices { get; private set; }

        public string? WaterReason { get; private set; }

        /// <summary>The decoded packet of a drawable element, decoded once per distinct offset.</summary>
        public BosLevelScenePacket Packet(BosWorldFile world, BosWorldElement element)
        {
            var offset = (int)element.PayloadOffset;
            if (!Packets.TryGetValue(offset, out var packet))
            {
                packet = BosLevelSceneGeometry.Decode(world.Section.Span,
                    new BosPs2WorldPacket(offset, (int)element.Word08));
                Packets.Add(offset, packet);
            }

            return packet;
        }

        /// <summary>Counts one drawn element's vertices against the level's budget.</summary>
        /// <exception cref="NotSupportedException">The level passes <see cref="BosLevelSceneFormat.MaximumVertices" />.</exception>
        public void Charge(int vertices)
        {
            Vertices += vertices;
            if (Vertices > BosLevelSceneFormat.MaximumVertices)
            {
                throw new NotSupportedException(string.Create(CultureInfo.InvariantCulture,
                    $"The level's world document would hold more than {BosLevelSceneFormat.MaximumVertices} vertices."));
            }
        }

        /// <summary>The shared untextured material, created on first need.</summary>
        public int UntexturedMaterial()
        {
            if (_untextured is not { } index)
            {
                Materials.Add(Material(UntexturedMaterialName, null, SceneAlphaMode.Opaque));
                index = Materials.Count - 1;
                _untextured = index;
            }

            return index;
        }

        /// <summary>The shared water quad mesh and blend material, created on first need.</summary>
        public (int Mesh, int Material) Water()
        {
            if (_water is { } known)
            {
                return known;
            }

            var (image, reason) = Textures.Water();
            WaterImage = image;
            WaterReason = reason;
            Materials.Add(Material(WaterName, image, SceneAlphaMode.Blend));
            var material = Materials.Count - 1;
            Meshes.Add(new SceneMesh(WaterName, [new ScenePrimitive(WaterName, WaterQuad, WaterIndices, material)]));
            _water = (Meshes.Count - 1, material);
            return _water.Value;
        }
    }
}
