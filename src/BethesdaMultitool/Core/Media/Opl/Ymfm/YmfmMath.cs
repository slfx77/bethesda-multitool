// BSD 3-Clause License
//
// Copyright (c) 2021, Aaron Giles
// All rights reserved.
//
// Redistribution and use in source and binary forms, with or without
// modification, are permitted provided that the following conditions are met:
//
// 1. Redistributions of source code must retain the above copyright notice, this
//    list of conditions and the following disclaimer.
//
// 2. Redistributions in binary form must reproduce the above copyright notice,
//    this list of conditions and the following disclaimer in the documentation
//    and/or other materials provided with the distribution.
//
// 3. Neither the name of the copyright holder nor the names of its
//    contributors may be used to endorse or promote products derived from
//    this software without specific prior written permission.
//
// THIS SOFTWARE IS PROVIDED BY THE COPYRIGHT HOLDERS AND CONTRIBUTORS "AS IS"
// AND ANY EXPRESS OR IMPLIED WARRANTIES, INCLUDING, BUT NOT LIMITED TO, THE
// IMPLIED WARRANTIES OF MERCHANTABILITY AND FITNESS FOR A PARTICULAR PURPOSE ARE
// DISCLAIMED. IN NO EVENT SHALL THE COPYRIGHT HOLDER OR CONTRIBUTORS BE LIABLE
// FOR ANY DIRECT, INDIRECT, INCIDENTAL, SPECIAL, EXEMPLARY, OR CONSEQUENTIAL
// DAMAGES (INCLUDING, BUT NOT LIMITED TO, PROCUREMENT OF SUBSTITUTE GOODS OR
// SERVICES; LOSS OF USE, DATA, OR PROFITS; OR BUSINESS INTERRUPTION) HOWEVER
// CAUSED AND ON ANY THEORY OF LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY,
// OR TORT (INCLUDING NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT OF THE USE
// OF THIS SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.
//
// C# port of ymfm 81aec25, OPL2 path, modified
// (https://github.com/aaronsgiles/ymfm, commit 81aec25ccbb98f4873a255f7551ac4dadac59b4a, src/ymfm.h).
// Modifications:
// - bitfield, clamp, count_leading_zeros and roundtrip_fp (ymfm.h:92-249) become static methods of one class;
//   count_leading_zeros uses BitOperations.LeadingZeroCount, which returns 32 for 0 as ymfm's three variants do.
// - roundtrip_fp's shift of a possibly negative int into a uint is written as an unchecked conversion, the bits C++
//   passes to count_leading_zeros.

using System.Numerics;

namespace BethesdaMultitool.Core.Media.Opl.Ymfm;

/// <summary>
///     ymfm.h's integer helpers (ymfm 81aec25, ymfm.h:92-249), with C++'s unsigned arithmetic kept.
/// </summary>
internal static class YmfmMath
{
    /// <summary>
    ///     ymfm.h:92-95: <paramref name="length" /> bits of <paramref name="value" /> from bit
    ///     <paramref name="start" />.
    /// </summary>
    public static uint Bitfield(uint value, int start, int length = 1)
    {
        return (value >> start) & (uint)((1 << length) - 1);
    }

    /// <summary>ymfm.h:103-110.</summary>
    public static int Clamp(int value, int minval, int maxval)
    {
        if (value < minval)
        {
            return minval;
        }

        if (value > maxval)
        {
            return maxval;
        }

        return value;
    }

    /// <summary>ymfm.h:122-147: the leading zero bits of a 32-bit value, 32 for 0.</summary>
    public static int CountLeadingZeros(uint value)
    {
        return BitOperations.LeadingZeroCount(value);
    }

    /// <summary>
    ///     ymfm.h:227-249: the value after the YM3014 DAC's round trip (3-bit exponent, 10-bit mantissa), clamped to 16
    ///     bits first.
    /// </summary>
    public static short RoundtripFp(int value)
    {
        // handle overflows first
        if (value < -32768)
        {
            return -32768;
        }

        if (value > 32767)
        {
            return 32767;
        }

        // we need to count the number of leading sign bits after the sign
        // we can use count_leading_zeros if we invert negative values
        var scanvalue = value ^ (value >> 31);

        // exponent is related to the number of leading bits starting from bit 14
        var exponent = 7 - CountLeadingZeros(unchecked((uint)(scanvalue << 17)));

        // smallest exponent value allowed is 1
        exponent = Math.Max(exponent, 1);

        // apply the shift back and forth to zero out bits that are lost
        exponent -= 1;
        var mask = (1 << exponent) - 1;
        return (short)(value & ~mask);
    }
}
