using System.Buffers.Binary;
using System.Text;

namespace BethesdaMultitool.Tests.Core.Formats.BrotherhoodOfSteel;

/// <summary>
///     Hand-built PS2 sounds of Fallout: Brotherhood of Steel, spelled out from the measured layout: 16-byte blocks of
///     a filter and shift byte, a flag byte and 28 samples of 4 bits, the low half first. Every audible block here has
///     filter 0 and shift 0, so a nibble of 1 to 7 decodes to exactly that many times 4,096 and one of 8 to 15 to that
///     less 16 times 4,096.
/// </summary>
internal static class BosPs2SoundFixture
{
    /// <summary>One block whose 28 nibbles are all <paramref name="nibble" />.</summary>
    internal static byte[] Block(int nibble, byte flag = 0)
    {
        var block = new byte[16];
        block[1] = flag;
        block.AsSpan(2).Fill((byte)(nibble | (nibble << 4)));
        return block;
    }

    /// <summary>
    ///     A mono stream: the zero block, <paramref name="audible" /> blocks of <paramref name="nibble" />, then the
    ///     end mark (flag 1 before flag 7) or, for a loop, flag 3 on the last audible block; zeros to a whole unit.
    /// </summary>
    internal static byte[] Mono(int audible, int nibble, bool loop = false)
    {
        return Pad(Side(audible, nibble, loop), 2048);
    }

    /// <summary>A stereo stream: two sides as <see cref="Mono" /> writes one, 1,024 bytes of the right first.</summary>
    internal static byte[] Stereo(int audible, int left, int right, bool loop = false)
    {
        var sides = new[] { Pad(Side(audible, right, loop), 1024), Pad(Side(audible, left, loop), 1024) };
        var stream = new byte[sides[0].Length * 2];
        for (var at = 0; at < sides[0].Length; at += 1024)
        {
            sides[0].AsSpan(at, 1024).CopyTo(stream.AsSpan(at * 2));
            sides[1].AsSpan(at, 1024).CopyTo(stream.AsSpan(at * 2 + 1024));
        }

        return stream;
    }

    /// <summary>A <c>VAGp</c> file: the 48-byte big-endian header, then one side's blocks.</summary>
    internal static byte[] Vag(int rate, int audible, int nibble, string name = "sound")
    {
        var body = Side(audible, nibble, false);
        var vag = new byte[48 + body.Length];
        "VAGp"u8.CopyTo(vag);
        BinaryPrimitives.WriteInt32BigEndian(vag.AsSpan(4), 4);
        BinaryPrimitives.WriteInt32BigEndian(vag.AsSpan(12), body.Length);
        BinaryPrimitives.WriteInt32BigEndian(vag.AsSpan(16), rate);
        Encoding.ASCII.GetBytes(name).CopyTo(vag.AsSpan(32));
        body.CopyTo(vag.AsSpan(48));
        return vag;
    }

    private static byte[] Side(int audible, int nibble, bool loop)
    {
        var blocks = new List<byte>(new byte[16]);
        for (var i = 0; i < audible; i++)
        {
            byte flag = 0;
            if (i == 0 && loop)
            {
                flag = 6;
            }
            else if (i == audible - 1)
            {
                flag = loop ? (byte)3 : (byte)1;
            }

            blocks.AddRange(Block(nibble, flag));
        }

        if (!loop)
        {
            blocks.AddRange(Block(7, 7));
        }

        return [.. blocks];
    }

    private static byte[] Pad(byte[] bytes, int unit)
    {
        var padded = new byte[(bytes.Length + unit - 1) / unit * unit];
        bytes.CopyTo(padded, 0);
        return padded;
    }
}
