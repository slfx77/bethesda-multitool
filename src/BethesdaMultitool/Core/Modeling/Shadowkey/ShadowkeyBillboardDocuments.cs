using System.Globalization;
using System.Numerics;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Formats.Travels.Shadowkey;
using BethesdaMultitool.Core.Imaging;
using Slfx77.Multitool.Core.Assets;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Presentation;

namespace BethesdaMultitool.Core.Modeling.Shadowkey;

/// <summary>
///     The model document of one Shadowkey billboard, an effect a level script's Init creates
///     (docs/formats/reference/shadowkey.md, BILLBOARDS): one node holding one camera-facing quad that shows the effect's
///     creation slot of <c>global.spr</c> as <c>6r51.app</c>'s 3D billboard draw shows it.
/// </summary>
/// <remarks>
///     <para>
///         <b>Facing.</b> The game draws a billboard as a rectangle in the camera's plane at the depth of its origin, upright
///         on the screen, never mirrored, and reads no angle of the entity (the billboard reading's claims C40 to C42). The
///         node declares an unlocked camera-plane billboard with the camera's roll (<see cref="Declaration" />): node front
///         document -Y, node up +Z, so node right is +X; the quad lies in the X-Z plane about its bottom center, source
///         column 0 on the left and row 0 at the top.
///     </para>
///     <para>
///         <b>Picture.</b> Image 0 is the sprite as the 2D blit draws it (its original payload the slot's blob); image 1,
///         derived from it, is the 3D form, <see cref="ShadowkeySprite.ToBillboardImage" /> (each row span's first stored
///         pixel left out, claim C35), which the material binds through a nearest, clamped sampler, so the left-out texel
///         never bleeds into its neighbor at any scale.
///     </para>
///     <para>
///         <b>Blend.</b> <see cref="Material" /> is the one place that states how an effect's blend reaches a viewer: each
///         document holds one material of its own, named by <see cref="MaterialName" /> and recognized by
///         <see cref="IsEffectMaterial" />, whose ordinary alpha is the game's share (0.25, 0.5 or 0.75). The world view
///         and <c>render classic-world</c> declare each such Blend material for Shared's display-encoded blend
///         (<c>ShadowkeyDisplayBlends</c>), which mixes the display-encoded colors by that share. The game's mixes are sums
///         of shifted and masked 4-bit color codes, each channel floored (<see cref="ShadowkeyBillboardRules" />); that
///         4-bit floor is not reproduced (<see cref="MixApproximation" />, quoted by every other text).
///     </para>
/// </remarks>
internal static class ShadowkeyBillboardDocuments
{
    /// <summary>The source format of a billboard document.</summary>
    public const string FormatId = "bmt.shadowkey.billboard";

    /// <summary>The layer set of the effects at load, on by default.</summary>
    public const string LayerSetId = "shadowkey.zone.effects";

    /// <summary>The one label of the layer set, the 2D layer and the legend category.</summary>
    public const string LayerSetLabel = ShadowkeyLevelEffects.Label;

    /// <summary>The source kind of <see cref="LayerSetId" />.</summary>
    public const string LayerSourceKind = ShadowkeyZoneComposition.HiddenLayerSourceKind;

    /// <summary>The file the pictures come from.</summary>
    public const string SpritePackName = "global.spr";

    /// <summary>The container label of a sprite's original blob.</summary>
    public const string SpriteContainer = "shadowkey-sprite-rows";

    /// <summary>The container label of a sprite's 3D form (a derived image, no original).</summary>
    public const string BillboardContainer = "shadowkey-sprite-billboard";

    /// <summary>The pixel-format code of a sprite's original blob.</summary>
    public const string SpritePixelFormat = "sprite-rows-index8";

    /// <summary>The derivation recipe of a sprite's 3D form.</summary>
    public const string BillboardRecipe = "bmt.shadowkey.sprite.billboard/1";

    /// <summary>Why the 3D form is derived.</summary>
    public const string BillboardReason =
        "6r51.app's 3D billboard draw leaves out the source texel at the first column of each row span, at any " +
        "scale, and draws no pixel whose palette entry is 0x0F0F";

