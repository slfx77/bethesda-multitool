using System.Numerics;
using BethesdaMultitool.Core.Formats.Bsa.Parsing;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Bsa;

/// <summary>
///     The TES3 path hash against values the archives store (measured, package console-morrowind-xbox-names-20261022,
///     receipts/out/tes3_receipts.txt): <c>meshes\m\probe_journeyman_01.nif</c> is entry 0 of the PC Morrowind.bsa
///     and of both Xbox archives, stored as 0x00020336BB500695, and the PC Bloodmoon.bsa stores
///     <c>meshes\snow.nif</c> as 0x682F16085ED0B384, which <c>meshes\xvaw.nif</c> reaches too. Every near miss is a
///     test-side variant of the rule that must miss a stored value; the probe path's 32 characters cannot show two of
///     them (a half rounded up changes nothing on an even length, and an offset carried 16 characters on lands in lane
///     0 again), so the 15-character <c>meshes\snow.nif</c> carries those. Beyond ASCII no archive stores a value, so
///     the non-ASCII vector is the package mirror's (receipts/scripts/tes3_mirror.py), under the Assumed rule.
/// </summary>
public sealed class Tes3BsaHashTests
{
    private const string Probe = @"meshes\m\probe_journeyman_01.nif";
    private const ulong ProbeHash = 0x00020336BB500695UL;
    private const string Snow = @"meshes\snow.nif";
    private const ulong SnowHash = 0x682F16085ED0B384UL;

    /// <summary>A 14-character path with two Latin-1 letters in its second half, an upper-case one at lane 0.</summary>
    private const string NonAscii = "meshes\\\u00C9t\u00E9.nif";

    private const ulong NonAsciiHash = 0x682F16082E22BD5AUL;

    internal enum Slip
    {
        None,
        DwordsSwapped,
        NoRotation,
        RotationLeft,
        HalfRoundedUp,
        OffsetCarried,
        NoCaseFold,
        ZeroExtended,
        UnicodeFold
    }

    [Fact]
    public void TheHashReproducesTheStoredValues()
    {
        Assert.Equal(ProbeHash, Tes3BsaHash.Compute(Probe));
        Assert.Equal(SnowHash, Tes3BsaHash.Compute(Snow));
        Assert.Equal(SnowHash, Tes3BsaHash.Compute(@"meshes\xvaw.nif"));
        Assert.Equal(0x682F1608UL, Tes3BsaHash.Compute(@"meshes\abcdefgh") >> 32);
    }

    /// <summary>
    ///     The engine folds before hashing: a request spelled with <c>/</c> and capitals finds the stored entry. Near
    ///     miss: hashing the spelling as given misses it.
    /// </summary>
    [Fact]
    public void SeparatorsAndCaseFoldBeforeHashing()
    {
        const string requested = "Meshes/M/Probe_Journeyman_01.NIF";

        Assert.Equal(ProbeHash, Tes3BsaHash.Compute(requested));
        Assert.NotEqual(ProbeHash, Variant(requested.Replace('/', '\\'), Slip.NoCaseFold));
    }

    /// <summary>Each slip misses the stored value on the odd-length path; the test-side rule itself does not.</summary>
    [Theory]
    [InlineData(Slip.DwordsSwapped)]
    [InlineData(Slip.NoRotation)]
    [InlineData(Slip.RotationLeft)]
    [InlineData(Slip.HalfRoundedUp)]
    [InlineData(Slip.OffsetCarried)]
    internal void EverySlipMissesTheOddLengthPath(Slip slip)
    {
        Assert.Equal(SnowHash, Variant(Snow, Slip.None));
        Assert.Equal(15, Snow.Length);
        Assert.NotEqual(SnowHash, Variant(Snow, slip));
    }

