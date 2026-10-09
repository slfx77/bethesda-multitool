using Slfx77.Multitool.Core.Documents;
using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Modeling.Scene.Arena;

/// <summary>
///     The document diagnostics the Arena scene readers raise (cut-2 SCENE-3D plan, slice S5), each code at most once per
///     document. Every message is raw text.
/// </summary>
internal static class ArenaSceneDiagnostics
{
    /// <summary>What the voxel geometry approximates or chooses (stated once per document).</summary>
    public const string GeometryAssumed = "bmt.arena.geometry-assumed";

    /// <summary>A level's .INF is missing or unreadable, so its slots resolve to no image.</summary>
    public const string InfUnavailable = "bmt.arena.inf-unavailable";

    /// <summary>A level without INFO (a city block or a wilderness chunk) is textured through the default .INF.</summary>
    public const string DefaultInf = "bmt.arena.default-inf";

    /// <summary>The palette (PAL.COL) is missing or malformed, so no slot carries an image.</summary>
    public const string PaletteUnavailable = "bmt.arena.palette-unavailable";

    /// <summary>Slots whose image is missing, unreadable or names a tile its .SET does not hold.</summary>
    public const string TextureUnresolved = "bmt.arena.texture-unresolved";

    /// <summary>Texture ids the game wraps modulo 64 or sends to slot 0 (the assembly's census).</summary>
    public const string TextureClamped = "bmt.arena.texture-clamped";

    /// <summary>Chasms or raised platforms whose .INF declares no matching texture.</summary>
    public const string DirectiveTextureMissing = "bmt.arena.directive-texture-missing";

    /// <summary>Flats drawn as camera-plane billboards (slice B11), with what they draw.</summary>
    public const string FlatsDrawn = "bmt.arena.flats-drawn";

    /// <summary>Entities, entity-hook words and deleted FLOR flats kept as marker rows, never drawn.</summary>
    public const string FlatsMarkers = "bmt.arena.flats-markers";

    /// <summary>Flat placements that draw nothing: an index past the list, a missing file, not a flat image.</summary>
    public const string FlatsUnresolved = "bmt.arena.flats-unresolved";

    /// <summary>Flats drawn untextured (white): their pixels or the palette did not resolve.</summary>
    public const string FlatsUntextured = "bmt.arena.flats-untextured";

    /// <summary>What a static scene does not show of the flats: light levels, the eye-height pass split, puddles.</summary>
    public const string FlatsStatic = "bmt.arena.flats-static";

    /// <summary>@FLATS names holding whitespace, which the game's tokenizer reads differently (CRYSTAL3.INF).</summary>
    public const string FlatsInfNames = "bmt.arena.flats-inf-names";

    /// <summary>MAP1 flat words whose high byte is not 0x80 (BLANK.MIF's junk plane).</summary>
    public const string FlatsJunkWords = "bmt.arena.flats-junk-words";

    /// <summary>MAP1 voxels of the undocumented nibbles 0xC, 0xE and 0xF are kept as native rows and not drawn.</summary>
    public const string UnknownVoxels = "bmt.arena.unknown-voxels";

    /// <summary>MAP2 voxels with a zero texture byte are skipped (their meaning is not established).</summary>
    public const string Map2ZeroTexture = "bmt.arena.map2-zero-texture";

    /// <summary>Markers (start points, locks, triggers, targets, doors, transitions) are kept as native rows.</summary>
    public const string MarkersNative = "bmt.arena.markers-native";

    /// <summary>The FLAT, INNS, LOOT and STOR chunks are kept raw.</summary>
    public const string UndecodedChunks = "bmt.arena.undecoded-chunks";

    /// <summary>A level builds no geometry; its scene holds a node without a mesh.</summary>
    public const string LevelEmpty = "bmt.arena.level-empty";

    /// <summary>The map header's level count differs from the LEVL blocks the file carries.</summary>
    public const string DeclaredLevels = "bmt.arena.declared-levels";

    /// <summary>A wilderness chunk carries bytes after its RLE stream, which the game does not read.</summary>
    public const string TrailingBytes = "bmt.arena.rmd-trailing-bytes";

    /// <summary>Creates a diagnostic with raw text.</summary>
    /// <param name="code">The code.</param>
    /// <param name="message">The raw message.</param>
    /// <returns>The diagnostic.</returns>
    public static SceneDiagnostic Create(string code, string message)
    {
        return new SceneDiagnostic(code, DocumentText.Raw(message));
    }
}
