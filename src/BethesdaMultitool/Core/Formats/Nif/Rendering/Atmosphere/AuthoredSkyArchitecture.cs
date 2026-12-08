using BethesdaMultitool.Core.Formats.Nif.Decoding;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Inspection;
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

    internal static bool UsesFixedAtmosphereNif(BethesdaGame? game) =>
        game is BethesdaGame.Oblivion or BethesdaGame.Fallout3 or BethesdaGame.FalloutNewVegas or BethesdaGame.Skyrim;

    // Oblivion.exe 0x53B5D7–0x53B619 selects one root geometry, or exactly slot zero of a node root.
    // The stream carries no SkyShaderProperty. The engine assigns type 2 to that geometry at 0x4064AE.
    internal static int? OblivionAtmosphereBlock(byte[] data, NifInfo info)
    {
        if (info.Blocks.Count == 0) return null;
        var last = info.Blocks[^1];
        var footerOffset = checked(last.DataOffset + last.Size);
        var roots = NifFooterReader.Read(data, info.IsBigEndian, footerOffset, info.Blocks.Count).Roots;
        if (roots.Count != 1) return null;
        var root = info.Blocks[roots[0]];
        if (!NifSceneGraphWalker.NodeTypes.Contains(root.TypeName)) return root.Index;

        var children = NifSceneGraphBlockReader.ParseNodeChildren(data, root, info.BsVersion, info.BinaryVersion,
            info.IsBigEndian, info.HasInlineStrings, preserveNullSlots: true);
        return children is { Count: > 0 } && (uint)children[0] < (uint)info.Blocks.Count ? children[0] : null;
    }

    /// <summary>
    ///     Oblivion, Fallout 3, New Vegas and Skyrim load their fixed atmosphere model. Other titles retain their candidate until
    ///     a capture proves the renderer's blend-weight interpretation. Decoding retail geometry alone is not visual
    ///     parity evidence. Morrowind's two vertex groups are directly written by its weather manager.
    /// </summary>
    internal static bool ShouldLoadAtmosphereNif(BethesdaGame game, bool? explicitOverride)
    {
        return UsesFixedAtmosphereNif(game) || (explicitOverride ?? game == BethesdaGame.Morrowind);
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
