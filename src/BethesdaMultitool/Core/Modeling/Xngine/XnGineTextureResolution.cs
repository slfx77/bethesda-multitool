using System.Numerics;
using BethesdaMultitool.Core.Formats.Battlespire;
using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Modeling.Xngine;

/// <summary>
///     What one primitive's texture key resolved to (cut-1c plan section 5), in primitive order: the material name, the
///     base color factor, the image and palette it binds, the texel size its portable UVs divide by, and why when nothing
///     resolved.
/// </summary>
/// <param name="Key">The primitive's texture key.</param>
/// <param name="Kind">How the key resolved.</param>
/// <param name="MaterialName">The material's name: <c>TEXTURE.aaa#r</c>, or for Battlespire the BSI stem or <c>color_xxxx</c>.</param>
/// <param name="BaseColor">The linear base color factor (white unless <see cref="XnGineTextureResolutionKind.Solid" />).</param>
/// <param name="ImageIndex">The document image the material binds, or null.</param>
/// <param name="PaletteIndex">The document palette the image or solid color came from, or null.</param>
/// <param name="Width">The texel width the portable UVs divide by.</param>
/// <param name="Height">The texel height the portable UVs divide by.</param>
/// <param name="SizeProvenance">Authored for a resolved image's own size, Assumed for a swatch or the fallback.</param>
/// <param name="SizeSource">Where the size came from: <c>image</c>, <c>solid-swatch</c> or <c>fallback</c>.</param>
/// <param name="Reason">Why nothing was bound (Missing or Untextured), or null.</param>
internal sealed record XnGineTextureResolution(
    XnGineTextureKey Key,
    XnGineTextureResolutionKind Kind,
    string MaterialName,
    Vector4 BaseColor,
    int? ImageIndex,
    int? PaletteIndex,
    int Width,
    int Height,
    SceneValueProvenance SizeProvenance,
    string SizeSource,
    string? Reason)
{
    /// <summary>
    ///     The TEXTURE record header's i16 at +0x18 (<c>DaggerfallTextureRecordHeader.ScaleX</c>) of an
    ///     <see cref="XnGineTextureResolutionKind.Image" /> resolution of a Daggerfall or Redguard archive key, or null
    ///     (a solid swatch, a Battlespire key, an unresolved key). RG.EXE sizes a flat by it (0x34D84F).
    /// </summary>
    public short? RecordScaleX { get; init; }

    /// <summary>
    ///     How a Battlespire stem found its BSI.BSA entry (<see cref="BattlespireBsiLookup" />): the entry and the rule, or
    ///     that no entry matches; null for every other key (a color key, an undecodable key, a stem whose entry could not be
    ///     read, a Daggerfall or Redguard key).
    /// </summary>
    public BattlespireTextureLookup? BattlespireLookup { get; init; }

    /// <summary>
    ///     The 16-bit fill word a Battlespire <see cref="XnGineTextureResolutionKind.Solid" /> resolution draws: a color
    ///     key's low word, or GAME.EXE's 0xFFFE for a stem no BSI.BSA entry matches
    ///     (<see cref="BattlespireTextureName.UnresolvedFillWord" />); null for every other resolution.
    /// </summary>
    public ushort? BattlespireFillWord { get; init; }

    /// <summary>
    ///     The TEXTURE set a Daggerfall key is drawn from when the read's context remaps its stored set
    ///     (<see cref="XnGineTextureRequest.Variants" />, B5), or null when it draws its stored set.
    /// </summary>
    public int? DrawnArchive { get; init; }
}
