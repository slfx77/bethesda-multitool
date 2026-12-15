using System.Buffers.Binary;

namespace BethesdaMultitool.Tests.Core.Formats.BrotherhoodOfSteel;

/// <summary>
///     Hand-built Xbox streams of Fallout: Brotherhood of Steel, spelled out from the measured layout: blocks of 36
///     bytes a channel, each opening with 4 bytes a channel (a sample, a step index, a zero byte). Every payload byte
///     is 0x88: at step index 0 a nibble of 8 changes neither the sample nor the index, so a block decodes to 64 times
///     its header's sample. As a step index 0x88 is out of range, which is what tells one layout from the other.
/// </summary>
internal static class BosXboxStreamFixture
{
    /// <summary>
    ///     A stream of <paramref name="blocks" /> blocks holding one sample a channel, then the zero tail.
    /// </summary>
    internal static byte[] Stream(int blocks, params short[] samples)
    {
        var channels = samples.Length;
        var block = new byte[36 * channels];
        block.AsSpan(4 * channels).Fill(0x88);
        for (var channel = 0; channel < channels; channel++)
        {
            BinaryPrimitives.WriteInt16LittleEndian(block.AsSpan(4 * channel), samples[channel]);
        }

        var stream = new byte[blocks * block.Length + 2048];
        for (var at = 0; at < blocks; at++)
        {
            block.CopyTo(stream, at * block.Length);
        }

        return stream;
    }
}
