namespace BethesdaMultitool.Core.Formats.Xngine.Flic;

/// <summary>
///     Whose drawing a FLIC decode reproduces. The FLC format defines every pixel a chunk writes, but a game shows the
///     pixels its own player writes, and Arena's player writes some of them differently. Callers choose by the game the
///     source declares (<see cref="FlicPlaybackRouting" />); the default is <see cref="Format" />, the decode as it was
///     before this choice existed.
/// </summary>
internal enum FlicPlayback
{
    /// <summary>
    ///     The FLC format: a DELTA_FLC repeat packet writes its pixel pair as many times as it says. Daggerfall's and
    ///     Battlespire's players draw exactly this (FALL.EXE fills with <c>rep stosw</c> of the pair at linear 0xCE483;
    ///     GAME.EXE writes the pair byte by byte, read 2026-10-13), and it is the decode of every source whose player has
    ///     not been read.
    /// </summary>
    Format,

    /// <summary>
    ///     Arena's player, ACD.EXE on the CD (A.EXE v1.06 and v1.04 carry the same decoder and fill bytes): a DELTA_FLC
    ///     repeat packet goes through the runtime's doubleword fill, which writes a pair of two different bytes wrongly
    ///     unless it starts at an even canvas offset with an even number of pairs. <see cref="FlicFile" />'s delta decoder
    ///     states the rule and its evidence.
    /// </summary>
    ArenaAcd
}
