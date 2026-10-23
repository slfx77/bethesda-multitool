namespace BethesdaMultitool.Core.Media.Music;

/// <summary>
///     One OPL2 register write <see cref="HmiOpl2Driver" /> made, in the order it made them.
/// </summary>
/// <param name="Tick">
///     The song tick of the message that caused it (120 Hz player ticks), or <see cref="HmiOpl2Driver.BootTick" /> for
///     the driver's init writes before the song.
/// </param>
/// <param name="IndexInTick">
///     Its place among the writes of that tick, from 0: the driver's port writer takes the same time for every write
///     (fmmidi.com 0x1D64..0x1D9D), so <see cref="OplWriteTiming" /> places a write by this index.
/// </param>
/// <param name="Register">The register (0x00 to 0xFF; OPL2 has one bank).</param>
/// <param name="Value">The value written.</param>
/// <param name="Cause">The rule that made it.</param>
/// <param name="Voice">The voice (0 to 8) it serves, or -1 for an init write.</param>
internal readonly record struct OplWrite(long Tick, int IndexInTick, byte Register, byte Value, OplWriteCause Cause,
    int Voice);
