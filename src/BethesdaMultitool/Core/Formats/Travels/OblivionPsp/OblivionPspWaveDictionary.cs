using System.Buffers.Binary;
using System.Text;
using BethesdaMultitool.Core.Formats.RenderWare;

namespace BethesdaMultitool.Core.Formats.Travels.OblivionPsp;

internal sealed record OblivionPspWave(string Bank, string Name, int Rate, int Offset, int Length)
{
    public int Frames => checked(Length / 16 * 28);

    public short[] Decode(ReadOnlySpan<byte> source)
    {
        ReadOnlySpan<int> first = [0, 60, 115, 98, 122];
        ReadOnlySpan<int> second = [0, 0, -52, -55, -60];
        var blocks = source.Slice(Offset, Length);
        var pcm = new short[Frames];
        var written = 0;
        long previous = 0;
        long older = 0;
        for (var offset = 0; offset < blocks.Length; offset += 16)
        {
            var filter = blocks[offset] >> 4;
            var shift = blocks[offset] & 15;
            for (var i = 0; i < 28; i++)
            {
                var packed = blocks[offset + 2 + i / 2];
                var nibble = (i % 2 == 0 ? packed : packed >> 4) & 15;
                var residual = (((nibble ^ 8) - 8) << 12) >> shift;
                // The predictor retains its full precision when an output sample clips.
                var sample = residual + (previous * first[filter] + older * second[filter]) / 64;
                pcm[written++] = (short)Math.Clamp(sample, short.MinValue, short.MaxValue);
                older = previous;
                previous = sample;
            }
        }

        return pcm;
    }
}

internal static class OblivionPspWaveDictionary
{
    private const uint Dictionary = 0x809;

    /// <summary>Read standalone wave dictionaries and the named dictionaries inside an original GR.ARC member.</summary>
    public static IReadOnlyList<OblivionPspWave> Read(ReadOnlySpan<byte> source)
    {
        if (!RwChunk.TryRead(source, 0, source.Length, out var first))
        {
            return [];
        }

        var waves = new List<OblivionPspWave>();
        if (first.Type == Dictionary)
        {
            ReadBank(source, first, waves);
        }
        else if (first.Type is OblivionPspResourceReader.ClassRegistryChunk or OblivionPspResourceReader.NamedResourceChunk)
        {
            for (var position = 0; position < source.Length;)
            {
                if (!RwChunk.TryRead(source, position, source.Length, out var chunk))
                {
                    throw new InvalidDataException("Truncated PSP resource chunk.");
                }

                if (chunk.Type == OblivionPspResourceReader.NamedResourceChunk)
                {
                    var wrapper = OblivionPspResourceWrapper.TryParse(source.Slice(chunk.PayloadOffset, chunk.Size), chunk.PayloadOffset, out _);
                    if (wrapper?.TypeName is "rwaID_WAVEDICT" or "rwID_RWS")
                    {
                        var end = wrapper.PayloadOffset + wrapper.PayloadLength;
                        if (RwChunk.TryRead(source, wrapper.PayloadOffset, end, out var root) && root.Type == Dictionary)
                        {
                            ReadBank(source, root, waves);
                        }
                        else if (wrapper.TypeName == "rwaID_WAVEDICT")
                        {
                            throw new InvalidDataException("Missing PSP wave dictionary.");
                        }
                    }
                }

                position = chunk.End;
            }
        }

        return waves;
    }

    private static void ReadBank(ReadOnlySpan<byte> source, RwChunkHeader root, List<OblivionPspWave> waves)
    {
        var header = Child(source, root.PayloadOffset, root.End, 0x80A);
        var list = Child(source, header.End, root.End, 0x80C);
        if (header.Size < 53 || list.Size < 4 || list.End != root.End)
        {
            throw new InvalidDataException("Incomplete PSP wave bank.");
        }

        var bank = Name(source[(header.PayloadOffset + 52)..header.End]);
        var expected = BinaryPrimitives.ReadUInt32LittleEndian(source[list.PayloadOffset..]);
        var start = waves.Count;
        for (var position = list.PayloadOffset + 4; position < list.End;)
        {
            var wave = Child(source, position, list.End, 0x802);
            var info = Child(source, wave.PayloadOffset, wave.End, 0x803);
            var data = Child(source, info.End, wave.End, 0x804);
            var meta = source[info.PayloadOffset..info.End];
            if (meta.Length < 113 || data.End != wave.End || data.Size == 0 || data.Size % 16 != 0
                || BinaryPrimitives.ReadUInt32LittleEndian(meta) != 15
                || BinaryPrimitives.ReadUInt32LittleEndian(meta[12..]) != (uint)data.Size)
            {
                throw new InvalidDataException("Inconsistent PSP wave length or layout.");
            }

            var rate = BinaryPrimitives.ReadInt32LittleEndian(meta[4..]);
            if (rate is <= 0 or > 192000)
            {
                throw new InvalidDataException("Invalid PSP wave sample rate.");
            }

            for (var at = data.PayloadOffset; at < data.End; at += 16)
            {
                if ((source[at] >> 4) > 4 || (source[at] & 15) > 12 || source[at + 1] != 2)
                {
                    throw new InvalidDataException("Unsupported PSP ADPCM frame.");
                }
            }

            waves.Add(new OblivionPspWave(bank, Name(meta[112..]), rate, data.PayloadOffset, data.Size));
            position = wave.End;
        }

        if (waves.Count - start != expected)
        {
            throw new InvalidDataException("PSP wave count differs from its dictionary.");
        }
    }

    private static RwChunkHeader Child(ReadOnlySpan<byte> source, int offset, int end, uint type) =>
        RwChunk.TryRead(source, offset, end, out var chunk) && chunk.Type == type
            ? chunk : throw new InvalidDataException("Unexpected PSP wave dictionary chunk.");

    private static string Name(ReadOnlySpan<byte> bytes)
    {
        var end = bytes.IndexOf((byte)0);
        if (end < 0)
        {
            throw new InvalidDataException("Unterminated PSP wave name.");
        }

        return Encoding.ASCII.GetString(bytes[..end]);
    }
}
