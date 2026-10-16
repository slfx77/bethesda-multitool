using System.Globalization;
using System.Text;
using BethesdaMultitool.Core.Formats.Audio;

namespace BethesdaMultitool.Tests.Core.Formats.Audio;

/// <summary>
///     Synthetic XMIDI streams for the playback tests, and readers for what the converter writes: the container Arena
///     ships (FORM XDIR + CAT XMID + FORM XMID + EVNT), a few event builders, an SMF track reader with absolute ticks,
///     and a one-line rendering of a played item ("10:903C64" for a channel message, "10:text:..." for text,
///     "10:marker:loopStart" for a marker) so expected sequences read as lists.
/// </summary>
internal static class XmidiTestFiles
{
    /// <summary>The velocity every note built here plays at.</summary>
    public const byte Velocity = 100;

    /// <summary>The end of track, FF 2F 00.</summary>
    public static byte[] EndOfTrack => [0xFF, 0x2F, 0x00];

    /// <summary>Wraps an EVNT payload in the container Arena ships.</summary>
    public static byte[] Container(byte[] events)
    {
        var evnt = Chunk("EVNT", events);
        var form = Chunk("FORM", [.. "XMID"u8, .. evnt]);
        var cat = Chunk("CAT ", [.. "XMID"u8, .. form]);
        var dir = Chunk("FORM", [.. "XDIR"u8, .. Chunk("INFO", [1, 0])]);
        return [.. dir, .. cat];
    }

    /// <summary>The container around the events built by <paramref name="parts" />, in order.</summary>
    public static byte[] Stream(params byte[][] parts)
    {
        return Container([.. parts.SelectMany(static part => part)]);
    }

    /// <summary>A note on channel 0 with a one-byte duration (below 128).</summary>
    public static byte[] Note(int note, int duration)
    {
        return [0x90, (byte)note, Velocity, (byte)duration];
    }

    /// <summary>A FOR (CC 116) on channel 0.</summary>
    public static byte[] For(int count)
    {
        return [0xB0, XmidiSequence.ForController, (byte)count];
    }

    /// <summary>A NEXT (CC 117) on channel 0.</summary>
    public static byte[] Next(int value)
    {
        return [0xB0, XmidiSequence.NextController, (byte)value];
    }

    /// <summary>One delay byte (1 to 127 ticks).</summary>
    public static byte[] Delay(int ticks)
    {
        return [(byte)ticks];
    }

    /// <summary>Plays the stream built by <paramref name="parts" /> through the converter.</summary>
    public static XmidiPlayback Play(XmidiLoopExport export, params byte[][] parts)
    {
        return XmidiFile.Parse(Stream(parts), "T.XMI").Convert(0, export).Playback;
    }

    /// <summary>Every item of a playback, rendered.</summary>
    public static string[] Items(XmidiPlayback playback)
    {
        return [.. playback.Items.Select(static item => Describe(item.Tick, item.Bytes))];
    }

    /// <summary>The channel messages of a playback (no text or markers), rendered.</summary>
    public static string[] ChannelMessages(XmidiPlayback playback)
    {
        return [.. playback.Items.Where(static item => item.Bytes[0] < 0xF0).Select(static item => Describe(item.Tick, item.Bytes))];
    }

    /// <summary>"tick:9n note vel" as one rendered note-on.</summary>
    public static string On(long tick, int note)
    {
        return string.Create(CultureInfo.InvariantCulture, $"{tick}:90{note:X2}{Velocity:X2}");
    }

    /// <summary>The rendered note-off the driver sends, 8n note 00.</summary>
    public static string Off(long tick, int note)
    {
        return string.Create(CultureInfo.InvariantCulture, $"{tick}:80{note:X2}00");
    }

    /// <summary>The ticks of every note-on of <paramref name="note" />, in play order.</summary>
    public static long[] OnTicks(XmidiPlayback playback, int note)
    {
        return [.. playback.Items.Where(item => item.Bytes is [0x90, var played, > 0] && played == note).Select(static item => item.Tick)];
    }

    /// <summary>One item as "tick:hex" (a message), "tick:text:..." (FF 01), "tick:marker:..." (FF 06) or "tick:metaNN:hex".</summary>
    public static string Describe(long tick, byte[] bytes)
    {
        var culture = CultureInfo.InvariantCulture;
        if (bytes is not [0xFF, var type, ..])
        {
            return string.Create(culture, $"{tick}:{System.Convert.ToHexString(bytes)}");
        }

        var position = 2;
        var length = 0;
        while (position < bytes.Length)
        {
            var b = bytes[position++];
            length = (length << 7) | (b & 0x7F);
            if ((b & 0x80) == 0)
            {
                break;
            }
        }

        var payload = bytes.AsSpan(position, Math.Min(length, bytes.Length - position));
        return type switch
        {
            0x01 => string.Create(culture, $"{tick}:text:{Encoding.Latin1.GetString(payload)}"),
            0x06 => string.Create(culture, $"{tick}:marker:{Encoding.Latin1.GetString(payload)}"),
            _ => string.Create(culture, $"{tick}:meta{type:X2}:{System.Convert.ToHexString(payload)}")
        };
    }

    /// <summary>Reads a format 0 file's one track into (absolute tick, event bytes), the end of track included.</summary>
    public static List<(long Tick, byte[] Event)> ReadTrack(byte[] midi)
    {
        var events = new List<(long, byte[])>();
        var i = 22;
        long tick = 0;
        while (i < midi.Length)
        {
            tick += ReadVariableLength(midi, ref i);
            var status = midi[i];
            if (status == 0xFF)
            {
                var start = i;
                var type = midi[i + 1];
                i += 2;
                var length = ReadVariableLength(midi, ref i);
                i += (int)length;
                events.Add((tick, midi[start..i]));
                if (type == 0x2F)
                {
                    break;
                }
            }
            else if (status is 0xF0 or 0xF7)
            {
                var start = i;
                i++;
                var length = ReadVariableLength(midi, ref i);
                i += (int)length;
                events.Add((tick, midi[start..i]));
            }
            else
            {
                var size = (status & 0xF0) is 0xC0 or 0xD0 ? 2 : 3;
                events.Add((tick, midi[i..(i + size)]));
                i += size;
            }
        }

        return events;
    }

    private static long ReadVariableLength(byte[] bytes, ref int position)
    {
        long value = 0;
        while (true)
        {
            var b = bytes[position++];
            value = (value << 7) | (uint)(b & 0x7F);
            if ((b & 0x80) == 0)
            {
                return value;
            }
        }
    }

    private static byte[] Chunk(string tag, byte[] body)
    {
        return
        [
            .. Encoding.ASCII.GetBytes(tag),
            (byte)(body.Length >> 24), (byte)(body.Length >> 16), (byte)(body.Length >> 8), (byte)body.Length,
            .. body, .. new byte[body.Length & 1]
        ];
    }
}
