using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Formats.Redguard;
using BethesdaMultitool.Core.Imaging;

namespace BethesdaMultitool.Core.Worlds.Redguard;

/// <summary>The texture set and palette a terrain's surface layer is drawn through on the map.</summary>
/// <param name="Textures">The tile's texture set (<c>3dart\TEXTURE.302</c> on retail).</param>
/// <param name="Palette">The world's palette.</param>
/// <param name="TextureName">The texture file's name as the install spells it.</param>
/// <param name="PaletteName">The palette file's name as the install spells it.</param>
internal sealed record RedguardWorldSurfaceArt(
    DaggerfallTextureFile Textures,
    Palette Palette,
    string TextureName,
    string PaletteName);

/// <summary>
///     One loaded Redguard world document: the map every view of it reads, the WORLD.INI world it is shown under, the
///     terrain the scene reader's plan places, the art its surface is drawn through on the map, and the sky its scene is
///     drawn over.
/// </summary>
/// <param name="Document">The document.</param>
/// <param name="Map">The map's catalog summary (its plan and registrations).</param>
/// <param name="Rgm">The parsed map.</param>
/// <param name="World">The document's WORLD.INI world, or null for an unregistered map.</param>
/// <param name="StartMarker">
///     The MPMK slot WORLD.INI's <c>start_marker</c> names when the document's world is <c>start_world</c>, else null.
/// </param>
/// <param name="Terrain">The plan's parsed WLD, or null.</param>
/// <param name="TerrainName">The WLD's file name, or null.</param>
/// <param name="TerrainReason">Why a terrain the plan names is not loaded, or null.</param>
/// <param name="SurfaceArt">The surface's texture set and palette, or null.</param>
/// <param name="SurfaceArtReason">Why the surface is drawn in diagnostic hues, or null.</param>
/// <param name="Sky">The document world's sky as RG.EXE draws it (<see cref="RedguardWorldSky" />), or null.</param>
/// <param name="SkyReason">Why the scene shows no RG.EXE background, or null.</param>
internal sealed record RedguardWorldLevel(
    RedguardWorldDocument Document,
    RedguardWorldMapSummary Map,
    RedguardRgmFile Rgm,
    RedguardWorld? World,
    int? StartMarker,
    RedguardWldFile? Terrain,
    string? TerrainName,
    string? TerrainReason,
    RedguardWorldSurfaceArt? SurfaceArt,
    string? SurfaceArtReason,
    RedguardSkyRenderer? Sky = null,
    string? SkyReason = null);