    /// <summary>The evidence of the declared facing.</summary>
    public const string FacingEvidence =
        "6r51.app's billboard draw offsets the four corners in view space at the origin's depth and reads no angle " +
        "of the entity; a negative size is refused, so the picture is never mirrored; camera pitch moves the anchor " +
        "and never tilts the picture";

    /// <summary>The layout the original descriptor states.</summary>
    public const string SpriteLayout =
        "u16 width, u16 height, 256 x u16 0x0RGB palette entries, then per row from the top u16 x0, u16 x1 and " +
        "x1 - x0 palette indices, or 0xFFFF 0xFFFF for an empty row; little-endian";

    /// <summary>The note of a sprite's 2D standard payload.</summary>
    public const string SpriteNote =
        "the sprite as the 2D blit draws it: every stored span pixel, the 0x0F0F entry keyed; each 4-bit channel " +
        "times 17";

    /// <summary>The evidence of a sprite's 2D standard payload.</summary>
    public const string SpriteEvidence =
        "the row spans and the sprite's own palette as stored; x17 is invertible, so the PNG reproduces every drawn " +
        "pixel exactly";

    /// <summary>The first characters of every effect material's name, and of no other Shadowkey material's.</summary>
    public const string EffectMaterialPrefix = "shadowkey.effect/";

    /// <summary>
    ///     What the world view does with the game's mix: quoted, never repeated, by every other text. Changes together
    ///     with <see cref="Material" /> and <see cref="MixDrawn" />. The game's floor: <see cref="ShadowkeyBillboardRules" />.
    /// </summary>
    public const string MixApproximation =
        "the mix is made on the display-encoded colors by the picture's share, without the game's 4-bit floor: the " +
        "game sums shifted and masked 4-bit color codes, each channel floored, so a blended picture can be slightly " +
        "brighter here than in the game and never darker (arithmetic of ours, taking a 4-bit code c to show as 17 c, " +
        "as the reference notes assume, not measured and not read from the shared viewer: a full channel over black " +
        "at 50% shows 127 or 128 of 255 here and 7 x 17 = 119 in the game)";

    /// <summary>What the world view does not reproduce of an effect (the stated approximations A1 to A9).</summary>
    public const string EffectApproximations =
        "the first frame only (the time unit of the game's frame step is not read), taken as the call's first slot " +
        "(which slot the effect holds right after creation is not read); " + MixApproximation + "; the game's " +
        "blended pixels write depth and, as its blend path suggests, mix with the ground before its fog, this " +
        "view's do not write depth and mix with the lit, fogged picture behind them; the game draws billboards " +
        "after the ground in entity order, " +
        "unsorted, this view draws blended pictures last, far to near; the game draws an effect only while its cell " +
        "is listed for the view and within its 176 x 208 limits (nothing nearer than 5 units of depth, no side over " +
        "16,383 pixels), this view always draws it; the game samples texels with a truncated step from the left and " +
        "top edges, this view at pixel centers";

    /// <summary>The document index of the billboard's sampler.</summary>
    public const int SamplerIndex = 0;

    /// <summary>The document index of the image the material binds (the 3D form).</summary>
    public const int BillboardImageIndex = 1;

    /// <summary>The image the 3D form is derived from, and the one node and root.</summary>
    private static readonly int[] FirstOnly = [0];

    /// <summary>The declaration every Shadowkey billboard node carries (see the type remarks).</summary>
    public static SceneBillboard Declaration { get; } = new(SceneBillboardAim.CameraPlane, null, true, Vector3.Zero,
        Vector3.Zero, null, -Vector3.UnitY, Vector3.UnitZ, SceneBillboardRoll.Camera, lockedAxisFrame: null,
        facingProvenance: SceneValueProvenance.ReverseEngineered, facingEvidence: FacingEvidence);

    /// <summary>Nearest, clamped to the edge both ways.</summary>
    public static SceneSampler Sampler { get; } = new(SceneTextureWrap.ClampToEdge, SceneTextureWrap.ClampToEdge,
        SceneTextureFilter.Nearest, SceneTextureFilter.Nearest);

