using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Imaging;
using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Modeling.Scene.Travels;

/// <summary>
///     The images of a Stormhold or Dawnstar map model: derived images whose payload is a PNG of the cut pixels, of a
///     floor or ceiling tile unprojected from a background picture, or of a side wall flattened by this app, written
///     unchanged.
/// </summary>
/// <remarks>
///     <para>
///         <b>Derived, with no input image.</b> The source pictures are not images of the document, so each derivation
///         lists no input index (Shared permits that for a procedural source) and its details name the picture, the
///         rectangle or rows, and the digest of the picture's decoded RGBA. The payload is an RGBA PNG of the cut as it
///         is: nothing is scaled, filtered or recolored. The one exception is the flattened brick side wall
///         (<see cref="Flattened" />, DERIVED): its texels are the sheet's pixels taken along the wall's level courses
///         and scaled in brightness by the evening (<see cref="TravelsSceneSideWall" />). The flattened ice side wall
///         (<see cref="FlattenedIce" />, DERIVED) takes the sheet's pixels along the wall between its own edges, every
///         color unchanged, followed by their mirror image (<see cref="TravelsSceneIceWall" />).
///     </para>
/// </remarks>
internal static class TravelsSceneImages
{
    /// <summary>The container of every payload.</summary>
    public const string PngContainer = "png";

    /// <summary>The container identity of a cut image.</summary>
    public const string CutContainer = "bmt.travels.picture-cut";

    /// <summary>The container identity of a floor or ceiling tile.</summary>
    public const string TileContainer = "bmt.travels.unprojected-tile";

    /// <summary>The container identity of a flattened brick side wall.</summary>
    public const string FlattenedContainer = "bmt.travels.flattened-side-wall";

    /// <summary>The container identity of a flattened ice side wall.</summary>
    public const string FlattenedIceContainer = "bmt.travels.flattened-ice-wall";

    /// <summary>Why the color space is sRGB (Assumed).</summary>
    public const string ColorSpaceEvidence =
        "the games' PNG palettes as decoded; a phone screen's response is not known";

    /// <summary>
    ///     A derived image of a cut (see the type remarks), its color space with <see cref="ColorSpaceEvidence" />.
    /// </summary>
    /// <param name="name">The image's name.</param>
    /// <param name="cut">The cut.</param>
    /// <param name="reason">Why the cut is taken, a phrase.</param>
    /// <returns>The image.</returns>
    public static SceneImage Cut(string name, TravelsSceneCut cut, string reason)
    {
        return Cut(name, cut, reason, ColorSpaceEvidence);
    }

