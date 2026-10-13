using System.Buffers.Binary;
using System.Globalization;
using System.Numerics;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using BethesdaMultitool.Core.Modeling.BrotherhoodOfSteel;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Core.Modeling.Scene.BrotherhoodOfSteel;

/// <summary>
///     The placed objects of a level (BoS level plan, slices S9 and S9b): each placement whose name keys a record of class
///     0 (actor), 1 (world object), 2 (weapon), 3 (inventory item) or 13 (trap) places the object document of its record's
///     mesh and texture at <see cref="BosLevelSceneObjectMatrix" />'s transform; the composition places every document once
///     per placement (<see cref="BosLevelSceneComposition" />).
/// </summary>
/// <remarks>
///     <para>
///         Classes: class 1 draws through the base constructor 0x0017FBD8 and the matrix slot 0x00182420 (V-OBJ). Classes 2,
///         3 and 13 are drawn by the same rule (<see cref="BosLevelSceneFormat.ObjectClassesRule" />): their spawn
///         constructors (the jump table at PS2 VA 0x00202F20: 0x001A64E8, 0x00187F28 when the class-3 <c>+0xC0</c> is 0,
///         0x0016DBF0) forward the placement's position and angle unchanged into 0x0017FBD8 and store no position, angle or
///         scale after it (read 2026-10-12, S9 scripts/ctor_args.py and ctor_stores.py), and all 20 base-constructed types
///         share the matrix slot (V-OBJ). Class 0 (actors, slice S9b) is placed by the same rule too: its constructors
///         0x0013BBD8 and 0x00187240 (record flag 0x400) forward the position and angle unchanged into 0x0017FBD8 and store
///         no position, angle, scale, mesh or texture after it (read 2026-10-12, S9b scripts/actor_ctors.py), and its
///         document draws the mesh's stored vertices, the pose every bone at identity gives
///         (<see cref="BosLevelSceneFormat.ActorPoseRule" />). Class 12 (debris sets, whose render function is not traced,
///         spec 20) and every other class stay markers only.
///     </para>
///     <para>
///         A placement: the record's fields (<see cref="BosLevelSceneObjectRecord" />); a mesh tag of 0 is skipped
///         (the engine draws nothing, 0x001813E4: 293 class-1 and 97 class-2 placements on each disc); a class-3 record
///         whose <c>+0xC0</c> is not 0 is not drawn (spec 15.1; none on retail); otherwise its (mesh tag, texture tag) pair's
///         document, built once.
///     </para>
///     <para>
///         A document: the mesh tag and the texture tag (the record's <c>+0x34</c>, the first type-2 slot after the mesh
///         slot, spec 15.1) are searched in the resident clumps (<see cref="BosLevelSceneObjectResidents" />); the mesh
///         section is parsed by the S8 readers' parsers (<see cref="BosPs2Mesh" /> on the PS2, the corrected
///         <see cref="BosXboxMesh" /> on the Xbox) and its submesh arrays built by the S8 builder
///         (<see cref="BosMeshModelGeometry" />: one decode path with <c>bmt.bos.mesh.ps2</c> and <c>bmt.bos.mesh.xbox</c>),
///         the PS2 UVs normalized by the texture's width and height (U / (16 w), V / (16 h), spec 6.5) and the Xbox UVs
///         addressing the power-of-two texture the loader creates (<see cref="BosLevelSceneFormat.ObjectUvRule" />). Only
///         the default-visible submeshes (the complement of the mesh's <c>+0x08</c>, spec 15.2; an actor's activation
///         0x0013EA08 -> 0x00184690 sets its visible mask to exactly that, no variant) that keep a triangle are
///         drawn, with no variant: one root node holding one mesh of one primitive per drawn submesh
///         (<c>submesh:&lt;k&gt;</c>), one material (the texture's image, or the untextured material), the level's units and
///         basis, and no native rows, diagnostics or layer sets (the composer copies those once per placement; the scene
///         keeps the objects' rows once, <see cref="BosLevelSceneObjectNativeState" />).
///     </para>
///     <para>
///         Alpha (OBJ-ALPHA, <see cref="BosLevelSceneFormat.ObjectAlphaRule" />): the material's mode is the object rule's
///         (<see cref="BosObjectAlpha" />) for the pair: the mesh's class (PS2 its ALPHA_1 at <c>+0x18</c>; Xbox
///         <see cref="BosObjectAlphaTable.XboxClass" />), whether its drawn batches blend (PS2 the context-1 PRIM ABE bit,
///         <see cref="BosObjectAlpha.CountPrims" />; Xbox the table), and the texture's texels by alpha band
///         (<see cref="BosLevelSceneObjectTextures" />): MASK with cutoff 0.5, BLEND, or OPAQUE. A placement whose record
///         sets <c>+0x08</c> bit 4 draws without a depth write in the game, which a material cannot say: it is counted per
///         document (<see cref="BosLevelSceneObjectDocument.NoDepthWritePlacements" />). ⚑ Fixed-up records: the class-3
///         slot fix-up 0x0012F808 skips a class-3 record whose <c>+0xC0</c> is not 0 (bnel 0x0012F820), and this pass
///         already refuses such a placement (<see cref="BosLevelSceneObjectKind.ItemTypeNotZero" />; none on retail), so the
///         pairs it draws are fixed-up pairs.
///     </para>
///     <para>
///         Budgets: a document's vertices are charged to the level's <see cref="BosLevelSceneFormat.MaximumVertices" />
///         after the world's, and its texture's texels to <see cref="BosLevelSceneFormat.MaximumTexels" /> after the
///         world's; a document past either is left undrawn or untextured with the reason. The memory pre-pass
///         (<see cref="BosLevelSceneMemory" />) needs no change: it charges the whole texel budget, and the world plus the
///         objects and actors keep at most 0.68 vertex per four bytes of the level clump (PS2 BRDG_2 0.678, Xbox BRDG_2
///         0.570; 0 of 54 PS2 and 0 of 53 Xbox levels pass one per four bytes, the bound it charges; S9
///         scripts/census_objects.py and S9b scripts/census_actors.py).
///     </para>
/// </remarks>
internal static class BosLevelSceneObjects
{
    /// <summary>Builds the objects of one level (see the type remarks).</summary>
    /// <param name="inputs">The loaded level.</param>
    /// <param name="world">The world document's build (for the vertex and texel budgets).</param>
    /// <param name="purpose">The read's purpose: an inspection read decodes no pixel.</param>
    /// <param name="codec">Every pixel operation.</param>
    /// <param name="cancellationToken">Cancels the build.</param>
    /// <returns>The outcomes and documents.</returns>
    public static BosLevelSceneObjectsResult Build(BosLevelSceneInputs inputs, BosLevelSceneWorldResult world,
        ModelReadPurpose purpose, IBosLevelSceneTextureCodec codec, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(codec);
        if (inputs.Placements is not { } list)
        {
            return BosLevelSceneObjectsResult.Empty;
        }

        var state = new BuildState(inputs, WorldVertices(world),
            new BosLevelSceneObjectTextures(inputs.Level.Platform, purpose, codec, world.Textures.Texels,
                cancellationToken));
        var markers = new SortedDictionary<uint, int>();
        var outcomes = new List<BosLevelSceneObjectOutcome>();
        foreach (var placement in list.Entries)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (placement.Kind != BosPlacementKind.Record || placement.Record is not { } record)
            {
                continue;
            }

            if (!BosLevelSceneObjectRecord.IsDrawnClass(record.Type))
            {
                markers[record.Type] = markers.GetValueOrDefault(record.Type) + 1;
                continue;
            }

            outcomes.Add(Place(state, placement, record));
        }

