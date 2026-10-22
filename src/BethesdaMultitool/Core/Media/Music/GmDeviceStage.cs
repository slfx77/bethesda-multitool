using System.Globalization;
using BethesdaMultitool.Core.Formats.Audio;

namespace BethesdaMultitool.Core.Media.Music;

/// <summary>
///     The General MIDI device's input stage (TestOutput/quiet-music-investigation-20261020/DESIGN.md section 3, S2):
///     which of the messages FALL.EXE's player hands the MIDI driver reach a General MIDI synthesizer. At master volume
///     128 (a loaded save whose music slider was never moved; <see cref="HmiPlayer.LoadedSaveMasterVolume" />) the engine
///     sends a CC 7 of 127, and a drum note of velocity 127 while the drum volume is 128, with a data byte of 128. A MIDI
///     byte stream reads 0x80 as a status byte, so DOSBox-X's MIDI parser and an MPU-401 synthesizer lose the message:
///     dropping exactly those messages reproduces the game's master-128 captures A and C on the captured synthesizer
///     (TestOutput/daggerfall-music-dosbox-capture-20261016, plan.txt section 4.3 and RESULTS.txt sections 3 and 4). The
///     stage drops every channel message carrying a data byte of 0x80 or more and passes the rest unchanged, SysEx
///     included (its payload is the synthesizer's to read). On MIDI.BSA at master 128 it drops 2,236 messages once
///     through (1,952 CC 7 and 284 drum notes; 2,238 straight through), and none at master 127 or below.
/// </summary>
internal static class GmDeviceStage
{
    /// <summary>The stage's rule, as a render's receipt states it.</summary>
    public const string Rule =
        "a channel message carrying a data byte of 0x80 or more (FALL.EXE at master volume 128) is dropped, as DOSBox-X's MIDI parser and an MPU-401 synthesizer read 0x80 as a status byte and lose the message";

    private const byte SysEx = 0xF0;

    /// <summary>Whether the General MIDI device takes <paramref name="message" />: false for a channel message carrying a data byte of 0x80 or more.</summary>
    /// <param name="message">A message as the player emits it: a channel message, or F0 and a SysEx payload.</param>
    /// <returns>True when the message reaches the synthesizer.</returns>
    /// <exception cref="ArgumentException">The message is empty.</exception>
    public static bool Passes(ReadOnlySpan<byte> message)
    {
        if (message.IsEmpty)
        {
            throw new ArgumentException("A MIDI message holds at least its status byte.", nameof(message));
        }

        return message[0] == SysEx || !message[1..].ContainsAnyInRange((byte)0x80, byte.MaxValue);
    }

    /// <summary>
    ///     A message's kind, as a receipt counts what the stage drops and what the synthesizer ignores: "CC 7",
    ///     "note-on", "drum note-on", "program change", "SysEx" and so on.
    /// </summary>
    /// <param name="message">The message.</param>
    /// <returns>The kind.</returns>
    public static string Describe(ReadOnlySpan<byte> message)
    {
        if (message.IsEmpty)
        {
            return "empty message";
        }

        var status = message[0];
        if (status == SysEx)
        {
            return "SysEx";
        }

        return (status & 0xF0) switch
        {
            0x80 => "note-off",
            0x90 => (status & 0x0F) == HmiPlayer.DrumChannel ? "drum note-on" : "note-on",
            0xA0 => "poly aftertouch",
            0xB0 when message.Length > 1 => string.Create(CultureInfo.InvariantCulture, $"CC {message[1]}"),
            0xC0 => "program change",
            0xD0 => "channel pressure",
            0xE0 => "pitch bend",
            _ => string.Create(CultureInfo.InvariantCulture, $"status 0x{status:X2}")
        };
    }
}
