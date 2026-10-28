using System.Globalization;
using System.Numerics;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Core.Modeling.Scene.BrotherhoodOfSteel;

/// <summary>
///     Builds a level's world document (BoS level plan, slices S4 and S5, "World document"), on either console, which the
///     composition places once at identity (<see cref="BosLevelSceneComposition" />).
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
///         Meshes and materials: every drawn element has its own mesh and, when textured, its own material and image (each
///         descriptor is used by one element, spec 4.2; 0 of the 79,449 PS2 and 76,342 Xbox textured elements share one,
///         S10 census_records.py); untextured elements share one untextured material; water elements share one unit-quad
///         mesh and one blend material. Each distinct PS2 packet or Xbox mesh record is decoded once and its arrays built
///         once per texture size (<see cref="BosLevelSceneGeometry" />); every element that names it copies them into its
///         primitive. All materials are double-sided and lit (metallic 0, roughness 1).
///     </para>
///     <para>
///         Alpha (slice S10, V-ALPHA; <see cref="BosLevelSceneFormat.AlphaRowsNote" />): an element's flags choose its
///         class (<see cref="BosWorldAlpha.Classify" />) and the level's Af (<see cref="BosLevelAmbient" />) the lowering
///         <see cref="BosLevelSceneTextures" /> bakes into its image: a cutout (flag 0x400) draws with a MASK material,
///         cutoff <see cref="BosLevelSceneFormat.CutoutCutoff" />, over its coverage tRNS; a plain element and a flag-0x10
///         element draw OPAQUE. A PS2 flag-0x10 element whose packet draws batches under the plain darkening (program 70
///         under ALPHA_1 = 2, the batches after its mid-packet FLUSH, <see cref="BosLevelScenePacket.DarkeningBatches" />)
///         gets a second primitive of exactly those batches' triangles, bound to a second, darkened image through a
///         second OPAQUE material (<c>element:&lt;i&gt;/darkened</c>): exact, since a batch's triangles and vertices form
///         one run of the arrays (<see cref="BosLevelSceneStripRange" />). An Xbox element is one mesh record, drawn whole
///         by its class (the Xbox draws a flag-0x10 element whole with refworld.xpu, V-ALPHA).
///     </para>
///     <para>
///         Vertex lighting (slice S11, V-LIGHT; <see cref="BosLevelSceneLighting" />): every drawable element's pool
///         vertices get their color Cf from the level's static light set before its texture is bound; the image bakes it
///         (<see cref="BosLevelSceneTextures" />: a palette bake when the element's colors are one, a truecolor bake of
///         its triangles otherwise), and an untextured element carries it as vertex colors: a white texel modulated by Cf,
///         min(255, (255 x Cf) &gt;&gt; 7), as sRGB bytes converted to linear COLOR_0 (the texture such an element binds is
///         not established, <see cref="BosLevelSceneFormat.LightBakeRuleId" />). Elements sharing a packet still share its
///         arrays: the colors are per element, in the image or in the untextured element's own vertex copy.
///     </para>
///     <para>
///         Lighting surface (bos-map-layers, design 3.A.8; <see cref="BosLevelSceneSurface.Lighting" />): the same elements,
///         nodes and arrays, but every drawable element one primitive of its kept triangles bound to one shared untextured,
///         white, OPAQUE, unlit material (<see cref="LightingMaterialName" />) with COLOR_0 the sRGB-to-linear transfer of Cf /
///         255 (<see cref="LightingTexel" />), so the 2D map's lighting layer shows Cf itself, 0x80 as code 128 and the GS's
///         overbright range above it (the textured route's <see cref="WhiteTexel" /> clamps at 1.0); no water node, no image,
///         sampler or palette (a cutout's holes are filled: no texel is read, stated in the layer's note).
///     </para>
///     <para>
///         The console is the level's (<see cref="BosLevel.Platform" />, chosen from content by the S1 loader): a PS2
///         element names a VIF packet (spec 6), an Xbox element a 16-byte mesh record and its vertex block and strip
///         (spec 7); placement, texture binding, water and markers are the same on both.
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

    /// <summary>The one material every element of a lighting-surface document shares (<see cref="BosLevelSceneSurface.Lighting" />).</summary>
    public const string LightingMaterialName = "bos.lighting";

    /// <summary>Why a water element has no node in a lighting-surface document.</summary>
    public const string LightingWaterReason = "the lighting surface leaves water out: S11 gives a water square no vertex color";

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
    /// <param name="surface">What the elements carry: the textured surfaces (the default) or the lighting alone.</param>
    /// <returns>The world document and what went into it.</returns>
    public static BosLevelSceneWorldResult Build(BosLevelSceneInputs inputs, ModelReadPurpose purpose,
        IBosLevelSceneTextureCodec codec, CancellationToken cancellationToken,
        BosLevelSceneSurface surface = BosLevelSceneSurface.Textured)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        ArgumentNullException.ThrowIfNull(codec);
        var world = inputs.Level.World;
        var textures = new BosLevelSceneTextures(inputs, purpose, codec, cancellationToken);
        var state = new BuildState(textures, BosLevelSceneLighting.Build(inputs, textures.Ambient), surface);
        state.Nodes.Add(new SceneNode(inputs.Name, Matrix4x4.Identity));
        var outcomes = new List<BosLevelSceneElementOutcome>(world.Elements.Count);
        foreach (var element in world.Elements)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!element.IsWater)
            {
                outcomes.Add(AddElement(state, world, element));
            }
            else if (surface == BosLevelSceneSurface.Lighting)
            {
                outcomes.Add(LightingWater(element));
            }
            else
            {
                outcomes.Add(AddWater(state, element));
            }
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
        var lighting = surface == BosLevelSceneSurface.Lighting;
        var document = new ModelDocument(BosLevelSceneFormat.WorldFormatId, inputs.Name,
            [new SceneDefinition(inputs.Name, [0])], state.Nodes, state.Meshes, state.Materials,
            lighting ? [] : state.Textures.Images, lighting ? [] : BosLevelSceneTextures.Samplers,
            units: BosLevelSceneUnits.Units, sourceBasis: BosLevelSceneUnits.Basis,
            palettes: lighting ? [] : state.Textures.Palettes);
        return new BosLevelSceneWorldResult
        {
            Document = document,
            Elements = outcomes,
            Packets = state.Packets,
            MeshRecords = state.MeshRecords,
            Arrays = state.Arrays,
            MarkersNode = markersNode,
            PlacementNodes = placementNodes,
            Textures = state.Textures,
            Lighting = state.Lighting,
            WaterImage = state.WaterImage,
            WaterReason = state.WaterReason
        };
    }

    /// <summary>One drawable element: its node, mesh and material, or why it is not drawn.</summary>
    private static BosLevelSceneElementOutcome AddElement(BuildState state, BosWorldFile world, BosWorldElement element)
    {
        BosLevelScenePacket? packet = null;
        BosLevelSceneMeshRecord? record = null;
        string? problem;
        int offset;
        if (world.Platform == BosPlatform.Ps2)
        {
            packet = state.Packet(world, element);
            problem = packet.Problem is { } why ? "the packet does not decode: " + why : null;
            offset = packet.Offset;
        }
        else
        {
            record = state.MeshRecord(world, element);
            problem = record.Problem is { } why ? "the mesh record does not decode: " + why : null;
            offset = record.Offset;
        }

        if (problem is not null)
        {
            return new BosLevelSceneElementOutcome
            {
                Element = element.Index,
                Kind = BosLevelSceneElementKind.Refused,
                Packet = packet,
                MeshRecord = record,
                Reason = problem
            };
        }

        List<int> darkening = packet is not null &&
                              BosWorldAlpha.Classify(element.Flags) == BosWorldAlphaClass.Environment
            ? packet.DarkeningBatches()
            : [];
        var darkeningTriangles = darkening.Sum(batch => packet!.Batches[batch].Strip.Triangles.Count);
        var light = state.Lighting.Light(element, packet, record);
        var texture = state.Textures.Bind(element, light, darkeningTriangles > 0 ? darkening : [],
            (width, height) => state.ArraysOf(offset, packet, record, width, height));
        var arrays = state.ArraysOf(offset, packet, record, texture.Width, texture.Height);

        if (arrays.Triangles == 0)
        {
            return new BosLevelSceneElementOutcome
            {
                Element = element.Index,
                Kind = BosLevelSceneElementKind.Refused,
                Packet = packet,
                MeshRecord = record,
                Arrays = arrays,
                Texture = texture,
                Light = light,
                Reason = record is null
                    ? "the packet keeps no triangle (every drawn strip triangle repeats a pool vertex)"
                    : "the mesh record keeps no triangle (every strip triangle repeats an index)"
            };
        }

        state.Charge(arrays.Vertices.Length);
        if (state.Surface == BosLevelSceneSurface.Lighting)
        {
            return AddLighting(state, element, packet, record, arrays, texture, light);
        }

        var name = ElementName(element.Index);
        int material;
        int? darkeningMaterial = null;
        if (texture.ImageIndex is { } image)
        {
            state.Materials.Add(Material(name, image, AlphaMode(texture.AlphaClass)));
            material = state.Materials.Count - 1;
            if (texture.DarkeningImageIndex is { } darkened)
            {
                state.Materials.Add(Material(name + BosLevelSceneTextures.DarkeningSuffix, darkened,
                    SceneAlphaMode.Opaque));
                darkeningMaterial = state.Materials.Count - 1;
            }
        }
        else
        {
            material = state.UntexturedMaterial();
        }

        var vertices = texture.ImageIndex is null ? VertexColors(arrays, light) : arrays.Vertices;
        List<ScenePrimitive> primitives = darkeningMaterial is { } second
            ? Split(name, arrays, darkening, material, second)
            :
            [
                new ScenePrimitive(name, vertices, arrays.Indices, material)
                {
                    NormalProvenance = arrays.NormalProvenance
                }
            ];
        state.Meshes.Add(new SceneMesh(name, primitives));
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
            MeshRecord = record,
            Arrays = arrays,
            Texture = texture,
            Light = light,
            LightBake = texture.ImageIndex is null ? BosLevelSceneLightBakeKind.VertexColors : texture.Bake,
            DarkeningBatches = darkening.Count,
            DarkeningTriangles = darkeningTriangles,
            DarkeningMaterial = darkeningMaterial,
            DarkeningNote = DarkeningNote(texture, darkeningTriangles, darkeningMaterial)
        };
    }

    /// <summary>
    ///     A split flag-0x10 element's primitives: the environment batches' triangles (the element's own name and
    ///     material), then the darkening batches' (<c>/darkened</c>, the darkened image's material); a part without a kept
    ///     triangle is left out.
    /// </summary>
    private static List<ScenePrimitive> Split(string name, BosLevelScenePacketMesh arrays, List<int> darkening,
        int material, int darkeningMaterial)
    {
        var darkened = new HashSet<int>(darkening);
        List<int> environment = [.. Enumerable.Range(0, arrays.Strips.Count).Where(strip => !darkened.Contains(strip))];
        var primitives = new List<ScenePrimitive>(2);
        AddPart(primitives, arrays, environment, name, material);
        AddPart(primitives, arrays, darkening, name + BosLevelSceneTextures.DarkeningSuffix, darkeningMaterial);
        return primitives;
    }

    /// <summary>Adds the primitive of the strips named by <paramref name="strips" />, unless they keep no triangle.</summary>
    private static void AddPart(List<ScenePrimitive> primitives, BosLevelScenePacketMesh arrays, List<int> strips,
        string name, int material)
    {
        if (arrays.TrianglesOf(strips) == 0)
        {
            return;
        }

        var (vertices, indices) = arrays.Part(strips);
        primitives.Add(new ScenePrimitive(name, vertices, indices, material)
        {
            NormalProvenance = arrays.NormalProvenance
        });
    }

    /// <summary>
    ///     One drawable element of a lighting-surface document (see the type remarks): one primitive of its kept triangles,
    ///     the shared lighting material, COLOR_0 the element's Cf through <see cref="LightingTexel" />.
    /// </summary>
    private static BosLevelSceneElementOutcome AddLighting(BuildState state, BosWorldElement element,
        BosLevelScenePacket? packet, BosLevelSceneMeshRecord? record, BosLevelScenePacketMesh arrays,
        BosLevelSceneTextureBinding texture, BosLevelSceneElementLight light)
    {
        var name = ElementName(element.Index);
        var material = state.LightingMaterial();
        state.Meshes.Add(new SceneMesh(name,
        [
            new ScenePrimitive(name, LightingColors(arrays, light), arrays.Indices, material)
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
            MeshRecord = record,
            Arrays = arrays,
            Texture = texture,
            Light = light,
            LightBake = BosLevelSceneLightBakeKind.VertexColors
        };
    }

    /// <summary>A water element of a lighting-surface document: no node (<see cref="LightingWaterReason" />).</summary>
    private static BosLevelSceneElementOutcome LightingWater(BosWorldElement element)
    {
        return new BosLevelSceneElementOutcome
        {
            Element = element.Index,
            Kind = BosLevelSceneElementKind.Refused,
            Reason = LightingWaterReason
        };
    }

    /// <summary>
    ///     A lighting-surface element's vertices: each its pool vertex's Cf through <see cref="LightingTexel" />, alpha 1
    ///     (see the type remarks).
    /// </summary>
    internal static SceneVertex[] LightingColors(BosLevelScenePacketMesh arrays, BosLevelSceneElementLight light)
    {
        ArgumentNullException.ThrowIfNull(arrays);
        ArgumentNullException.ThrowIfNull(light);
        var vertices = new SceneVertex[arrays.Vertices.Length];
        for (var i = 0; i < vertices.Length; i++)
        {
            var color = light.Colors[arrays.VertexSources[i]];
            vertices[i] = arrays.Vertices[i] with
            {
                Color = new Vector4(LightingTexel(color.Red), LightingTexel(color.Green), LightingTexel(color.Blue), 1f)
            };
        }

        return vertices;
    }

    /// <summary>
    ///     One channel of Cf as the lighting layer's linear vertex color: the sRGB transfer of Cf / 255, so a display shows
    ///     the byte Cf itself (0x80, the unlit 1.0, as 128). ⛔ Not <see cref="WhiteTexel" />, which doubles and clamps it.
    /// </summary>
    internal static float LightingTexel(byte channel)
    {
        var encoded = channel / 255d;
        return (float)(encoded <= 0.04045 ? encoded / 12.92 : Math.Pow((encoded + 0.055) / 1.055, 2.4));
    }

    /// <summary>
    ///     An untextured element's vertices carrying its vertex colors: each the white texel modulated by its pool vertex's
    ///     Cf, min(255, (255 x Cf) &gt;&gt; 7), read as sRGB and stored linear, alpha 1 (see the type remarks).
    /// </summary>
    internal static SceneVertex[] VertexColors(BosLevelScenePacketMesh arrays, BosLevelSceneElementLight light)
    {
        ArgumentNullException.ThrowIfNull(arrays);
        ArgumentNullException.ThrowIfNull(light);
        var vertices = new SceneVertex[arrays.Vertices.Length];
        for (var i = 0; i < vertices.Length; i++)
        {
            var color = light.Colors[arrays.VertexSources[i]];
            vertices[i] = arrays.Vertices[i] with
            {
                Color = new Vector4(WhiteTexel(color.Red), WhiteTexel(color.Green), WhiteTexel(color.Blue), 1f)
            };
        }

        return vertices;
    }

    /// <summary>A white texel modulated by one channel of Cf, as a linear value: the sRGB transfer of min(255, (255 x Cf) &gt;&gt; 7) / 255.</summary>
    internal static float WhiteTexel(byte channel)
    {
        var encoded = BosWorldLighting.Modulate(byte.MaxValue, channel) / 255d;
        return (float)(encoded <= 0.04045 ? encoded / 12.92 : Math.Pow((encoded + 0.055) / 1.055, 2.4));
    }

    /// <summary>How an element's darkening batches are drawn when they have no primitive of their own, or null.</summary>
    private static string? DarkeningNote(BosLevelSceneTextureBinding texture, int darkeningTriangles,
        int? darkeningMaterial)
    {
        if (darkeningTriangles == 0 || darkeningMaterial is not null)
        {
            return null;
        }

        return texture.ImageIndex is null
            ? "untextured: darkening batches use the same untextured material"
            : "drawn whole with stored colors; darkening batches are not drawn separately: " +
              (texture.DarkeningProblem ?? "no darkening image");
    }

    /// <summary>The material alpha mode of a class: MASK for a cutout, OPAQUE otherwise (see the type remarks).</summary>
    private static SceneAlphaMode AlphaMode(BosWorldAlphaClass alphaClass)
    {
        return alphaClass == BosWorldAlphaClass.Cutout ? SceneAlphaMode.Mask : SceneAlphaMode.Opaque;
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

    /// <summary>
    ///     A double-sided, lit material (metallic 0, roughness 1), white, bound to an image or none; a MASK material
    ///     tests at <see cref="BosLevelSceneFormat.CutoutCutoff" />.
    /// </summary>
    private static SceneMaterial Material(string name, int? image, SceneAlphaMode alphaMode)
    {
        var texture = image is { } index ? new SceneTextureBinding(index, 0) : (SceneTextureBinding?)null;
        return new SceneMaterial(name, Vector4.One, texture, alphaMode, BosLevelSceneFormat.CutoutCutoff,
            doubleSided: true, unlit: false)
        {
            LightingModel = SceneLightingModel.MetallicRoughness,
            MetallicFactor = 0f,
            RoughnessFactor = 1f
        };
    }

    /// <summary>The collections one build fills and the shared rows it creates on first need.</summary>
    private sealed class BuildState(BosLevelSceneTextures textures, BosLevelSceneLighting lighting,
        BosLevelSceneSurface surface)
    {
        private int? _lighting;
        private Dictionary<int, BosXboxWorldMeshRecord>? _records;
        private int? _untextured;
        private (int Mesh, int Material)? _water;

        public BosLevelSceneSurface Surface { get; } = surface;

        public BosLevelSceneTextures Textures { get; } = textures;

        public BosLevelSceneLighting Lighting { get; } = lighting;

        public List<SceneNode> Nodes { get; } = [];

        public List<SceneMesh> Meshes { get; } = [];

        public List<SceneMaterial> Materials { get; } = [];

        public List<int> RootChildren { get; } = [];

        public Dictionary<int, BosLevelScenePacket> Packets { get; } = new();

        public Dictionary<int, BosLevelSceneMeshRecord> MeshRecords { get; } = new();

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

        /// <summary>
        ///     The decoded mesh record of a drawable Xbox element, decoded once per distinct offset. The world's payloads
        ///     read a record at every drawable element's offset (they refuse a world otherwise), so a missing one is a
        ///     problem of the element, never an exception.
        /// </summary>
        public BosLevelSceneMeshRecord MeshRecord(BosWorldFile world, BosWorldElement element)
        {
            var offset = (int)element.PayloadOffset;
            if (MeshRecords.TryGetValue(offset, out var record))
            {
                return record;
            }

            _records ??= world.Payloads.MeshRecords.ToDictionary(static candidate => candidate.Offset);
            record = _records.TryGetValue(offset, out var extents)
                ? BosLevelSceneGeometry.Decode(world.Section.Span, extents)
                : new BosLevelSceneMeshRecord
                {
                    Offset = offset,
                    Record = new BosXboxWorldMeshRecord(offset, 0, 0, 0, 0),
                    Problem = string.Create(CultureInfo.InvariantCulture, $"no mesh record was read at {offset}")
                };
            MeshRecords.Add(offset, record);
            return record;
        }

        /// <summary>
        ///     The arrays of a decoded packet or mesh record at one texture size, built once (elements sharing a packet
        ///     always bind textures of one size, spec 4.2).
        /// </summary>
        public BosLevelScenePacketMesh ArraysOf(int offset, BosLevelScenePacket? packet, BosLevelSceneMeshRecord? record,
            int width, int height)
        {
            var key = (offset, width, height);
            if (!Arrays.TryGetValue(key, out var arrays))
            {
                arrays = record is null
                    ? BosLevelSceneGeometry.BuildMesh(packet!, width, height)
                    : BosLevelSceneGeometry.BuildMesh(record, width, height);
                Arrays.Add(key, arrays);
            }

            return arrays;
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

        /// <summary>
        ///     The lighting surface's one material, created on first need: untextured, white, OPAQUE, unlit, double-sided
        ///     (the 2D map shows the vertex color itself).
        /// </summary>
        public int LightingMaterial()
        {
            if (_lighting is not { } index)
            {
                Materials.Add(new SceneMaterial(LightingMaterialName, Vector4.One, null, SceneAlphaMode.Opaque,
                    BosLevelSceneFormat.CutoutCutoff, doubleSided: true, unlit: true));
                index = Materials.Count - 1;
                _lighting = index;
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