    /// <summary>A derived image of a cut (see the type remarks) whose color space has its own evidence.</summary>
    /// <param name="name">The image's name.</param>
    /// <param name="cut">The cut.</param>
    /// <param name="reason">Why the cut is taken, a phrase.</param>
    /// <param name="colorSpaceEvidence">Why the color space is sRGB (Assumed).</param>
    /// <returns>The image.</returns>
    public static SceneImage Cut(string name, TravelsSceneCut cut, string reason, string colorSpaceEvidence)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(cut);
        ArgumentNullException.ThrowIfNull(colorSpaceEvidence);
        var descriptor = Descriptor(cut.Width, cut.Height, cut.HasTransparency, colorSpaceEvidence);
        var png = TruecolorPngEncoder.Encode(cut.Width, cut.Height, cut.Rgba, alpha: true);
        var details = new JsonObject
        {
            ["picture"] = cut.Picture,
            ["x"] = cut.X,
            ["y"] = cut.Y,
            ["width"] = cut.Width,
            ["height"] = cut.Height,
            ["pictureRgbaSha256"] = cut.PictureSha256
        };
        var derivation = new SceneImageDerivation(TravelsSceneArt.CutRecipe, Array.Empty<int>(),
            details.ToJsonString(), reason, new SceneImagePayload(PngContainer, png), descriptor);
        var source = new SceneImageSource(CutContainer, descriptor, null, derivation: derivation,
            origin: SceneImageOrigin.Derived);
        return new SceneImage(name, source);
    }

    /// <summary>A derived image of a floor or ceiling tile (<see cref="TravelsSceneLook" />).</summary>
    /// <param name="name">The image's name.</param>
    /// <param name="tile">The tile.</param>
    /// <param name="reason">Why, a phrase.</param>
    /// <returns>The image.</returns>
    public static SceneImage Tile(string name, TravelsSceneTile tile, string reason)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(tile);
        var descriptor = Descriptor(tile.Width, tile.Height, tile.HasTransparency);
        var png = TruecolorPngEncoder.Encode(tile.Width, tile.Height, tile.Rgba, alpha: true);
        var details = new JsonObject
        {
            ["picture"] = tile.Picture,
            ["farRow"] = tile.FarRow,
            ["nearRow"] = tile.NearRow,
            ["horizon"] = tile.Horizon,
            ["width"] = tile.Width,
            ["height"] = tile.Height,
            ["pictureRgbaSha256"] = tile.PictureSha256
        };
        var recipe = tile.Unevened is null ? TravelsSceneLook.TileRecipe : TravelsSceneLook.EvenedTileRecipe;
        var derivation = new SceneImageDerivation(recipe, Array.Empty<int>(),
            details.ToJsonString(), reason, new SceneImagePayload(PngContainer, png), descriptor);
        var source = new SceneImageSource(TileContainer, descriptor, null, derivation: derivation,
            origin: SceneImageOrigin.Derived);
        return new SceneImage(name, source);
    }

    /// <summary>
    ///     A derived image of a flattened brick side wall (<see cref="TravelsSceneSideWall" />): its payload is the
    ///     face's picture, the tile evened; its details the side wall's columns, the point its brick lines meet at, the
    ///     period, the cut, the slopes, the size, the fit, the gain levels and the sheet's digest. DERIVED: every texel
    ///     is a sheet pixel scaled in brightness, taken along the wall by this app's rule.
    /// </summary>
    /// <param name="name">The image's name.</param>
    /// <param name="face">The flattened wall face.</param>
    /// <param name="reason">Why the image is taken, a phrase.</param>
    /// <returns>The image.</returns>
    /// <exception cref="ArgumentNullException">The name or the face is null.</exception>
    /// <exception cref="ArgumentException">The face is not a flattened brick side wall.</exception>
    public static SceneImage Flattened(string name, TravelsSceneWallFace face, string reason)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(face);
        var tile = face.Flat ?? throw new ArgumentException("The wall face is not a flattened brick side wall.",
            nameof(face));
        var descriptor = Descriptor(face.ImageWidth, face.ImageHeight, face.HasTransparency);
        var png = TruecolorPngEncoder.Encode(face.ImageWidth, face.ImageHeight, face.ImageRgba(), alpha: true);
        var details = new JsonObject
        {
            ["picture"] = tile.Picture,
            ["columns"] = new JsonArray(tile.First, tile.Last),
            ["point"] = new JsonArray(tile.PointX, tile.PointY),
            ["periodLag"] = tile.PeriodLag,
            ["periodLog"] = tile.PeriodLog,
            ["cut"] = new JsonArray(tile.CutFirst, tile.CutLast),
            ["slopes"] = new JsonArray(tile.S0, tile.S1),
            ["width"] = tile.Width,
            ["height"] = tile.Height,
            ["fit"] = new JsonArray(tile.FitA, tile.FitB),
            ["gainLevels"] = tile.GainLevels,
            ["pictureRgbaSha256"] = tile.PictureSha256
        };

        // The picture drawn is the edge-flattened tile when the face holds one (TravelsSceneEdgeWall); the brick-lines
        // numbers above stay, as the game lens reads that tile.
        var recipe = TravelsSceneSideWall.Recipe;
        if (face.Edges is { } edges)
        {
            recipe = TravelsSceneEdgeWall.Recipe;
            details["edges"] = new JsonObject
            {
                ["freeColumns"] = new JsonArray(edges.FreeFirst, edges.FreeLast),
                ["top"] = new JsonArray(edges.TopA, edges.TopB),
                ["bottom"] = new JsonArray(edges.BottomA, edges.BottomB),
                ["strip"] = new JsonArray(edges.StripWidth, edges.Rows),
                ["measuredColumns"] = edges.MeasureColumns,
                ["mortarRows"] = new JsonArray(edges.Mortar.First, edges.Mortar.Second, edges.Mortar.Third),
                ["start"] = edges.Start,
                ["period"] = edges.Period,
                ["target"] = new JsonArray(edges.Target.R, edges.Target.G, edges.Target.B),
                ["darkening"] = new JsonArray(edges.Darkening
                    .Select(static line => (JsonNode)new JsonArray(line.A, line.B)).ToArray()),
                ["border"] = new JsonArray(edges.BorderTop, edges.BorderBottom),
                ["gains"] = new JsonArray(edges.GainMin, edges.GainMax),
                ["clamped"] = edges.Clamped,
                ["gainLevels"] = edges.GainLevels
            };
        }

        AddLensArt(details, face);
        var derivation = new SceneImageDerivation(recipe, Array.Empty<int>(),
            details.ToJsonString(), reason, new SceneImagePayload(PngContainer, png), descriptor);
        var source = new SceneImageSource(FlattenedContainer, descriptor, null, derivation: derivation,
            origin: SceneImageOrigin.Derived);
        return new SceneImage(name, source);
    }

    /// <summary>
    ///     A derived image of a flattened ice side wall (<see cref="TravelsSceneIceWall" />): its payload is the face's
    ///     picture, the tile followed by its mirror image when mirrored; its details the side wall's columns, the point
    ///     its fitted edges meet at, the distances to the near and far edges, the tile's share of the length, the cut,
    ///     the tile's width, the mirror, the picture's size, the brick share that confirmed the rule and the sheet's
    ///     digest. DERIVED: every texel is a sheet pixel, its color unchanged, taken along the wall by this app's rule.
    /// </summary>
    /// <param name="name">The image's name.</param>
    /// <param name="face">The flattened ice wall face.</param>
    /// <param name="reason">Why the image is taken, a phrase.</param>
    /// <returns>The image.</returns>
    /// <exception cref="ArgumentNullException">The name or the face is null.</exception>
    /// <exception cref="ArgumentException">The face is not a flattened ice side wall.</exception>
    public static SceneImage FlattenedIce(string name, TravelsSceneWallFace face, string reason)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(face);
        var ice = face.Ice ?? throw new ArgumentException("The wall face is not a flattened ice side wall.",
            nameof(face));
        var descriptor = Descriptor(face.ImageWidth, face.ImageHeight, face.HasTransparency);
        var png = TruecolorPngEncoder.Encode(face.ImageWidth, face.ImageHeight, face.ImageRgba(), alpha: true);
        var details = new JsonObject
        {
            ["picture"] = ice.Picture,
            ["columns"] = new JsonArray(ice.First, ice.Last),
            ["edgePoint"] = new JsonArray(ice.EdgeColumn, ice.EdgeRow),
            ["distances"] = new JsonArray(ice.DNear, ice.DFar),
            ["tileShare"] = ice.TileShare,
            ["cut"] = new JsonArray(ice.CutFirst, ice.CutLast),
            ["tileWidth"] = ice.TileWidth,
            ["mirrored"] = ice.Mirrored,
            ["width"] = ice.Width,
            ["height"] = ice.Height,
            ["brickShare"] = ice.BrickShare,
            ["pictureRgbaSha256"] = ice.PictureSha256
        };
        AddLensArt(details, face);
        var derivation = new SceneImageDerivation(TravelsSceneIceWall.Recipe, Array.Empty<int>(),
            details.ToJsonString(), reason, new SceneImagePayload(PngContainer, png), descriptor);
        var source = new SceneImageSource(FlattenedIceContainer, descriptor, null, derivation: derivation,
            origin: SceneImageOrigin.Derived);
        return new SceneImage(name, source);
    }

    /// <summary>
    ///     Under the game lens, the side art the image holds in its right half (<see cref="TravelsSceneLensArt" />), as
    ///     the details' <c>lensArt</c>; nothing for a face without one.
    /// </summary>
    private static void AddLensArt(JsonObject details, TravelsSceneWallFace face)
    {
        if (face.LensArt is { } art)
        {
            details["lensArt"] = LensArtNode(art);
        }
    }

    /// <summary>A side art's numbers as a payload object.</summary>
    /// <param name="art">The side art.</param>
    /// <returns>The object.</returns>
    internal static JsonObject LensArtNode(TravelsSceneLensArt art)
    {
        ArgumentNullException.ThrowIfNull(art);
        return new JsonObject
        {
            ["recipe"] = TravelsSceneLensArt.Recipe,
            ["atlas"] = new JsonArray(art.AtlasWidth, art.Height),
            ["art"] = new JsonArray(art.Width, art.Height),
            ["ordinaryRepeats"] = new JsonArray(art.ColumnRepeat, art.RowRepeat),
            ["span"] = TravelsSceneLensArt.Span,
            ["point"] = new JsonArray(art.PointX, art.PointY),
            ["slopes"] = new JsonArray(art.SlopeLow, art.SlopeHigh),
            ["distanceNear"] = art.DistanceNear,
            ["periodLog"] = art.PeriodLog,
            ["mirrorX"] = art.MirrorX,
            ["gap"] = TravelsSceneLensArt.Gap,
            ["rightColumns"] = new JsonArray(art.RightColumns.First, art.RightColumns.Last),
            ["leftColumns"] = new JsonArray(art.LeftColumns.First, art.LeftColumns.Last),
            ["colors"] = art.Colors
        };
    }

    /// <summary>
    ///     The descriptor of a produced RGBA image, its color space with <see cref="ColorSpaceEvidence" />.
    /// </summary>
    /// <param name="width">The width.</param>
    /// <param name="height">The height.</param>
    /// <param name="transparent">Whether a pixel has alpha 0 (straight alpha); else the alpha is opaque.</param>
    /// <returns>The descriptor.</returns>
    public static SceneTextureDescriptor Descriptor(int width, int height, bool transparent)
    {
        return Descriptor(width, height, transparent, ColorSpaceEvidence);
    }

    /// <summary>The descriptor of a produced RGBA image whose color space has its own evidence.</summary>
    /// <param name="width">The width.</param>
    /// <param name="height">The height.</param>
    /// <param name="transparent">Whether a pixel has alpha 0 (straight alpha); else the alpha is opaque.</param>
    /// <param name="colorSpaceEvidence">Why the color space is sRGB (Assumed).</param>
    /// <returns>The descriptor.</returns>
    public static SceneTextureDescriptor Descriptor(int width, int height, bool transparent,
        string colorSpaceEvidence)
    {
        var alpha = SceneAlphaMeaning.Opaque;
        if (transparent)
        {
            alpha = SceneAlphaMeaning.Straight;
        }

        return new SceneTextureDescriptor(width, height, bitsPerPixel: 32, channels: SceneTextureChannels.Rgba,
            colorSpace: SceneColorSpace.Srgb, colorSpaceProvenance: SceneValueProvenance.Assumed,
            colorSpaceEvidence: colorSpaceEvidence, alphaMeaning: alpha, layout: "row-major");
    }
}