    /// <summary>The quad's triangles, counter-clockwise seen from document -Y.</summary>
    public static IReadOnlyList<int> QuadIndices { get; } = [0, 3, 2, 0, 2, 1];

    /// <summary>
    ///     The quad about its bottom center: top left (-hw, 0, 2 hh), top right (hw, 0, 2 hh), bottom right (hw, 0, 0),
    ///     bottom left (-hw, 0, 0); normals zero (flat shading derives them); color white; UVs (0, 0) top left to (1, 1)
    ///     bottom right.
    /// </summary>
    /// <param name="halfWidth">The size rule's half width, 1 or more.</param>
    /// <param name="halfHeight">The size rule's half height, 1 or more.</param>
    /// <returns>The four vertices.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A half extent is 0 or less.</exception>
    public static SceneVertex[] QuadVertices(int halfWidth, int halfHeight)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(halfWidth);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(halfHeight);
        var white = Vector4.One;
        var top = 2f * halfHeight;
        return
        [
            new SceneVertex(new Vector3(-halfWidth, 0f, top), Vector3.Zero, white, new Vector2(0f, 0f)),
            new SceneVertex(new Vector3(halfWidth, 0f, top), Vector3.Zero, white, new Vector2(1f, 0f)),
            new SceneVertex(new Vector3(halfWidth, 0f, 0f), Vector3.Zero, white, new Vector2(1f, 1f)),
            new SceneVertex(new Vector3(-halfWidth, 0f, 0f), Vector3.Zero, white, new Vector2(0f, 1f))
        ];
    }

    /// <summary>
    ///     The cube about the anchor that holds the quad under every camera: side 2 R, R = sqrt(hw^2 + (2 hh)^2), the
    ///     distance from the bottom center to a top corner.
    /// </summary>
    /// <param name="halfWidth">The half width, 1 or more.</param>
    /// <param name="halfHeight">The half height, 1 or more.</param>
    /// <returns>The bounds in the document's units about the node origin.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A half extent is 0 or less.</exception>
    public static Bounds3 LocalBounds(int halfWidth, int halfHeight)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(halfWidth);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(halfHeight);
        var radius = (float)Math.Sqrt((double)halfWidth * halfWidth + 4.0 * halfHeight * halfHeight);
        return new Bounds3(new Vector3(-radius), new Vector3(radius));
    }

    /// <summary>
    ///     The one name rule of an effect material: <c>shadowkey.effect/global.spr#S/blend/T</c>, S the slot and T the
    ///     blend's number 1 to 4.
    /// </summary>
    /// <param name="slot">The <c>global.spr</c> slot, 0 or more.</param>
    /// <param name="blend">The blend, not <see cref="ShadowkeyBillboardBlend.NotDrawn" />.</param>
    /// <returns>The name.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The slot is negative, or the blend draws nothing or is not defined.</exception>
    public static string MaterialName(int slot, ShadowkeyBillboardBlend blend)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(slot);
        RequireDrawn(blend);
        return EffectMaterialPrefix +
               string.Create(CultureInfo.InvariantCulture, $"{SpritePackName}#{slot}/blend/{(int)blend}");
    }

    /// <summary>Whether a material is an effect picture's: its name starts with <see cref="EffectMaterialPrefix" /> (ordinal).</summary>
    /// <param name="material">The material.</param>
    /// <returns>True for an effect material.</returns>
    public static bool IsEffectMaterial(SceneMaterial material)
    {
        ArgumentNullException.ThrowIfNull(material);
        return material.Name.StartsWith(EffectMaterialPrefix, StringComparison.Ordinal);
    }

    /// <summary>
    ///     THE one place that states how a billboard's blend reaches a viewer (see the type remarks): a material of the
    ///     effect's own, named by <see cref="MaterialName" />, texture <paramref name="imageIndex" /> through sampler
    ///     <see cref="SamplerIndex" />, unlit and double-sided. A blended effect (25%, 50%, 75%) has base color
    ///     (1, 1, 1, share) and <see cref="SceneAlphaMode.Blend" />, which the world view declares for Shared's
    ///     display-encoded blend (<see cref="MixApproximation" />); an opaque effect has base color white and is masked at
    ///     0.5 when its picture
    ///     has a transparent pixel, else opaque.
    /// </summary>
    /// <param name="slot">The creation slot.</param>
    /// <param name="imageIndex">The document index of the 3D form.</param>
    /// <param name="blend">The blend, not <see cref="ShadowkeyBillboardBlend.NotDrawn" />.</param>
    /// <param name="hasTransparentPixel">Whether the 3D form holds a pixel of alpha 0.</param>
    /// <returns>The material.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The blend draws nothing, or an index is negative.</exception>
    public static SceneMaterial Material(int slot, int imageIndex, ShadowkeyBillboardBlend blend,
        bool hasTransparentPixel)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(imageIndex);
        var name = MaterialName(slot, blend);
        var texture = new SceneTextureBinding(imageIndex, SamplerIndex);
        if (blend == ShadowkeyBillboardBlend.Opaque)
        {
            var mode = SceneAlphaMode.Opaque;
            if (hasTransparentPixel)
            {
                mode = SceneAlphaMode.Mask;
            }

            return new SceneMaterial(name, Vector4.One, texture, alphaMode: mode, alphaCutoff: 0.5f, doubleSided: true,
                unlit: true);
        }

        var share = (float)ShadowkeyBillboardRules.SourceShare(blend);
        return new SceneMaterial(name, new Vector4(1f, 1f, 1f, share), texture, alphaMode: SceneAlphaMode.Blend,
            alphaCutoff: 0.5f, doubleSided: true, unlit: true);
    }

    /// <summary>
    ///     The Inspection's words for how a blended effect is drawn here: for a 25%, 50% or 75% blend "drawn here as a
    ///     N% mix of the display-encoded colors, without the game's 4-bit floor"; empty for an opaque effect and for one
    ///     that draws nothing.
    /// </summary>
    /// <param name="blend">The blend.</param>
    /// <returns>The words, or the empty string.</returns>
    public static string MixDrawn(ShadowkeyBillboardBlend blend)
    {
        return blend switch
        {
            ShadowkeyBillboardBlend.Quarter =>
                "drawn here as a 25% mix of the display-encoded colors, without the game's 4-bit floor",
            ShadowkeyBillboardBlend.Half =>
                "drawn here as a 50% mix of the display-encoded colors, without the game's 4-bit floor",
            ShadowkeyBillboardBlend.ThreeQuarters =>
                "drawn here as a 75% mix of the display-encoded colors, without the game's 4-bit floor",
            _ => string.Empty
        };
    }

    /// <summary>
    ///     The document of one billboard: image 0 the sprite as the 2D blit draws it, image 1 the 3D form derived from it,
    ///     sampler 0 <see cref="Sampler" />, material 0 <see cref="Material" />, mesh 0 the quad, node 0 carrying
    ///     <see cref="Declaration" />, one scene; the zone's units and basis; with <paramref name="declareLayerSet" /> the
    ///     layer set <see cref="LayerSetId" />, on by default, holding node 0.
    /// </summary>
    /// <param name="sprite">The creation slot's sprite.</param>
    /// <param name="pack">The <c>global.spr</c> occurrence its location names, or null for no location.</param>
    /// <param name="blobOffset">The blob's byte offset in the pack.</param>
    /// <param name="blob">The slot's blob.</param>
    /// <param name="halfWidth">The size rule's half width, 1 or more.</param>
    /// <param name="halfHeight">The size rule's half height, 1 or more.</param>
    /// <param name="blend">The blend, not <see cref="ShadowkeyBillboardBlend.NotDrawn" />.</param>
    /// <param name="declareLayerSet">Whether the document declares the layer set (the world view's documents do).</param>
    /// <param name="cancellationToken">Cancels before the pictures are encoded.</param>
    /// <returns>The document.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A half extent is 0 or less, or the blend draws nothing.</exception>
    public static ModelDocument Build(ShadowkeySprite sprite, AssetReference? pack, long blobOffset,
        ReadOnlySpan<byte> blob, int halfWidth, int halfHeight, ShadowkeyBillboardBlend blend, bool declareLayerSet,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(sprite);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(halfWidth);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(halfHeight);
        RequireDrawn(blend);
        cancellationToken.ThrowIfCancellationRequested();
        var culture = CultureInfo.InvariantCulture;
        var spriteName = string.Create(culture, $"{SpritePackName}#{sprite.Index}");
        var nodeName = spriteName + " billboard";
        var picture = SpriteImage(sprite, spriteName, pack, blobOffset, blob);
        var billboard = BillboardImage(sprite, nodeName);
        var material = Material(sprite.Index, BillboardImageIndex, blend, HasTransparentPixel(sprite.ToBillboardRgba()));
        var primitive = new ScenePrimitive(nodeName, QuadVertices(halfWidth, halfHeight), QuadIndices,
            materialIndex: 0, normalMode: SceneNormalMode.Flat)
        {
            NormalProvenance = new SceneNormalProvenance(SceneNormalProvenanceKind.Flat)
        };
        var mesh = new SceneMesh(nodeName, [primitive]);
        var node = new SceneNode(nodeName, Matrix4x4.Identity, meshIndex: 0)
        {
            Role = SceneNodeRole.Transform,
            Billboard = Declaration
        };
        var layerSets = new List<SceneLayerSet>(1);
        if (declareLayerSet)
        {
            layerSets.Add(new SceneLayerSet(LayerSetId, LayerSetLabel, FirstOnly, true, LayerSourceKind,
                cancellationToken: cancellationToken));
        }

        return new ModelDocument(FormatId, nodeName, [new SceneDefinition(nodeName, FirstOnly)], [node], [mesh],
            materials: [material], images: [picture, billboard], samplers: [Sampler],
            sourceIdentity: string.Create(culture,
                $"{spriteName}/billboard/{halfWidth}x{halfHeight}/{(int)blend}"),
            units: ShadowkeyModelUnits.PlacementUnits, sourceBasis: ShadowkeyModelUnits.ZoneBasis,
            layerSets: layerSets);
    }

    /// <summary>Image 0: the original blob and the 2D form as a lossless PNG (indexed, or RGBA when no slot is free).</summary>
    private static SceneImage SpriteImage(ShadowkeySprite sprite, string name, AssetReference? pack, long blobOffset,
        ReadOnlySpan<byte> blob)
    {
        var image = sprite.ToImage();
        byte[] png;
        SceneTextureDescriptor standard;
        if (image.TransparentIndexAliasesPixels)
        {
            png = ShadowkeyIndexedPng.EncodeRgba(sprite.Width, sprite.Height, sprite.ToBlitRgba());
            standard = StandardDescriptor(sprite.Width, sprite.Height, 32, SceneTextureChannels.Rgba);
        }
        else
        {
            png = IndexedPng(image);
            standard = StandardDescriptor(sprite.Width, sprite.Height, 8, SceneTextureChannels.Indexed);
        }

        var descriptor = new SceneTextureDescriptor(sprite.Width, sprite.Height,
            pixelFormatNamespace: ShadowkeyModelImages.PixelFormatNamespace, pixelFormatCode: SpritePixelFormat,
            bitsPerPixel: 8, channels: SceneTextureChannels.Indexed, colorSpace: SceneColorSpace.Srgb,
            colorSpaceProvenance: SceneValueProvenance.Assumed,
            colorSpaceEvidence: ShadowkeyModelImages.ColorSpaceEvidence, alphaMeaning: SceneAlphaMeaning.Coverage,
            layout: SpriteLayout);
        SceneSourceLocation? location = null;
        if (pack is not null)
        {
            location = new SceneSourceLocation(pack.SourceId, SpritePackName, blobOffset, blob.Length, pack);
        }

        var payload = new SceneStandardImagePayload(new SceneImagePayload(ShadowkeyModelImages.PngContainer, png),
            standard, SpriteNote, SpriteEvidence);
        var source = new SceneImageSource(SpriteContainer, descriptor, new SceneImagePayload(SpriteContainer, blob),
            location, payload, origin: SceneImageOrigin.SourceReference);
        return new SceneImage(name, source);
    }

    /// <summary>Image 1: the 3D form, derived from image 0 (indexed, or RGBA when no slot is free).</summary>
    private static SceneImage BillboardImage(ShadowkeySprite sprite, string name)
    {
        var image = sprite.ToBillboardImage();
        byte[] png;
        SceneTextureDescriptor descriptor;
        if (image is null)
        {
            png = ShadowkeyIndexedPng.EncodeRgba(sprite.Width, sprite.Height, sprite.ToBillboardRgba());
            descriptor = StandardDescriptor(sprite.Width, sprite.Height, 32, SceneTextureChannels.Rgba);
        }
        else
        {
            png = IndexedPng(image);
            descriptor = StandardDescriptor(sprite.Width, sprite.Height, 8, SceneTextureChannels.Indexed);
        }

        var details = new JsonObject
        {
            ["slot"] = sprite.Index,
            ["skippedPixels"] = sprite.BillboardSkippedPixelCount,
            ["rule"] = "source texel at each row span's first column"
        };
        var derivation = new SceneImageDerivation(BillboardRecipe, FirstOnly, details.ToJsonString(), BillboardReason,
            new SceneImagePayload(ShadowkeyModelImages.PngContainer, png), descriptor);
        var source = new SceneImageSource(BillboardContainer, descriptor, null, derivation: derivation,
            origin: SceneImageOrigin.Derived);
        return new SceneImage(name, source);
    }

    /// <summary>An 8-bit indexed PNG of a decoded sprite: its 256 palette entries in PLTE and their alpha in tRNS.</summary>
    private static byte[] IndexedPng(ShadowkeySpriteImage image)
    {
        var rgba = image.Palette.Rgba;
        var rgb = new byte[Palette.RgbByteCount];
        var alpha = new byte[Palette.EntryCount];
        for (var i = 0; i < Palette.EntryCount; i++)
        {
            rgb[i * 3] = rgba[i * 4];
            rgb[i * 3 + 1] = rgba[i * 4 + 1];
            rgb[i * 3 + 2] = rgba[i * 4 + 2];
            alpha[i] = rgba[i * 4 + 3];
        }

        return ShadowkeyIndexedPng.EncodeIndexed(image.Bitmap.Width, image.Bitmap.Height, image.Bitmap.Indices, rgb,
            alpha);
    }

    /// <summary>The descriptor of a PNG payload (the layout word Shared's image preparation admits: "row-major").</summary>
    private static SceneTextureDescriptor StandardDescriptor(int width, int height, int bitsPerPixel,
        SceneTextureChannels channels)
    {
        return new SceneTextureDescriptor(width, height, bitsPerPixel: bitsPerPixel, channels: channels,
            colorSpace: SceneColorSpace.Srgb, colorSpaceProvenance: SceneValueProvenance.Assumed,
            colorSpaceEvidence: ShadowkeyModelImages.ColorSpaceEvidence, alphaMeaning: SceneAlphaMeaning.Coverage,
            layout: "row-major");
    }

    /// <summary>Whether RGBA bytes hold a pixel of alpha 0.</summary>
    private static bool HasTransparentPixel(byte[] rgba)
    {
        for (var at = 3; at < rgba.Length; at += 4)
        {
            if (rgba[at] == 0)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Refuses a blend that draws nothing or is not one of the four drawn blends.</summary>
    private static void RequireDrawn(ShadowkeyBillboardBlend blend)
    {
        if (blend is not (ShadowkeyBillboardBlend.Quarter or ShadowkeyBillboardBlend.Half or
            ShadowkeyBillboardBlend.ThreeQuarters or ShadowkeyBillboardBlend.Opaque))
        {
            throw new ArgumentOutOfRangeException(nameof(blend), blend, "A billboard document needs a blend that draws.");
        }
    }
}