        return new BosLevelSceneObjectsResult
        {
            Outcomes = outcomes,
            Documents = state.Documents,
            MarkerClasses = markers,
            ResidentClumps = state.ResidentsOpened ? state.Residents.Paths.ToArray() : [],
            Vertices = state.Vertices,
            Texels = state.Textures.Texels,
            TexturesDecoded = state.Textures.DecodedCount
        };
    }

    /// <summary>The name of a (mesh, texture) document: <c>#MESH</c>, or <c>#MESH/#TEXTURE</c> with a texture tag.</summary>
    /// <param name="meshTag">The mesh tag.</param>
    /// <param name="textureTag">The texture tag, or 0.</param>
    /// <returns>The name.</returns>
    public static string DocumentName(uint meshTag, uint textureTag)
    {
        return textureTag == 0
            ? string.Create(CultureInfo.InvariantCulture, $"#{meshTag:X8}")
            : string.Create(CultureInfo.InvariantCulture, $"#{meshTag:X8}/#{textureTag:X8}");
    }

    /// <summary>The world document's vertices, as its build charged them (a water quad counts 4).</summary>
    private static long WorldVertices(BosLevelSceneWorldResult world)
    {
        long vertices = 0;
        foreach (var outcome in world.Elements)
        {
            if (outcome.Node is null)
            {
                continue;
            }

            vertices += outcome.Kind == BosLevelSceneElementKind.Water ? 4 : outcome.Arrays?.Vertices.Length ?? 0;
        }

        return vertices;
    }

    /// <summary>One placement of a drawn-class record.</summary>
    private static BosLevelSceneObjectOutcome Place(BuildState state, BosPlacement placement, BosDataRecord record)
    {
        var culture = CultureInfo.InvariantCulture;
        var anomaly = BosLevelSceneObjectAnomalies.Of(placement.Name);
        if (!BosLevelSceneObjectRecord.TryRead(state.Inputs.DataFileBytes, record, out var fields, out var error))
        {
            return new BosLevelSceneObjectOutcome
            {
                Placement = placement,
                Kind = BosLevelSceneObjectKind.RecordTooShort,
                Reason = error,
                Anomaly = anomaly
            };
        }

        if (fields.MeshTag == 0)
        {
            return new BosLevelSceneObjectOutcome
            {
                Placement = placement,
                Record = fields,
                Kind = BosLevelSceneObjectKind.Meshless,
                Anomaly = anomaly,
                Reason = "the record's +0x30 mesh tag is 0: the engine draws nothing (0x001813E4)"
            };
        }

        if (fields.Class == BosLevelSceneObjectRecord.ItemClass && fields.ItemType != 0)
        {
            return new BosLevelSceneObjectOutcome
            {
                Placement = placement,
                Record = fields,
                Kind = BosLevelSceneObjectKind.ItemTypeNotZero,
                Anomaly = anomaly,
                Reason = string.Create(culture,
                    $"class 3 with +0xC0 = {fields.ItemType}: the spawn switch builds another object type " +
                    $"(0x0012B020) and the class-3 slot table applies only when it is 0 (spec 15.1)")
            };
        }

        var document = state.Document(fields.MeshTag, fields.TextureTag);
        if (document.Document is null)
        {
            return new BosLevelSceneObjectOutcome
            {
                Placement = placement,
                Record = fields,
                Kind = document.Kind,
                Document = document,
                Anomaly = anomaly,
                Reason = document.Problem
            };
        }

        document.Placements++;
        if ((fields.Flags & BosObjectAlpha.NoDepthWriteRecordFlag) != 0)
        {
            document.NoDepthWritePlacements++;
        }

        return new BosLevelSceneObjectOutcome
        {
            Placement = placement,
            Record = fields,
            Kind = BosLevelSceneObjectKind.Placed,
            Document = document,
            Anomaly = anomaly,
            Transform = BosLevelSceneObjectMatrix.Of(placement.Angle, fields.Scale,
                new Vector3(placement.X, placement.Y, placement.Z))
        };
    }

    /// <summary>The collections one build fills and the documents it builds once per (mesh, texture) pair.</summary>
    private sealed class BuildState(BosLevelSceneInputs inputs, long worldVertices, BosLevelSceneObjectTextures textures)
    {
        private readonly Dictionary<(uint Mesh, uint Texture), BosLevelSceneObjectDocument> _byTags = new();
        private BosLevelSceneObjectResidents? _residents;

        public BosLevelSceneInputs Inputs { get; } = inputs;

        public BosLevelSceneObjectTextures Textures { get; } = textures;

        public List<BosLevelSceneObjectDocument> Documents { get; } = [];

        /// <summary>The level's vertices so far: the world's, then every drawn object document's.</summary>
        public long Vertices { get; private set; } = worldVertices;

        /// <summary>The resident clumps, opened on first need.</summary>
        public BosLevelSceneObjectResidents Residents => _residents ??= new BosLevelSceneObjectResidents(Inputs);

        public bool ResidentsOpened => _residents is not null;

        /// <summary>The document of a (mesh, texture) pair, built once.</summary>
        public BosLevelSceneObjectDocument Document(uint meshTag, uint textureTag)
        {
            if (!_byTags.TryGetValue((meshTag, textureTag), out var document))
            {
                document = BuildDocument(meshTag, textureTag);
                _byTags.Add((meshTag, textureTag), document);
                Documents.Add(document);
            }

            return document;
        }

        private BosLevelSceneObjectDocument BuildDocument(uint meshTag, uint textureTag)
        {
            var culture = CultureInfo.InvariantCulture;
            var index = Documents.Count;
            var name = DocumentName(meshTag, textureTag);
            var meshHome = Residents.Find(meshTag);
            if (meshHome is null)
            {
                return Refused(index, meshTag, textureTag, BosLevelSceneObjectKind.MeshUnresolved, null,
                    string.Create(culture,
                        $"mesh tag 0x{meshTag:X8} is in no resident clump ({string.Join(", ", Residents.Paths)})"));
            }

            if (!Residents.TryRead(meshHome, BosLevelSceneFormat.MaximumObjectSectionBytes, out var meshBytes,
                    out var readError))
            {
                return Refused(index, meshTag, textureTag, BosLevelSceneObjectKind.MeshRefused, meshHome, readError);
            }

            var ps2 = Inputs.Level.Platform == BosPlatform.Ps2;
            BosPs2Mesh? ps2Mesh = null;
            BosXboxMesh? xboxMesh = null;
            string parseError;
            if (ps2 ? !BosPs2Mesh.TryParse(meshBytes, name, out ps2Mesh, out parseError)
                    : !BosXboxMesh.TryParse(meshBytes, name, out xboxMesh, out parseError))
            {
                var shape = ps2 ? "a PS2 object mesh (spec 15.2)" : "an Xbox object mesh (spec 15.3)";
                return Refused(index, meshTag, textureTag, BosLevelSceneObjectKind.MeshRefused, meshHome,
                    "it does not read as " + shape + ": " + parseError);
            }

            var (textureHome, textureBytes, header, untextured) = TextureSection(textureTag);
            var parts = Parts(ps2Mesh, xboxMesh, meshBytes, header.Width, header.Height);
            var drawn = parts.Where(static part => part.VisibleByDefault && part.Triangles > 0).ToList();
            var submeshes = ps2Mesh?.SubmeshCount ?? xboxMesh!.SegmentCount;
            var hidden = ps2Mesh?.HiddenMask ?? xboxMesh!.HiddenMask;
            var drawnMask = drawn.Aggregate(0UL, static (mask, part) => mask | (1UL << part.Index));
            if (drawn.Count == 0)
            {
                return new BosLevelSceneObjectDocument
                {
                    Index = index,
                    MeshTag = meshTag,
                    TextureTag = textureTag,
                    MeshHome = meshHome,
                    TextureHome = textureHome,
                    Submeshes = submeshes,
                    HiddenMask = hidden,
                    Kind = BosLevelSceneObjectKind.NoVisibleTriangle,
                    Problem = string.Create(culture,
                        $"none of its {submeshes} submesh(es) is visible by default (+0x08 = 0x{hidden:X16}) and " +
                        $"keeps a triangle")
                };
            }

            var vertices = drawn.Sum(static part => (long)part.Vertices.Length);
            if (Vertices + vertices > BosLevelSceneFormat.MaximumVertices)
            {
                return new BosLevelSceneObjectDocument
                {
                    Index = index,
                    MeshTag = meshTag,
                    TextureTag = textureTag,
                    MeshHome = meshHome,
                    TextureHome = textureHome,
                    Submeshes = submeshes,
                    HiddenMask = hidden,
                    Kind = BosLevelSceneObjectKind.OverBudget,
                    Problem = string.Create(culture,
                        $"its {vertices} vertices would pass the level's {BosLevelSceneFormat.MaximumVertices}-vertex " +
                        $"budget ({Vertices} held)")
                };
            }

            var alphaContext = ps2Mesh is not null
                ? Ps2AlphaContext(ps2Mesh, drawnMask)
                : XboxAlphaContext(meshTag, xboxMesh!);
            var texture = textureBytes is not null && textureHome is not null
                ? Textures.Bind(textureTag, textureBytes, Residents.Source(textureHome), alphaContext)
                : new BosLevelSceneObjectTexture { UntexturedReason = untextured };
            if (!texture.IsBound && header.Width > 0)
            {
                // The UVs were normalized by a texture that did not bind: rebuild them in their stored units.
                parts = Parts(ps2Mesh, xboxMesh, meshBytes, 0, 0);
                drawn = parts.Where(static part => part.VisibleByDefault && part.Triangles > 0).ToList();
            }
            else if (texture.IsBound && !ps2)
            {
                drawn = drawn.Select(part => ScaleXbox(part, texture.Width, texture.Height)).ToList();
            }

            Vertices += vertices;
            return new BosLevelSceneObjectDocument
            {
                Index = index,
                MeshTag = meshTag,
                TextureTag = textureTag,
                MeshHome = meshHome,
                TextureHome = textureHome,
                Submeshes = submeshes,
                HiddenMask = hidden,
                DrawnMask = drawnMask,
                Parts = drawn,
                Texture = texture,
                Document = Model(name, drawn, texture),
                Kind = BosLevelSceneObjectKind.Placed
            };
        }

        /// <summary>
        ///     The texture section and its header size (no pixel decoded), or why the document will be untextured.
        /// </summary>
        private (BosLevelSceneObjectHome? Home, byte[]? Bytes, (int Width, int Height) Header, string? Untextured)
            TextureSection(uint textureTag)
        {
            if (textureTag == 0)
            {
                return (null, null, (0, 0), "the record's +0x34 texture tag is 0");
            }

            var home = Residents.Find(textureTag);
            if (home is null)
            {
                return (null, null, (0, 0), string.Create(CultureInfo.InvariantCulture,
                    $"texture tag 0x{textureTag:X8} is in no resident clump"));
            }

            if (!Residents.TryRead(home, BosLevelSceneFormat.MaximumObjectSectionBytes, out var bytes, out var error))
            {
                return (home, null, (0, 0), error);
            }

            var ps2 = Inputs.Level.Platform == BosPlatform.Ps2;
            var shaped = ps2 ? BosTexture.IsTexture(bytes) : BosXboxTexture.IsTexture(bytes);
            var header = shaped
                ? ((int)BinaryPrimitives.ReadUInt16LittleEndian(bytes),
                    (int)BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(2)))
                : (0, 0);
            return (home, bytes, header, null);
        }

        /// <summary>Every submesh's arrays through the S8 builder (texel units when no texture size is given).</summary>
        private static List<BosMeshPart> Parts(BosPs2Mesh? ps2Mesh, BosXboxMesh? xboxMesh, byte[] meshBytes, int width,
            int height)
        {
            return ps2Mesh is not null
                ? BosMeshModelGeometry.BuildPs2(ps2Mesh, width, height)
                : BosMeshModelGeometry.BuildXbox(xboxMesh!, meshBytes);
        }

        private static BosLevelSceneObjectDocument Refused(int index, uint meshTag, uint textureTag,
            BosLevelSceneObjectKind kind, BosLevelSceneObjectHome? meshHome, string problem)
        {
            return new BosLevelSceneObjectDocument
            {
                Index = index,
                MeshTag = meshTag,
                TextureTag = textureTag,
                MeshHome = meshHome,
                Kind = kind,
                Problem = problem
            };
        }

        /// <summary>The PS2 binding mesh's alpha context: its ALPHA_1 class and its drawn batches' blending.</summary>
        private static BosLevelSceneObjectAlphaContext Ps2AlphaContext(BosPs2Mesh mesh, ulong drawnMask)
        {
            var (blended, unblended) = BosObjectAlpha.CountPrims(mesh, drawnMask);
            return new BosLevelSceneObjectAlphaContext
            {
                Class = BosObjectAlpha.Classify(mesh.Alpha1),
                ClassSource = BosLevelSceneObjectAlphaContext.Ps2ClassSource,
                Alpha1 = mesh.Alpha1,
                Alpha2Fix = mesh.Alpha2Fix,
                MeshFlags = mesh.Flags,
                Unblended = unblended > 0 && blended == 0,
                BlendedTags = blended,
                UnblendedTags = unblended
            };
        }

        /// <summary>The Xbox binding mesh's alpha context: the PS2 twin's class and blending through the measured table.</summary>
        private static BosLevelSceneObjectAlphaContext XboxAlphaContext(uint meshTag, BosXboxMesh mesh)
        {
            var alphaClass = BosObjectAlphaTable.XboxClass(meshTag, mesh.RenderFlags, out var fromTable);
            return new BosLevelSceneObjectAlphaContext
            {
                Class = alphaClass,
                ClassSource = fromTable
                    ? BosLevelSceneObjectAlphaContext.XboxTableClassSource
                    : BosLevelSceneObjectAlphaContext.XboxFlagsClassSource,
                MeshFlags = mesh.RenderFlags,
                Unblended = BosObjectAlphaTable.IsUnblendedOnPs2(meshTag)
            };
        }

        /// <summary>The material's alpha mode: the object rule's for a textured document, opaque otherwise.</summary>
        private static SceneAlphaMode AlphaMode(BosLevelSceneObjectTexture texture)
        {
            return texture.Alpha?.Mode switch
            {
                BosObjectAlphaMode.Mask => SceneAlphaMode.Mask,
                BosObjectAlphaMode.Blend => SceneAlphaMode.Blend,
                _ => SceneAlphaMode.Opaque
            };
        }

        /// <summary>
        ///     A double-sided, lit material (metallic 0, roughness 1), white, bound to image 0 or none, in the given alpha
        ///     mode (cutoff 0.5: a MASK's tRNS is 0 or 255).
        /// </summary>
        private static SceneMaterial Material(string name, bool textured, SceneAlphaMode alphaMode)
        {
            var texture = textured ? new SceneTextureBinding(0, 0) : (SceneTextureBinding?)null;
            return new SceneMaterial(name, Vector4.One, texture, alphaMode, BosLevelSceneFormat.CutoutCutoff,
                doubleSided: true, unlit: false)
            {
                LightingModel = SceneLightingModel.MetallicRoughness,
                MetallicFactor = 0f,
                RoughnessFactor = 1f
            };
        }

        /// <summary>
        ///     The placement document of a drawn (mesh, texture) pair (see the remarks of
        ///     <see cref="BosLevelSceneObjects" />).
        /// </summary>
        private static ModelDocument Model(string name, IReadOnlyList<BosMeshPart> parts,
            BosLevelSceneObjectTexture texture)
        {
            var primitives = parts.Select(part =>
                new ScenePrimitive(BosMeshModelDocument.SubmeshName(part.Index), part.Vertices, part.Indices, 0)
                {
                    NormalProvenance = part.NormalProvenance
                });
            var textured = texture.Image is not null;
            SceneImage[] images = texture.Image is { } image ? [image] : [];
            ScenePalette[] palettes = texture.Palette is { } palette ? [palette] : [];
            var samplers = textured ? BosLevelSceneTextures.Samplers : Array.Empty<SceneSampler>();
            return new ModelDocument(BosLevelSceneFormat.ObjectFormatId, name, [new SceneDefinition(name, [0])],
                [new SceneNode(name, Matrix4x4.Identity, meshIndex: 0) { Role = SceneNodeRole.Transform }],
                [new SceneMesh(name, primitives)],
                [Material(textured ? name : BosLevelSceneWorld.UntexturedMaterialName, textured, AlphaMode(texture))],
                images, samplers,
                units: BosLevelSceneUnits.Units, sourceBasis: BosLevelSceneUnits.Basis, palettes: palettes);
        }

        /// <summary>
        ///     An Xbox part's UVs scaled from the power-of-two texture the loader creates to the document's image
        ///     of the real size (<see cref="BosLevelSceneFormat.ObjectUvRule" />).
        /// </summary>
        private static BosMeshPart ScaleXbox(BosMeshPart part, int width, int height)
        {
            var su = (float)((double)BosLevelSceneObjectTextures.PowerOfTwo(width) / width);
            var sv = (float)((double)BosLevelSceneObjectTextures.PowerOfTwo(height) / height);
            var vertices = new SceneVertex[part.Vertices.Length];
            for (var i = 0; i < vertices.Length; i++)
            {
                var vertex = part.Vertices[i];
                vertices[i] = vertex with { TexCoord = new Vector2(vertex.TexCoord.X * su, vertex.TexCoord.Y * sv) };
            }

            return new BosMeshPart
            {
                Index = part.Index,
                VisibleByDefault = part.VisibleByDefault,
                Vertices = vertices,
                Indices = part.Indices,
                Counts = part.Counts
            };
        }
    }
}
