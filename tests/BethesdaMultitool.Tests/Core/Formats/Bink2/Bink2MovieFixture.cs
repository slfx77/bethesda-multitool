using System.Buffers.Binary;

namespace BethesdaMultitool.Tests.Core.Formats.Bink2;

/// <summary>
///     Builds small Bink 2 containers from given packets and pictures: 64 x 64 pixels at 30 frames a second, with the
///     full-range flag every measured movie has.
/// </summary>
internal static class Bink2MovieFixture
{
    /// <summary>The header flag of the other sound coding, which every measured <c>KB2n</c> movie sets.</summary>
    internal const uint OtherSoundFlag = 0x40000;

    /// <summary>The descriptor of 48,000 Hz stereo sound in the transform coding: the measured movies' own.</summary>
    internal const uint StereoDescriptor = 0x7000BB80;

    /// <summary>Builds the movie.</summary>
    /// <param name="version">The version letter: <c>g</c>, <c>j</c> or <c>n</c>.</param>
    /// <param name="trackIds">The sound tracks' ids; each frame then has that many packets.</param>
    /// <param name="frames">Per frame: its sound packets, its picture, and whether it is a key frame.</param>
    /// <param name="descriptor">Every track's descriptor word.</param>
    /// <param name="flags">Header flags beside the full-range one.</param>
    /// <returns>The whole file.</returns>
    internal static byte[] Create(char version, uint[] trackIds,
        IReadOnlyList<(byte[][] Sound, byte[] Picture, bool Key)> frames, uint descriptor = StereoDescriptor,
        uint flags = 0)
    {
        var header = version == 'g' ? 44 : 48;
        var table = header + (12 * trackIds.Length);
        var first = table + (4 * (frames.Count + 1));
        var bodies = frames.Select(frame => Body(frame.Sound, frame.Picture)).ToList();
        var bytes = new byte[first + bodies.Sum(body => body.Length)];
        "KB2"u8.CopyTo(bytes);
        bytes[3] = (byte)version;
        Words(bytes, 4, (uint)bytes.Length - 8, (uint)frames.Count, (uint)bodies.Max(body => body.Length),
            (uint)frames.Count, 64, 64, 30, 1, 0x10 | flags, (uint)trackIds.Length);
        for (var track = 0; track < trackIds.Length; track++)
        {
            Words(bytes, header + (4 * track), 154_624);
            Words(bytes, header + (4 * (trackIds.Length + track)), descriptor);
            Words(bytes, header + (4 * ((2 * trackIds.Length) + track)), trackIds[track]);
        }

        var position = first;
        for (var frame = 0; frame < bodies.Count; frame++)
        {
            Words(bytes, table + (4 * frame), (uint)position | (frames[frame].Key ? 1u : 0u));
            bodies[frame].CopyTo(bytes, position);
            position += bodies[frame].Length;
        }

        Words(bytes, table + (4 * bodies.Count), (uint)position);
        return bytes;
    }

    /// <summary>A sound packet: the size of its PCM, then its data.</summary>
    /// <param name="pcmBytes">The declared size.</param>
    /// <param name="data">The coded sound.</param>
    internal static byte[] Packet(uint pcmBytes, params byte[] data)
    {
        var packet = new byte[4 + data.Length];
        Words(packet, 0, pcmBytes);
        data.CopyTo(packet, 4);
        return packet;
    }

    private static byte[] Body(byte[][] sound, byte[] picture)
    {
        var body = new List<byte>();
        foreach (var packet in sound)
        {
            var size = new byte[4];
            Words(size, 0, (uint)packet.Length);
            body.AddRange(size);
            body.AddRange(packet);
        }

        body.AddRange(picture);
        if (body.Count % 2 != 0)
        {
            // Bit 0 of a frame's offset is the key frame mark, so every frame starts at an even one.
            body.Add(0);
        }

        return [.. body];
    }

    private static void Words(Span<byte> destination, int offset, params ReadOnlySpan<uint> words)
    {
        foreach (var word in words)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(destination[offset..], word);
            offset += 4;
        }
    }
}
