namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>
///     Coarse classification of an <see cref="AssetNode" />, chosen by name in
///     <see cref="AssetTreeBuilder" />, and for a nameless archive entry by its container and first bytes
///     (the browser's content sniff). The
///     buckets are deliberately game-agnostic: the classic-game formats map into these same
///     buckets as support lands (Daggerfall FRM/CIF/CFA/DFA/TIL/RCI → <see cref="Sprite" />,
///     Arena VOC/ACM → <see cref="Audio" />, MVE/FLC/VID → <see cref="Video" />) rather than
///     growing per-game kinds. <see cref="Actor" /> is the one kind no extension yields: it names a
///     record a plugin's node lists (<see cref="AssetActorBranch" />), not a file.
/// </summary>
public enum AssetNodeKind
{
    /// <summary>Virtual directory synthesized from path segments; no payload of its own.</summary>
    Folder,

    /// <summary>Container archive (BSA/BA2); browsable as a nested tree once archive expansion lands.</summary>
    Archive,

    /// <summary>Plugin master/file (ESM/ESP).</summary>
    Plugin,

    /// <summary>
    ///     Texture image (DDS/DDX/PNG/TGA/BMP/TIFF/JPEG/GIF, Daggerfall TEXTURE.nnn, Redguard TEXBSI, Shadowkey ZTX), and
    ///     a nameless archive entry whose head is a DDS.
    /// </summary>
    Texture,

    /// <summary>
    ///     3D model (NIF/GLB/glTF, the XnGine .3D and .3DC, Shadowkey's models.huge), and a nameless archive entry whose
    ///     head is a NetImmerse/Gamebryo file or an XnGine mesh.
    /// </summary>
    Model,

    /// <summary>
    ///     Audio (WAV/MP3/OGG/XMA; classic VOC/ACM, HMI/XMI/MID music, an XnGine .SND bank), and a nameless entry of an
    ///     XnGine .SND bank or whose head is a RIFF WAVE.
    /// </summary>
    Audio,

    /// <summary>Video (BIK; classic MVE/FLC/CEL/VID/SMK; BK2, listed with no decoder).</summary>
    Video,

    /// <summary>
    ///     2D sprite/cel data (classic FRM and its .FR0-.FR5 directions, RIX, CIF/CFA/DFA, IMG/MNU/SET, ZAR/TIL/SPR, RCI,
    ///     BSI, GXA, CUS, Daggerfall's SKYnn.DAT).
    /// </summary>
    Sprite,

    /// <summary>
    ///     A level or world map: every file the 2D level view draws (Level2DViewPolicy) and the levels only the 3D
    ///     level pane draws (Redguard .RGM, Daggerfall .RMB/.RDB, Battlespire .BS6, Arena .MIF/.RMD, ...).
    /// </summary>
    Map,

    /// <summary>Human-readable text/config (TXT/MSG/INI/CFG/XML/JSON/LST/GAM).</summary>
    Text,

    /// <summary>Save game (FOS/FXS).</summary>
    Save,

    /// <summary>Anything unclassified — listed and extractable, but with no preview.</summary>
    Raw,

    /// <summary>
    ///     An actor (an NPC_ or CREA record) of the plugin the Data pane opened, listed under that plugin's node from the
    ///     Actors tab's record source (plan slice A9). <see cref="AssetTreeBuilder" /> never produces one: an actor has no
    ///     payload to extract and no export check, and it previews through the Actors tab's viewer route.
    /// </summary>
    Actor
}
