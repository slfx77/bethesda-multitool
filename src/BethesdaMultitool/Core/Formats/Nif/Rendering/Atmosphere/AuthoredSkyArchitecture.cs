using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Atmosphere;

/// <summary>
///     Game-scoped boundary for authored-sky architectural replacements. Weather parsing, semantic
///     time-band sampling, cloud layers, and telemetry remain independent of this policy.
/// </summary>
internal static class AuthoredSkyArchitecture
{
    internal const string EnvironmentVariableName = EnvironmentVariables.Viewer.AuthoredSky;

    /// <summary>
    ///     Exact tri-state override: <c>1</c> forces the authored path, <c>0</c> forces the
    ///     compatibility path, and unset/anything else uses the game-scoped default. Keeping zero
    ///     distinct from unset provides a real control run after a candidate is promoted, except for
    ///     Fallout 76: there the override decides only whether the DALC cube is uploaded, so 0 and
    ///     unset draw the same sky term, and 1 draws the cube's six faces (a diagnostic). No setting
    ///     restores Fallout 76's pre-fix look.
    /// </summary>
    // Read on demand rather than caching at type initialization so tests and diagnostic sessions
    // can change the override without depending on class-load order.
    internal static bool? ExplicitOverride => EnvironmentVariables.Get(EnvironmentVariableName) switch
    {
        "1" => true,
        "0" => false,
        _ => null
    };

    /// <summary>
    ///     Atmosphere.nif remains an explicit candidate until a game-specific capture matrix proves
    ///     the renderer's blend-weight interpretation. Decoding retail geometry alone is not visual
    ///     parity evidence.
    /// </summary>
    internal static bool ShouldLoadAtmosphereNif(BethesdaGame game, bool? explicitOverride)
    {
        _ = game; // retained at the policy seam for a future evidence-backed per-game promotion
        return explicitOverride == true;
    }

    /// <summary>
    ///     Skyrim's DALC cube is scene lighting, enabled independently of the authored Atmosphere.nif
    ///     replacement. Fallout 76 packs a DALC cube too, but its programs do not evaluate it; its
    ///     exteriors are lit by the sky term (Fallout76ExteriorAmbient) through
    ///     SelectDirectionalAmbientRowsForUpload. Other modern families keep the opt-in boundary. The
    ///     override 1 uploads any game's cube; a null result makes shaders consume the flat AmbientColor.
    /// </summary>
    internal static AtmosphereState.ResolvedAmbientCube? SelectDirectionalAmbientForUpload(
        BethesdaGame game,
        bool? explicitOverride,
        AtmosphereState.ResolvedAmbientCube? directionalAmbient)
    {
        return explicitOverride ?? game is BethesdaGame.Skyrim
            ? directionalAmbient
            : null;
    }

    /// <summary>
    ///     The mode-1 rows a frame uploads: Skyrim's retail affine DALC transform; for Fallout 76 with no cube selected
    ///     for upload, the sky term in stored units (Fallout76ExteriorAmbient.StoredRows with ExteriorFactor);
    ///     otherwise none. An uploaded cube (the override at 1) keeps the six-face path.
    /// </summary>
    internal static SkyrimDirectionalAmbientTransform? SelectDirectionalAmbientRowsForUpload(
        BethesdaGame game,
        AtmosphereState.ResolvedAmbientCube? uploadedCube,
        Fallout76SkyAmbientTerm? fallout76SkyAmbient)
    {
        if (SkyrimDirectionalAmbientTransform.TryCreate(game, uploadedCube, out var skyrim))
        {
            return skyrim;
        }

        return game == BethesdaGame.Fallout76 && uploadedCube is null && fallout76SkyAmbient is { } term
            ? Fallout76ExteriorAmbient.StoredRows(term, Fallout76ExteriorAmbient.ExteriorFactor)
            : null;
    }
}
