// ORIGINAL CLEAN-ROOM IMPLEMENTATION.
//
// Written from docs/formats/bink2.md, section 7.
// The specification is our own reading of the decoder library the games ship (bink2w64.dll of
// Fallout 76). No FFmpeg, libav or other third-party Bink code was consulted.

using System.Numerics;

namespace BethesdaMultitool.Core.Formats.Bink2;

/// <summary>Tells which blocks of a macroblock's plane have coefficients beyond the DC.</summary>
/// <param name="Blocks">One bit for each block, in block order.</param>
/// <param name="UsesSecondRuns">True when the run codes come from the second table.</param>
internal readonly record struct Bink2BlockPattern(int Blocks, bool UsesSecondRuns)
{
    private const int AllLumaBlocks = 0xFFFF;
    private const int AllChromaBlocks = 0xF;

    /// <summary>Reads the pattern of a luma plane.</summary>
    /// <param name="bits">The slice's bits.</param>
    /// <param name="previous">The last pattern of the same use in the macroblock row.</param>
    /// <param name="emptyHasNoFlag">True when an empty pattern is not followed by its table bit.</param>
    internal static Bink2BlockPattern ReadLuma(
        ref Bink2BitReader bits, Bink2BlockPattern previous, bool emptyHasNoFlag)
    {
        var count = BitOperations.PopCount((uint)previous.Blocks);
        var blocks = count < 8 ? 0 : AllLumaBlocks;
        var distance = count < 8 ? count : 16 - count;
        if (!bits.ReadFlag())
        {
            blocks ^= distance < 4 ? ReadGroups(ref bits) : bits.Read(16);
        }

        if (blocks == 0 && emptyHasNoFlag)
        {
            return default;
        }

        var flag = bits.ReadFlag();
        return new Bink2BlockPattern(blocks, flag && blocks != 0);
    }

    /// <summary>Reads the pattern of a chroma plane.</summary>
    /// <param name="bits">The slice's bits.</param>
    /// <param name="previous">The last pattern of the same use in the macroblock row.</param>
    internal static Bink2BlockPattern ReadChroma(ref Bink2BitReader bits, Bink2BlockPattern previous)
    {
        if (bits.ReadFlag())
        {
            var full = BitOperations.PopCount((uint)previous.Blocks) >= 2;
            return previous with { Blocks = full ? AllChromaBlocks : 0 };
        }

        var blocks = bits.Read(4);
        var flag = bits.ReadFlag();
        return new Bink2BlockPattern(blocks, flag && blocks != 0);
    }

    private static int ReadGroups(ref Bink2BitReader bits)
    {
        var blocks = 0;
        for (var shift = 0; shift < 16; shift += 4)
        {
            if (!bits.ReadFlag())
            {
                blocks |= bits.Read(4) << shift;
            }
        }

        return blocks;
    }
}
