using System.Globalization;
using System.Numerics;
using System.Security.Cryptography;
using BethesdaMultitool.Core.Formats.Travels.Shadowkey;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Core.Modeling.Shadowkey;

/// <summary>
///     Builds the document of one Shadowkey mesh record in its requested shape (cut-2 plan section 3;
///     <see cref="ShadowkeyMeshDocumentShape" />). The record is parsed by the one decoder the viewer uses
///     (<see cref="ShadowkeyMesh.Parse" />); this builder only maps it.
/// </summary>
/// <remarks>
///     <para>
///         The document: one scene whose roots are the skin nodes; the UV-domain geometry of
///         <see cref="ShadowkeyMeshModelGeometry" />; one image, one material and one mesh per skin
///         (<see cref="ShadowkeyModelImages" />, <see cref="ShadowkeyMeshModelLayers" />); one repeating, point-sampled
///         sampler (UVs reach 7.875 x the texture; the mesh rasterizers fetch one texel with no blend, 0x1005116C, and
///         the sky span loop likewise, 0x10056288); in the Standalone shape the frame targets and one clip per sequence
///         (<see cref="ShadowkeyMeshModelAnimation" />), driving every skin's node; the units and basis of
///         <see cref="ShadowkeyModelUnits" />; the native rows (<see cref="ShadowkeyModelNativeState" />) and the
///         diagnostics.
///     </para>
///     <para>
///         Materials are white, single-sided and unlit: no normals are stored and the engine lights meshes through the
///         zone light table (inferred), so a lit material would invent a lighting model. A pack record's skin is the game's
///         (reverse-engineered from <c>6R51.APP</c> 2026-10-12): the image holds the DISPLAYED texels, the stored block one
///         word later (<see cref="ShadowkeyMesh.DisplayedSkinTexels" />), and a skin with a displayed 0x0F0F texel is keyed
///         (alpha 0) with a MASK material, opaque otherwise; the header row states both rules
///         (<see cref="ShadowkeyModelNativeState.DisplayedTexelSampling" />). A sky shows the fixed 256 x 256 window of its
///         own drawer (<see cref="ShadowkeyMesh.SkyTexels" />: one word past the stored texels on a counted sky, two on an
///         uncounted one, the header ignored, its texture coordinates divided by 256), as one image, unkeyed and opaque.
///         Every shape shows the record mirrored in x with each face's corners reversed, as the game draws it
///         (<see cref="ShadowkeyRecordHandedness" />), the sky too. A pack record's image holds the rows the game shows,
///         min(w, h): the rasterizers mask v with the WIDTH's mask (<see cref="ShadowkeyMeshTexelFetch" />), so a skin
///         taller than wide never shows its other rows (they stay in the record and in the native row
///         <see cref="ShadowkeyModelNativeState.MeshUnshownRowsKind" />).
///     </para>
///     <para>
///         Single-sided is Read (2026-10-27): the mesh drawer culls by screen winding before every rasterizer
///         (0x100566D0..0x10056728, a face drawn only when its screen-space cross product is positive, unconditionally),
///         and the mirror with reversed corners keeps the face set it draws. 75 of the 79 closed retail records wind
///         counter-clockwise seen from outside as stored; the other 4 carry <see cref="ShadowkeyModelDiagnostics.ReversedWinding" />
///         (Information): the game draws their insides, and so does the document. The sky's own span loop is not verified
///         to cull (single-sided Assumed for the sky).
///     </para>
///     <para>
///         Before anything is built the record must be documentable (<see cref="RequireDocumentable" />): at least one
///         skin, both texture sides at least 1 and every sequence's speed in the game non-zero. <see cref="ShadowkeyMesh.Parse" /> accepts
///         all three and the probe refuses them only inside its 64 KiB prefix, so a larger record reaches the read.
///     </para>
/// </remarks>
internal static class ShadowkeyMeshDocumentBuilder
{
    /// <summary>The sidedness statement the mesh header row carries (its provenance).</summary>
    public const string SidednessEvidence =
        "single-sided, Read: 6r51.app's mesh drawer culls by screen winding before every rasterizer " +
        "(0x100566D0..0x10056728, D > 0 drawn, unconditional); the reader's mirror and corner reversal keep the face " +
        "set it draws; the sky's own span loop is not verified (single-sided Assumed)";

