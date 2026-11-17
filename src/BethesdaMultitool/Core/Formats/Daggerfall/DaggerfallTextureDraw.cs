namespace BethesdaMultitool.Core.Formats.Daggerfall;

/// <summary>
///     How FALL.EXE 1.07 draws a record of a TEXTURE.nnn set, as far as its program and data were read
///     (<see cref="DaggerfallTextureDraws" />; docs/formats/reference/daggerfall.md keeps the reads). The record does
///     not say: the draw decides whether texel value 0 is drawn.
/// </summary>
internal enum DaggerfallTextureDraw
{
    /// <summary>No draw of the set was read: index 0 is shown as palette entry 0, our choice.</summary>
    NoUseRead,

    /// <summary>A flat, a figure that faces the camera: the game's flat rasterizers skip texel value 0.</summary>
    Flat,

    /// <summary>A 2D picture on screen (an inventory or paper doll picture): the game's blits skip value 0.</summary>
    Picture,

    /// <summary>A model face or the ground: the game draws value 0 as palette entry 0, with no test.</summary>
    Face,

    /// <summary>
    ///     Both a flat and a model face: archive 53, records 21 and 24, signs placed as flats and on models.
    /// </summary>
    FlatAndFace
}