    /// <summary>
    ///     Why the odd-length path is needed: on the even-length probe the half rounded up and the carried offset both
    ///     still give the stored value, while the other slips miss it there too.
    /// </summary>
    [Fact]
    public void TheEvenLengthProbeCannotShowTwoOfTheSlips()
    {
        Assert.Equal(32, Probe.Length);
        Assert.Equal(ProbeHash, Variant(Probe, Slip.HalfRoundedUp));
        Assert.Equal(ProbeHash, Variant(Probe, Slip.OffsetCarried));
        Assert.NotEqual(ProbeHash, Variant(Probe, Slip.DwordsSwapped));
        Assert.NotEqual(ProbeHash, Variant(Probe, Slip.NoRotation));
        Assert.NotEqual(ProbeHash, Variant(Probe, Slip.RotationLeft));
    }

    /// <summary>
    ///     Assumed beyond ASCII (no retail path holds such a byte): a character enters as the reference C's signed
    ///     <c>char</c> widens it, sign-extended, with only ASCII letters folded, and a character above U+00FF by its
    ///     low byte (U+0130 hashes as <c>0</c>). Near misses: widening without the sign (0x682F1608D1DF40A5) and
    ///     folding every letter (U+00C9 as U+00E9, 0x682F16082E22FD5A) both miss the mirror's value. The control: on
    ///     the ASCII paths the archives store, the zero-extending fold gives the stored values too, so retail cannot
    ///     tell the two widenings apart.
    /// </summary>
    [Fact]
    public void BeyondAsciiACharacterEntersSignExtended()
    {
        Assert.Equal(NonAsciiHash, Tes3BsaHash.Compute(NonAscii));
        Assert.Equal(NonAsciiHash, Variant(NonAscii, Slip.None));
        Assert.Equal(0x682F1608D1DF40A5UL, Variant(NonAscii, Slip.ZeroExtended));
        Assert.Equal(0x682F16082E22FD5AUL, Variant(NonAscii, Slip.UnicodeFold));
        Assert.Equal(Tes3BsaHash.Compute(@"meshes\a0.nif"), Tes3BsaHash.Compute("meshes\\a\u0130.nif"));

        Assert.Equal(ProbeHash, Variant(Probe, Slip.ZeroExtended));
        Assert.Equal(SnowHash, Variant(Snow, Slip.ZeroExtended));
    }

    /// <summary>
    ///     The rule written out again with one slip at a time (independent of <see cref="Tes3BsaHash" />): ASCII
    ///     letters folded, each character's low byte sign-extended.
    /// </summary>
    private static ulong Variant(string path, Slip slip)
    {
        var text = slip switch
        {
            Slip.NoCaseFold => path,
            Slip.UnicodeFold => path.ToLowerInvariant(),
            _ => new string(path.Select(static c => c is >= 'A' and <= 'Z' ? (char)(c + 32) : c).ToArray())
        };
        var half = slip == Slip.HalfRoundedUp ? (text.Length + 1) / 2 : text.Length / 2;
        uint first = 0;
        for (var i = 0; i < half; i++)
        {
            first ^= Widen(text[i], slip) << ((8 * i) & 31);
        }

        uint second = 0;
        for (var i = half; i < text.Length; i++)
        {
            var lane = slip == Slip.OffsetCarried ? 8 * i : 8 * (i - half);
            var shifted = Widen(text[i], slip) << (lane & 31);
            second ^= shifted;
            var rotation = (int)(shifted & 31);
            second = slip switch
            {
                Slip.NoRotation => second,
                Slip.RotationLeft => BitOperations.RotateLeft(second, rotation),
                _ => BitOperations.RotateRight(second, rotation)
            };
        }

        return slip == Slip.DwordsSwapped ? ((ulong)second << 32) | first : ((ulong)first << 32) | second;
    }

    private static uint Widen(char c, Slip slip)
    {
        var low = (uint)(c & 0xFF);
        return slip != Slip.ZeroExtended && low >= 0x80 ? low | 0xFFFFFF00u : low;
    }
}