    /// <summary>Builds the document (the Placement shape at skin 0 and frame 0).</summary>
    /// <param name="mesh">The parsed record.</param>
    /// <param name="record">The record's bytes (the texel blocks become the images' originals).</param>
    /// <param name="shape">The document shape.</param>
    /// <param name="source">The name, identities and location mapping.</param>
    /// <param name="detail">Whether native rows retain raw bytes.</param>
    /// <param name="cancellationToken">Observed per skin, per frame and every 1,024 vertices.</param>
    /// <exception cref="InvalidDataException">
    ///     A UV index is owned by two vertices or used by no face, or the record is not documentable
    ///     (<see cref="RequireDocumentable" />).
    /// </exception>
    public static ModelDocument Build(ShadowkeyMesh mesh, ReadOnlySpan<byte> record, ShadowkeyMeshDocumentShape shape,
        ShadowkeyMeshDocumentSource source, ModelNativeDetail detail, CancellationToken cancellationToken)
    {
        return Build(mesh, record, shape, source, detail, 0, 0, cancellationToken);
    }

    /// <summary>Builds the document.</summary>
    /// <param name="mesh">The parsed record.</param>
    /// <param name="record">The record's bytes (the texel blocks become the images' originals).</param>
    /// <param name="shape">The document shape.</param>
    /// <param name="source">The name, identities and location mapping.</param>
    /// <param name="detail">Whether native rows retain raw bytes.</param>
    /// <param name="selectedSkin">
    ///     The Placement or AnimatedPreview shape's selected skin: its displayed texels, name and location.
    ///     The image, material and primitive indices stay 0. Must be 0 for the other shapes.
    /// </param>
    /// <param name="baseFrame">
    ///     The Placement shape's frame (an Init PlayAnimation's sequence start): the positions are that frame's. Must be 0
    ///     for the other shapes.
    /// </param>
    /// <param name="cancellationToken">Observed per skin, per frame and every 1,024 vertices.</param>
    /// <exception cref="InvalidDataException">
    ///     A UV index is owned by two vertices or used by no face, or the record is not documentable
    ///     (<see cref="RequireDocumentable" />).
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     The skin or frame is past the record, or the requested shape does not allow its selection.
    /// </exception>
    public static ModelDocument Build(ShadowkeyMesh mesh, ReadOnlySpan<byte> record, ShadowkeyMeshDocumentShape shape,
        ShadowkeyMeshDocumentSource source, ModelNativeDetail detail, int selectedSkin, int baseFrame,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(mesh);
        ArgumentNullException.ThrowIfNull(source);
        RequireDocumentable(mesh);
        var placement = shape == ShadowkeyMeshDocumentShape.Placement;
        var preview = shape == ShadowkeyMeshDocumentShape.AnimatedPreview;
        ArgumentOutOfRangeException.ThrowIfNegative(selectedSkin);
        ArgumentOutOfRangeException.ThrowIfNegative(baseFrame);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(selectedSkin,
            placement || preview ? mesh.Textures.Skins.Count : 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(baseFrame, placement ? Math.Max(mesh.FrameCount, 1) : 1);
        var animated = (shape == ShadowkeyMeshDocumentShape.Standalone || preview) && mesh.FrameCount > 1;
        if (preview && animated)
        {
            RequirePreviewBudget(mesh);
        }
        // A sky is drawn by its own drawer: a fixed 256 x 256 window at record word T + 4 whatever the header says, so it
        // has one image of that size and its texture coordinates are divided by 256 (ShadowkeyMesh.SkyTexels).
        var sky = shape == ShadowkeyMeshDocumentShape.Sky;
        // A pack record's skin shows min(w, h) rows: the rasterizers mask v with the width's mask (0x1005116C).
        var textureWidth = sky ? ShadowkeyMesh.SkySide : mesh.Textures.Width;
        var textureHeight = sky
            ? ShadowkeyMesh.SkySide
            : ShadowkeyMeshModelGeometry.ShownRows(mesh.Textures.Width, mesh.Textures.Height);
        var geometry = ShadowkeyMeshModelGeometry.Build(mesh, animated, textureWidth, textureHeight, baseFrame,
            cancellationToken, relativeTargets: preview);
        var skins = placement || preview || sky ? 1 : mesh.Textures.Skins.Count;
        var layers = ShadowkeyMeshModelLayers.Build(source.Name, skins, cancellationToken);

        // A pack record's skin is drawn as the game draws it: the displayed texels (one word past the stored ones) through
        // the 0x0F0F key. A sky shows its drawer's window, never keyed.
        var keyed = !sky;
        var layout = sky ? ShadowkeyModelImages.SkyWindowLayout(mesh.TextureHeader) : ShadowkeyModelImages.DisplayedTexelsLayout;
        var images = new List<SceneImage>(skins);
        var materials = new List<SceneMaterial>(skins);
        var meshes = new List<SceneMesh>(skins);
        for (var skin = 0; skin < skins; skin++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            // Placement and Assets playback each bind one selected source skin.
            var shown = placement || preview ? selectedSkin : skin;
            IReadOnlyList<ushort> texels = sky
                ? mesh.SkyTexels()
                : ShadowkeyMeshTexelFetch.ShownTexels(mesh.DisplayedSkinTexels(shown), mesh.Textures.Width,
                    mesh.Textures.Height);
            var skinName = ShadowkeyMeshModelLayers.SkinName(source.Name, shown);
            if (preview)
            {
                images.Add(new SceneImage(skinName, ShadowkeyNeutralSceneAdapter.Png(mesh, shown)));
            }
            else
            {
                var (offset, _) = sky ? mesh.SkyTexelBlock() : mesh.DisplayedSkinTexelBlock(shown);
                var length = 2 * texels.Count;
                images.Add(ShadowkeyModelImages.Skin(skinName, texels, record.Slice(offset, length), textureWidth,
                    textureHeight,
                    source.Locate(string.Create(CultureInfo.InvariantCulture, $"skin:{shown}"), offset, length),
                    keyed, layout));
            }
            var cutout = keyed && ShadowkeyModelImages.KeyedTexelCount(texels) > 0;
            materials.Add(new SceneMaterial(skinName, Vector4.One, new SceneTextureBinding(skin, 0),
                cutout ? SceneAlphaMode.Mask : SceneAlphaMode.Opaque, 0.5f, doubleSided: false, unlit: true));
            var meshName = skins == 1 ? source.Name : skinName;
            // Playback uses the explicit UV-domain triangles through the native pose path.
            var primitive = preview
                ? new ScenePrimitive(meshName, geometry.Vertices, geometry.Indices, skin,
                    morphTargets: geometry.Targets, normalMode: SceneNormalMode.Flat)
                : ShadowkeyMeshModelGeometry.Primitive(meshName, geometry, skin);
            meshes.Add(new SceneMesh(meshName, [primitive]));
        }

        var animations = new List<SceneAnimation>();
        if (animated)
        {
            for (var index = 0; index < mesh.Sequences.Count; index++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                animations.Add(ShadowkeyMeshModelAnimation.Create(index, mesh.Sequences[index], mesh.FrameCount,
                    layers.ClipNodes, includePreviewDuration: preview));
            }
        }

        IReadOnlyList<SceneNativeState> native = [];
        if (!placement && !preview)
        {
            var sha256 = Convert.ToHexStringLower(SHA256.HashData(record));
            native = ShadowkeyModelNativeState.Mesh(source, record, sha256, mesh,
                ShadowkeyMeshModelGeometry.UnusedVertices(mesh), ShadowkeyMeshModelGeometry.Winding(mesh), detail,
                displayed: keyed);
        }

        return new ModelDocument(ShadowkeyModelFormatMetadata.MeshFormatId, source.Name,
            [new SceneDefinition(source.Name, layers.Roots)], layers.Nodes, meshes, materials, images,
            [new SceneSampler(SceneTextureWrap.Repeat, SceneTextureWrap.Repeat, SceneTextureFilter.Nearest,
                SceneTextureFilter.Nearest)], animations,
            sourceIdentity: source.SourceIdentity, diagnostics: Diagnostics(mesh, shape),
            // Assets frames and clips use the same drawable coordinates and retain the same orbit camera.
            units: preview ? null : placement ? ShadowkeyModelUnits.PlacementUnits : ShadowkeyModelUnits.Units,
            sourceBasis: preview ? null : placement ? ShadowkeyModelUnits.PlacementBasis : ShadowkeyModelUnits.MeshBasis,
            nativeStates: native, layerSets: layers.LayerSets)
        {
            SourceProvenance = source.Provenance
        };
    }

    private static void RequirePreviewBudget(ShadowkeyMesh mesh)
    {
        const long maximumPayloadBytes = 128L * 1024 * 1024;
        var targetCount = mesh.FrameCount - 1L;
        var positions = targetCount * mesh.Uvs.Count * 3 * sizeof(float);
        var keys = mesh.Sequences.Sum(sequence => (long)sequence.Length + 1);
        var timingAndWeights = keys * (targetCount + 1) * sizeof(float);
        if (positions + timingAndWeights > maximumPayloadBytes)
        {
            throw new InvalidDataException("The selected Shadowkey clip data exceeds the native preview budget.");
        }
    }

    /// <summary>
    ///     Refuses, as invalid data naming the offset, a record no document can be built from: no skin, a texture side of
    ///     0, or a sequence whose speed in the game is 0 (rate 0, or a rate whose 16-bit speed wraps to 0:
    ///     <see cref="ShadowkeyMeshModelAnimation.Speed" />; cut-2 review finding 14; the format's corrupt-input admission
    ///     rule).
    /// </summary>
    /// <exception cref="InvalidDataException">The record declares one of the three.</exception>
    public static void RequireDocumentable(ShadowkeyMesh mesh)
    {
        ArgumentNullException.ThrowIfNull(mesh);
        var header = mesh.Section("texture-header");
        if (mesh.Textures.Skins.Count == 0)
        {
            throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                $"'{mesh.Name}': the texture header at byte {header.Offset} declares 0 skins; a mesh document needs " +
                $"at least one."));
        }

