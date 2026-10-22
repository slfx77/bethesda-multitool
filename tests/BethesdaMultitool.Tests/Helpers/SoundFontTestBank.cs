using System.Buffers.Binary;
using System.Text;
using BethesdaMultitool.Core.Media.Music;

namespace BethesdaMultitool.Tests.Helpers;

/// <summary>
///     Builds a small SoundFont 2 bank for the General MIDI renderer's default-suite tests, in the layout the owner's
///     Oregon Trail viewer writes and MeltySynth 2.4.1 reads in its tests (C:/dev/Multitool/OTWINRe, 0BSD,
///     src/OregonTrailViewer/Core/Sf2/Sf2Writer.cs and tests/.../MidiPlaybackFixture.cs): RIFF sfbk holding LIST INFO
///     (ifil 2.04, isng, INAM), LIST sdta (smpl: each sample's 16-bit points then 46 zero points) and LIST pdta (phdr,
///     pbag, pmod, pgen, inst, ibag, imod, igen, shdr, each closed by its terminal record).
///     <list type="bullet">
///         <item>Preset 0:0 "Melody": a looped sine of <see cref="MelodyPeriod" /> samples at root key 60, so key 60 sounds 689.06 Hz.</item>
///         <item>Preset 0:1 "Pad": the same sine with a 100 s release (releaseVolEnv 8000 timecents): its tail outlasts 10 s.</item>
///         <item>
///             Preset 128:0 "Drums", the bank MeltySynth's channel 9 selects: a sine of <see cref="DrumPeriod" />
///             samples, an octave above the melody's. With only one preset, MeltySynth's fallback would give the drums
///             the melody's sound, so a test could not tell them apart.
///         </item>
///     </list>
/// </summary>
internal static class SoundFontTestBank
{
    /// <summary>The melodic sample's period in samples: 689.0625 Hz at key 60 and 44,100 Hz.</summary>
    public const int MelodyPeriod = 64;

    /// <summary>The drum sample's period in samples: 1,378.125 Hz at key 60.</summary>
    public const int DrumPeriod = 32;

    /// <summary>The name the bank's receipt carries.</summary>
    public const string Name = "synthetic test bank";

    private const int SamplePoints = 1024;
    private const int TerminatorPoints = 46;
    private const short Amplitude = 16_000;

    /// <summary>The bank as a <see cref="GeneralMidiBank" />, unpinned.</summary>
    /// <returns>The bank.</returns>
    public static GeneralMidiBank Bank()
    {
        return GeneralMidiBank.FromBytes(Build(), Name, "built by SoundFontTestBank");
    }

    /// <summary>The bank's bytes.</summary>
    /// <returns>A SoundFont 2 file.</returns>
    public static byte[] Build()
    {
        var info = ListChunk("INFO",
            Chunk("ifil", [2, 0, 4, 0]),
            Chunk("isng", ZString("EMU8000")),
            Chunk("INAM", ZString("BMT synthetic test bank")));
        var samples = new List<byte>();
        samples.AddRange(Sine(MelodyPeriod));
        samples.AddRange(new byte[TerminatorPoints * 2]);
        samples.AddRange(Sine(DrumPeriod));
        samples.AddRange(new byte[TerminatorPoints * 2]);
        var sdta = ListChunk("sdta", Chunk("smpl", [.. samples]));
        var pdta = ListChunk("pdta",
            Chunk("phdr", [
                .. PresetHeader("Melody", 0, 0, 0), .. PresetHeader("Pad", 1, 0, 1), .. PresetHeader("Drums", 0, 128, 2),
                .. PresetHeader("EOP", 0, 0, 3)
            ]),
            Chunk("pbag", [.. Bag(0), .. Bag(1), .. Bag(2), .. Bag(3)]),
            Chunk("pmod", new byte[10]),
            Chunk("pgen", [.. Generator(41, 0), .. Generator(41, 1), .. Generator(41, 2), .. Generator(0, 0)]),
            Chunk("inst", [
                .. InstrumentHeader("Sine", 0), .. InstrumentHeader("Long sine", 1), .. InstrumentHeader("Drum", 2),
                .. InstrumentHeader("EOI", 3)
            ]),
            Chunk("ibag", [.. Bag(0), .. Bag(4), .. Bag(9), .. Bag(13)]),
            Chunk("imod", new byte[10]),
            Chunk("igen", [
                .. Zone(0, release: null), .. Zone(0, release: 8000), .. Zone(1, release: null), .. Generator(0, 0)
            ]),
            Chunk("shdr", [
                .. SampleHeader("Melody", 0), .. SampleHeader("Drum", SamplePoints + TerminatorPoints),
                .. Terminal("EOS")
            ]));
        var body = new List<byte>();
        body.AddRange("sfbk"u8.ToArray());
        body.AddRange(info);
        body.AddRange(sdta);
        body.AddRange(pdta);
        return [.. Chunk("RIFF", [.. body])];
    }

