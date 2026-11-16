using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Imaging;
using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Modeling.Scene.Travels;

/// <summary>
///     The images of a Stormhold or Dawnstar map model: derived images whose payload is a PNG of the cut pixels, or of
///     one derived color, written unchanged.
/// </summary>
/// <remarks>
///     <para>
///         <b>Derived, with no input image.</b> The source pictures are not images of the document, so each derivation
///         lists no input index (Shared permits that for a procedural source) and its details name the picture, the
///         rectangle or rows, and the digest of the picture's decoded RGBA. The payload is an RGBA PNG of the cut as it
///         is: nothing is scaled, filtered or recolored.
///     </para>
/// </remarks>
internal static class TravelsSceneImages
{
    /// <summary>The container of every payload.</summary>
    public const string PngContainer = "png";

    /// <summary>The container identity of a cut image.</summary>
    public const string CutContainer = "bmt.travels.picture-cut";

    /// <summary>The container identity of a derived color.</summary>
    public const string ColorContainer = "bmt.travels.derived-color";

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

    /// <summary>A derived 1 x 1 image of one color.</summary>
    /// <param name="name">The image's name.</param>
    /// <param name="color">The color.</param>
    /// <param name="picture">The picture the color is the mean of.</param>
    /// <param name="firstRow">The first row of the mean.</param>
    /// <param name="lastRow">The last row of the mean.</param>
    /// <param name="reason">Why, a phrase.</param>
    /// <returns>The image.</returns>
    public static SceneImage Color(string name, TravelsSceneColor color, string picture, int firstRow, int lastRow,
        string reason)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(picture);
        var descriptor = Descriptor(1, 1, false);
        byte[] pixel = [color.R, color.G, color.B, 255];
        var png = TruecolorPngEncoder.Encode(1, 1, pixel, alpha: true);
        var details = new JsonObject
        {
            ["picture"] = picture,
            ["firstRow"] = firstRow,
            ["lastRow"] = lastRow,
            ["rgb"] = new JsonArray(color.R, color.G, color.B)
        };
        var derivation = new SceneImageDerivation(TravelsSceneArt.ColorRecipe, Array.Empty<int>(),
            details.ToJsonString(), reason, new SceneImagePayload(PngContainer, png), descriptor);
        var source = new SceneImageSource(ColorContainer, descriptor, null, derivation: derivation,
            origin: SceneImageOrigin.Derived);
        return new SceneImage(name, source);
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