        if (mesh.Textures.Width == 0 || mesh.Textures.Height == 0)
        {
            throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                $"'{mesh.Name}': the texture header at byte {header.Offset} declares a {mesh.Textures.Width}x" +
                $"{mesh.Textures.Height} texture; both sides must be at least 1."));
        }

        var table = mesh.Section("sequences");
        for (var index = 0; index < mesh.Sequences.Count; index++)
        {
            var rate = mesh.Sequences[index].Rate;
            if (ShadowkeyMeshModelAnimation.Speed(rate) == 0)
            {
                throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                    $"'{mesh.Name}': sequence {index} at byte {table.Offset + 6 * index} has rate {rate}, whose speed " +
                    $"in the game is 0 (the sequence never advances), so it cannot be timed."));
            }
        }
    }

    /// <summary>The document diagnostics of one shape (plan section 3.7), each code at most once.</summary>
    public static IReadOnlyList<SceneDiagnostic> Diagnostics(ShadowkeyMesh mesh, ShadowkeyMeshDocumentShape shape)
    {
        ArgumentNullException.ThrowIfNull(mesh);
        var diagnostics = new List<SceneDiagnostic>();
        if (shape is ShadowkeyMeshDocumentShape.Placement or ShadowkeyMeshDocumentShape.Sky or
            ShadowkeyMeshDocumentShape.AnimatedPreview)
        {
            return diagnostics;
        }

        if (mesh.Textures.Skins.Count > 1)
        {
            diagnostics.Add(ShadowkeyModelDiagnostics.Create(ShadowkeyModelDiagnostics.SkinSelection,
                string.Create(CultureInfo.InvariantCulture,
                    $"{mesh.Textures.Skins.Count} whole-mesh skins, each a scene root in the exclusive layer group " +
                    $"{ShadowkeyMeshModelLayers.ExclusiveGroup}; the entity table or a script picks one, and skin 0 is " +
                    $"shown by default. Every skin's node carries the clips: GLB animates the selected skin and reports " +
                    $"each unselected skin's track as Dropped (draw.exclusive-layer-morph-omitted); Blender animates " +
                    $"every skin (decision D4, option (c) of cut-2 review finding 1, Shared SA-K3)")));
        }

        if (mesh.FrameCount > 1)
        {
            diagnostics.Add(ShadowkeyModelDiagnostics.Create(ShadowkeyModelDiagnostics.StepInterpolation,
                "the frames are whole keyframes and the clips hold each one (Step: 6r51.app's mesh drawer shows the " +
                "whole frame and never blends two, 0x10056EB0); loop or once is the caller's choice per play (a " +
                "script, the walk and idle loops, a swing once, a death holding its last frame), so none is declared"));
            if (ShadowkeyMeshModelAnimation.HasSuspectRate(mesh.Sequences))
            {
                var suspect = mesh.Sequences.Where(static s => s.Length > 1 && s.Rate == 1).Select(static s =>
                    string.Create(CultureInfo.InvariantCulture, $"[{s.Start}, {s.EndExclusive})"));
                diagnostics.Add(ShadowkeyModelDiagnostics.Create(ShadowkeyModelDiagnostics.RateSuspect,
                    "sequence(s) " + string.Join(", ", suspect) + " run at rate 1, which 6r51.app plays at 375 / 256 " +
                    "= 1.46 frames per second with no special case (0x100655A8); carried as stored"));
            }
        }

        if (ShadowkeyMeshModelAnimation.IsHumanoid(mesh.Sequences))
        {
            diagnostics.Add(ShadowkeyModelDiagnostics.Create(ShadowkeyModelDiagnostics.ActorAssembly,
                "the record carries the humanoid sequence table the tunic bodies, delfran, orc_ice_warrior and the six " +
                "weapon records share; bodies and weapons play it in lockstep, and which weapon rides which body is " +
                "script data, so no composition is made"));
        }

        var winding = ShadowkeyMeshModelGeometry.Winding(mesh);
        if (winding.IsReversed)
        {
            diagnostics.Add(ShadowkeyModelDiagnostics.Create(ShadowkeyModelDiagnostics.ReversedWinding,
                string.Create(CultureInfo.InvariantCulture,
                    $"the record is a closed surface wound clockwise seen from outside as stored (6V = " +
                    $"{winding.SignedVolumeX6}); 6r51.app's unconditional screen-winding cull (0x100566D0) draws its " +
                    $"inside, and so does this single-sided document, as the game does (4 of the closed retail " +
                    $"records: door_5units_right, door_7units_right, woodenbucket, ax)"),
                SceneDiagnosticSeverity.Information));
        }

        var width = mesh.Textures.Width;
        var height = mesh.Textures.Height;
        if (height > width)
        {
            diagnostics.Add(ShadowkeyModelDiagnostics.Create(ShadowkeyModelDiagnostics.RowsNeverShown,
                string.Create(CultureInfo.InvariantCulture,
                    $"rows {width}..{height - 1} of each {width} x {height} skin are never shown: the drawer masks v " +
                    $"with the width's mask (0x10056F9C, 0x1005116C), so the image holds the first {width} rows and a " +
                    $"texture coordinate wraps there; the other rows stay in {ShadowkeyModelNativeState.MeshUnshownRowsKind}"),
                SceneDiagnosticSeverity.Information));
        }
        else if (width > height && mesh.Uvs.Any(uv => uv.V > 256 * height))
        {
            diagnostics.Add(ShadowkeyModelDiagnostics.Create(ShadowkeyModelDiagnostics.RowsPastSkin,
                string.Create(CultureInfo.InvariantCulture,
                    $"a texture coordinate reaches past the skin's {height} rows: the game masks v with the width's " +
                    $"mask ({width} rows) and reads the words after the skin there; the document repeats the skin")));
        }

        if (!ShadowkeyMeshTexelFetch.IsMaskedWidth(width))
        {
            diagnostics.Add(ShadowkeyModelDiagnostics.Create(ShadowkeyModelDiagnostics.WidthMaskUnmodeled,
                string.Create(CultureInfo.InvariantCulture,
                    $"the skin width {width} is not a power of two from 2 to 256: 6r51.app draws such a skin through a " +
                    $"128-texel mask (0x10056F9C), which the document does not model")));
        }

        return diagnostics;
    }
}