    /// <summary>One looped sine of <paramref name="period" /> samples, 16-bit little-endian.</summary>
    private static byte[] Sine(int period)
    {
        var data = new byte[SamplePoints * 2];
        for (var i = 0; i < SamplePoints; i++)
        {
            BinaryPrimitives.WriteInt16LittleEndian(data.AsSpan(i * 2),
                (short)Math.Round(Math.Sin(2 * Math.PI * i / period) * Amplitude));
        }

        return data;
    }

    /// <summary>An instrument zone: key and velocity over 0 to 127, a continuous loop, an optional release, the sample last.</summary>
    private static byte[] Zone(ushort sample, int? release)
    {
        var zone = new List<byte>();
        zone.AddRange(Generator(43, 0x7F00));
        zone.AddRange(Generator(44, 0x7F00));
        zone.AddRange(Generator(54, 1));
        if (release is { } timecents)
        {
            zone.AddRange(Generator(38, (ushort)timecents));
        }

        zone.AddRange(Generator(53, sample));
        return [.. zone];
    }

    private static byte[] PresetHeader(string name, ushort preset, ushort bank, ushort bag)
    {
        var record = new byte[38];
        Encoding.ASCII.GetBytes(name).CopyTo(record, 0);
        BinaryPrimitives.WriteUInt16LittleEndian(record.AsSpan(20), preset);
        BinaryPrimitives.WriteUInt16LittleEndian(record.AsSpan(22), bank);
        BinaryPrimitives.WriteUInt16LittleEndian(record.AsSpan(24), bag);
        return record;
    }

    private static byte[] InstrumentHeader(string name, ushort bag)
    {
        var record = new byte[22];
        Encoding.ASCII.GetBytes(name).CopyTo(record, 0);
        BinaryPrimitives.WriteUInt16LittleEndian(record.AsSpan(20), bag);
        return record;
    }

    private static byte[] SampleHeader(string name, int start)
    {
        var record = new byte[46];
        Encoding.ASCII.GetBytes(name).CopyTo(record, 0);
        BinaryPrimitives.WriteUInt32LittleEndian(record.AsSpan(20), (uint)start);
        BinaryPrimitives.WriteUInt32LittleEndian(record.AsSpan(24), (uint)(start + SamplePoints));
        BinaryPrimitives.WriteUInt32LittleEndian(record.AsSpan(28), (uint)start);
        BinaryPrimitives.WriteUInt32LittleEndian(record.AsSpan(32), (uint)(start + SamplePoints));
        BinaryPrimitives.WriteUInt32LittleEndian(record.AsSpan(36), 44_100);
        record[40] = 60;
        BinaryPrimitives.WriteUInt16LittleEndian(record.AsSpan(44), 1);
        return record;
    }

    /// <summary>The sample list's terminal record: "EOS" and zeros.</summary>
    private static byte[] Terminal(string name)
    {
        var record = new byte[46];
        Encoding.ASCII.GetBytes(name).CopyTo(record, 0);
        return record;
    }

    private static byte[] Bag(ushort generator)
    {
        var record = new byte[4];
        BinaryPrimitives.WriteUInt16LittleEndian(record, generator);
        return record;
    }

    private static byte[] Generator(ushort operation, ushort amount)
    {
        var record = new byte[4];
        BinaryPrimitives.WriteUInt16LittleEndian(record, operation);
        BinaryPrimitives.WriteUInt16LittleEndian(record.AsSpan(2), amount);
        return record;
    }

    /// <summary>A NUL-terminated string padded to an even length, as INFO's text chunks hold it.</summary>
    private static byte[] ZString(string text)
    {
        var length = text.Length + 1;
        var bytes = new byte[length + (length & 1)];
        Encoding.ASCII.GetBytes(text).CopyTo(bytes, 0);
        return bytes;
    }

    private static byte[] Chunk(string id, byte[] body)
    {
        var chunk = new byte[8 + body.Length + (body.Length & 1)];
        Encoding.ASCII.GetBytes(id).CopyTo(chunk, 0);
        BinaryPrimitives.WriteUInt32LittleEndian(chunk.AsSpan(4), (uint)body.Length);
        body.CopyTo(chunk, 8);
        return chunk;
    }

    private static byte[] ListChunk(string type, params byte[][] chunks)
    {
        var body = new List<byte>(Encoding.ASCII.GetBytes(type));
        foreach (var chunk in chunks)
        {
            body.AddRange(chunk);
        }

        return Chunk("LIST", [.. body]);
    }
}
