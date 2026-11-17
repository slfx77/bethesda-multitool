using BethesdaMultitool.Core.Formats.Daggerfall;

namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>
///     The line in the preview (under the picture, after the palette panel; and in `sprite info`) that says what
///     index 0 of a Daggerfall TEXTURE frame is in the game, and so in the preview
///     (<see cref="DaggerfallTextureDraws" />): see-through where the game draws the frame as a flat or a 2D picture,
///     palette entry 0 on model faces or the ground, and a color, said to be ours, where no draw of the set was read.
/// </summary>
internal static class SpriteIndexZeroText
{
    /// <summary>The line of a sprite sheet whose frames are drawn in more than one way.</summary>
    internal const string MixedKey = "AssetPreview_IndexZeroMixed";

    /// <summary>Every key this class uses, for the resource test.</summary>
    internal static IReadOnlyList<string> Keys { get; } =
    [
        "AssetPreview_IndexZeroFlat",
        "AssetPreview_IndexZeroPicture",
        "AssetPreview_IndexZeroFlatAndFace",
        "AssetPreview_IndexZeroFace",
        "AssetPreview_IndexZeroNoUseRead",
        MixedKey
    ];

    /// <summary>The key of the line for one frame's draw.</summary>
    /// <param name="draw">The frame's draw.</param>
    /// <returns>The resource key.</returns>
    internal static string Key(DaggerfallTextureDraw draw) => draw switch
    {
        DaggerfallTextureDraw.Flat => "AssetPreview_IndexZeroFlat",
        DaggerfallTextureDraw.Picture => "AssetPreview_IndexZeroPicture",
        DaggerfallTextureDraw.FlatAndFace => "AssetPreview_IndexZeroFlatAndFace",
        DaggerfallTextureDraw.Face => "AssetPreview_IndexZeroFace",
        DaggerfallTextureDraw.NoUseRead => "AssetPreview_IndexZeroNoUseRead",
        _ => throw new ArgumentOutOfRangeException(nameof(draw))
    };

    /// <summary>The key of a sheet's line: the frames' shared draw, else <see cref="MixedKey" />.</summary>
    /// <param name="draws">Each frame's draw, or null for a picture that is not a Daggerfall TEXTURE set.</param>
    /// <returns>The resource key, or null when there is no line to show.</returns>
    internal static string? SheetKey(IReadOnlyList<DaggerfallTextureDraw>? draws)
    {
        if (draws is null || draws.Count == 0)
        {
            return null;
        }

        foreach (var draw in draws)
        {
            if (draw != draws[0])
            {
                return MixedKey;
            }
        }

        return Key(draws[0]);
    }
}
