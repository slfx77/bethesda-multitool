using System.Numerics;
using BethesdaMultitool.Core.Formats.Bsa.Models;

namespace BethesdaMultitool.Core.Formats.Bsa.Parsing;

/// <summary>
///     The 64-bit path hash a Morrowind archive stores for every entry, beside its name on PC and instead of it on the
///     original Xbox (<see cref="BsaHeader.IsNameless" />); the game finds a file in either by hashing the path it asks
///     for. The path is folded first, <c>/</c> to <c>\</c> and ASCII letters to lower case. With n characters and h =
///     floor(n / 2), the first dword (stored first; the high half of <see cref="BsaFileRecord.NameHash" />) XORs
///     character i of the first h into bit lane 8i mod 32; the second XORs character h + k of the rest into lane 8k mod
///     32, k counting from 0 again, and after each character rotates the running value right by the low five bits of
///     that shifted character, which are non-zero only when its lane is 0.
///     <para>
///         Measured (re-console-builds-20261022/morrowind-xbox, verified): the rule reproduces 13,809 of the 13,809
///         pairs the PC Morrowind, Tribunal and Bloodmoon archives store. The near misses on the same pairs: the dwords
///         swapped 0, no rotation 0, a left rotation 0, the first half rounded up 6,604 (exactly the even-length names,
///         where it changes nothing, so only an odd-length path can tell), the lane offset carried on into the second
///         half 3,020. The fold is the engine's too: of the 5,332 distinct MODL strings the 2002 Xbox master authors,
///         4,347 with upper-case letters, 5,229 resolve folded and 985 unfolded. Source of the rule: public format
///         documentation (UESP, Morrowind:BSA File Format); Assumed: the engine's fold is ASCII only (C locale).
///     </para>
///     <para>
///         Assumed, beyond ASCII: a character enters the hash as the reference C code's signed <c>char</c> does,
///         sign-extended to 32 bits (a byte 0x80 to 0xFF sets every bit above it), and a character above U+00FF by its
///         low byte only. Every path the retail archives and builds hold is ASCII, so neither rule is visible there; a
///         zero-extending fold gives the same value for every ASCII path and a different one for any path holding a
///         byte from 0x80.
///     </para>
///     <para>
///         The hash is weak: every 15-character path under <c>meshes\</c> shares the first dword 0x682F1608, and
///         <c>meshes\snow.nif</c> (an entry of the Game of the Year archive) and <c>meshes\xvaw.nif</c> both hash to
///         0x682F16085ED0B384. A lookup by hash answers what the game's would, the colliding entry included.
///     </para>
/// </summary>
public static class Tes3BsaHash
{
    /// <summary>
    ///     The hash of <paramref name="path" /> as the game computes it, folding separators and case first.
    /// </summary>
    public static ulong Compute(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        var half = path.Length / 2;
        uint first = 0;
        for (var i = 0; i < half; i++)
        {
            first ^= Fold(path[i]) << ((8 * i) & 0x1F);
        }

        uint second = 0;
        for (var i = half; i < path.Length; i++)
        {
            var shifted = Fold(path[i]) << ((8 * (i - half)) & 0x1F);
            second ^= shifted;
            second = BitOperations.RotateRight(second, (int)(shifted & 0x1F));
        }

        return ((ulong)first << 32) | second;
    }

    /// <summary>
    ///     The folded character as the reference's signed <c>char</c> widens it: <c>/</c> to <c>\</c>, ASCII upper case
    ///     to lower, the low byte kept and sign-extended (both beyond ASCII Assumed, see the type remarks).
    /// </summary>
    private static uint Fold(char c)
    {
        uint folded = c switch
        {
            '/' => '\\',
            >= 'A' and <= 'Z' => c + (uint)('a' - 'A'),
            _ => c & 0xFFu
        };
        return folded >= 0x80 ? folded | 0xFFFFFF00u : folded;
    }
}
