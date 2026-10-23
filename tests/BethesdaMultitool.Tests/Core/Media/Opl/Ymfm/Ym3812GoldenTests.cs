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
// Self-checks derived from ymfm 81aec25 (https://github.com/aaronsgiles/ymfm, commit
// 81aec25ccbb98f4873a255f7551ac4dadac59b4a): they restate its rules and pin hashes of its tables and of outputs an
// independent model of it rendered.

using System.Buffers.Binary;
using System.Security.Cryptography;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Media.Opl.Ymfm;

/// <summary>
///     Nine golden scenarios (65,000 samples): register streams built by fixed builders and Marsaglia's xorshift32,
///     rendered by the port and pinned by the SHA-256 of their int16 little-endian samples. The output hashes were
///     produced by an INDEPENDENT model of ymfm 81aec25 (the S4 verifier's ref_ymfm_opl2.py, written from the C++ with
///     the tables parsed from its literals and every C integer type wrapped explicitly), through the prototype's
///     make_ym3812_goldens.py; the Python port gave the same hashes (TestOutput/music-fm-prototype-20261022, out/opl2/
///     make_ym3812_goldens.txt; rerun by this package, receipts/out/make_ym3812_goldens.txt). The streams' own
///     SHA-256 is pinned first, so a C# builder that drifts from test_ym3812.py:547-707 fails before the chip is
///     blamed. Any arithmetic change on a path a scenario reaches fails its render; the prototype's mutation audit
///     names the scenario that catches each of its 23 wrong changes (out/opl2/test_ym3812_mutate.txt).
/// </summary>
public sealed class Ym3812GoldenTests
{
    private static readonly int[] ModulatorOffsets = [0, 1, 2, 8, 9, 10, 16, 17, 18];
    private static readonly int[] OperatorOffsets =
        Enumerable.Range(0, 18).Select(static n => n + 2 * (n / 6)).ToArray();

    // the random stream's register classes: operator registers (plus an operator offset), channel registers (plus a
    // channel), the global registers
    private static readonly int[] OperatorBases = [0x20, 0x40, 0x60, 0x80, 0xE0];
    private static readonly int[] ChannelBases = [0xA0, 0xB0, 0xC0];
    private static readonly int[] GlobalRegisters = [0x01, 0x02, 0x03, 0x04, 0x08, 0xBD];

    private static readonly int[] RandomExtraRegisters =
    [
        0x00, 0x05, 0x06, 0x07, 0x09, 0x18, 0x36, 0x3F, 0x56, 0x7F, 0xA9, 0xAF, 0xB9, 0xBC, 0xBE, 0xBF, 0xC9, 0xD5,
        0xDF, 0xF6, 0xFF,
    ];

    [Theory]
    [InlineData("feedback", "5e083e0133179f8b643f3ff03e4941055174e1c0ae2c97a0cf2dc2a5104bdb4a", 6000, 5999,
        "3c2488cf6dd4823f106c3a13e7f46c7f1ccbea609275ca1ea0636e58a0695321")]
    [InlineData("vibrato", "1cf1e3b9305bd2012973224e5fbbfcc8607277aa40b4b8108c887f26245f10ea", 10000, 9999,
        "debade77714c2d09e862bb0a0ec5618b9c5100a7e71290c025ecdfc1cefce417")]
    [InlineData("tremolo", "3b47f3592dbcccb87ab05c26f8396c1008e07842a7189f8d0c6bfc1e212f1d59", 7000, 6999,
        "c2974467f3e24eae1123e593ccf70c4827708314ebc9c84ec9af5ed139db8440")]
    [InlineData("ksr-nts", "93793479da690bd2ec32421ca59965ee16c4f475b455c135874ea56783bf5c69", 7000, 6947,
        "562e299a0c347183b2bacc3ee88260082e188d73d364dd821b46eda99db00cc1")]
    [InlineData("egt-sl", "7d0d713dfd4f3f2fc0dc239cca4876e4d9716a2da1d9770bd60acc3156e71064", 7000, 6997,
        "0b1d184aef0cc90c3c2c7346ffacab37a5cf920887b7dc6e7d65521f5e4a6900")]
    [InlineData("waves", "a8dc6e98018c8188e5d58f40f3bdcf45fe6fdfbb00d12d1a327fb1e3315a9354", 4000, 4000,
        "03bd00d02d554eaea874f8543e3e09911bb9a561c180be34183b0ab0f03f77ef")]
    [InlineData("random-1", "8a3cf52021a35778ec8bdc944d1df95c57c1d7e94e43d8e17385a4bc40a77cad", 8000, 7998,
        "d1bba02814f4fa83e4f10f2aa732bd3f3bac40c554983e166cab27cf1fee3326")]
    [InlineData("random-2", "f37c3cdbbb4e77fc35df57c925dd60c302ce320596fa0e658aa9e838be4994d2", 8000, 7997,
        "5b3e02a1c57e928bf20443e08a408ec013f2e5e90d2b7c54526a10b4fdf327e4")]
    [InlineData("random-3", "aa2bee19a107bd070074fcf6a437fc6f95c65bc727f7b85962abc76ec71a1509", 8000, 7997,
        "2269d2e3a53339211c08f9c1499f0b1e33cab41dcce52dcf1620dc734aabfd93")]
    public void Golden_RendersTheIndependentModelsSamples(string scenario, string eventsSha256, int samples,
        int nonZero, string outputSha256)
    {
        var events = Build(scenario);
        Assert.Equal(eventsSha256, EventsSha256(events));

        var chip = new OplTestChip();
        var output = new List<short>();
        foreach (var e in events)
        {
            if (e.IsWrite)
            {
                chip.Write(e.Register, e.Value);
            }
            else
            {
                output.AddRange(chip.Generate(e.Samples));
            }
        }

        Assert.Equal(samples, output.Count);
        Assert.Equal(nonZero, output.Count(static s => s != 0));
        var bytes = new byte[2 * output.Count];
        for (var i = 0; i < output.Count; i++)
        {
            BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(2 * i), output[i]);
        }

        Assert.Equal(outputSha256, Convert.ToHexStringLower(SHA256.HashData(bytes)));
    }

    [Fact]
    public void XorShift32_IsMarsagliasShifts13_17_5()
    {
        // seed 1: 1 ^ (1 << 13) = 0x2001; ^ (>> 17) = 0x2001; ^ (<< 5) = 0x2001 ^ 0x40020 = 0x42021 (270,369)
        var rng = new XorShift32(1);
        Assert.Equal(270_369u, rng.Next());

        // near miss: the shift order 13, 5, 17 gives another stream at once
        var x = 1u;
        x ^= x << 13;
        x ^= x << 5;
        x ^= x >> 17;
        Assert.NotEqual(270_369u, x);
        Assert.Equal(1u, new XorShift32(0).State); // a zero seed becomes 1, as the prototype's
    }

    private static List<GoldenEvent> Build(string scenario)
    {
        return scenario switch
        {
            "feedback" => Feedback(),
            "vibrato" => Vibrato(),
            "tremolo" => Tremolo(),
            "ksr-nts" => KsrNoteSelect(),
            "egt-sl" => EgtSustainLevel(),
            "waves" => Waveforms(),
            "random-1" => RandomStream(1),
            "random-2" => RandomStream(2),
            "random-3" => RandomStream(3),
            _ => throw new ArgumentOutOfRangeException(nameof(scenario), scenario, null),
        };
    }

    // test_ym3812.py:710-717: per write 00 RR VV, per generate 01 + u32 count
    private static string EventsSha256(List<GoldenEvent> events)
    {
        var bytes = new List<byte>();
        foreach (var e in events)
        {
            if (e.IsWrite)
            {
                bytes.AddRange([0, (byte)e.Register, (byte)e.Value]);
            }
            else
            {
                var count = new byte[4];
                BinaryPrimitives.WriteUInt32LittleEndian(count, (uint)e.Samples);
                bytes.Add(1);
                bytes.AddRange(count);
            }
        }

        return Convert.ToHexStringLower(SHA256.HashData(bytes.ToArray()));
    }

    private static GoldenEvent W(int register, int value)
    {
        return new GoldenEvent(true, register, value, 0);
    }

    private static GoldenEvent G(int samples)
    {
        return new GoldenEvent(false, 0, 0, samples);
    }

    // test_ym3812.py:570-578: channel c's modulator and carrier (0x20, 0x40, 0x60, 0x80, 0xE0 pairs), then C0, A0, B0
    private static IEnumerable<GoldenEvent> Voice(int c, int[] modulator, int[] carrier, int c0, int fnum, int block,
        bool key = true)
    {
        var m = ModulatorOffsets[c];
        int[] bases = [0x20, 0x40, 0x60, 0x80, 0xE0];
        for (var i = 0; i < bases.Length; i++)
        {
            yield return W(bases[i] + m, modulator[i]);
            yield return W(bases[i] + m + 3, carrier[i]);
        }

        yield return W(0xC0 + c, c0);
        yield return W(0xA0 + c, fnum & 0xFF);
        yield return W(0xB0 + c, (key ? 0x20 : 0) | (block << 2) | (fnum >> 8));
    }

    private static IEnumerable<GoldenEvent> Keys(IEnumerable<int> channels, int[] fnums, int[] blocks, bool on)
    {
        return channels.Select(c => W(0xB0 + c, (on ? 0x20 : 0) | (blocks[c] << 2) | (fnums[c] >> 8)));
    }

    // test_ym3812.py:585-594: FB 0-7 on alg 0 (modulator TL 0..35), then FB reversed on alg 1
    private static List<GoldenEvent> Feedback()
    {
        var ev = new List<GoldenEvent> { W(0x01, 0x20) };
        for (var c = 0; c < 8; c++)
        {
            ev.AddRange(Voice(c, [0x21, (5 * c) & 0x3F, 0xF2, 0x05, 0], [0x21, 0x10, 0xF2, 0x05, 0], c << 1,
                0x150 + 37 * c, 2 + c % 5));
        }

        ev.Add(G(3000));
        ev.AddRange(Enumerable.Range(0, 8).Select(static c => W(0xC0 + c, ((7 - c) << 1) | 1)));
        ev.Add(G(3000));
        return ev;
    }

    // test_ym3812.py:597-604: VIB on every carrier and odd channels' modulators, FNUM bits 7-9 = 1..7; DVB 0, then 1
    private static List<GoldenEvent> Vibrato()
    {
        var ev = new List<GoldenEvent> { W(0x01, 0x20), W(0xBD, 0x00) };
        for (var c = 0; c < 9; c++)
        {
            ev.AddRange(Voice(c, [0x21 | (c % 2 != 0 ? 0x40 : 0), 0x20 + c, 0xF3, 0x04, 0], [0x61, 0x08, 0xF3, 0x04, 0],
                0, 0x080 + 0x6F * c, c % 8));
        }

        ev.AddRange([G(5000), W(0xBD, 0x40), G(5000)]);
        return ev;
    }

    // test_ym3812.py:607-614: AM on carriers 0-3 and modulators 4-5, none on 6-8; DAM 0, then 1
    private static List<GoldenEvent> Tremolo()
    {
        var ev = new List<GoldenEvent> { W(0x01, 0x20), W(0xBD, 0x00) };
        for (var c = 0; c < 9; c++)
        {
            ev.AddRange(Voice(c, [(c is 4 or 5 ? 0x80 : 0) | 0x21, 0x18 + c, 0xF4, 0x03, 0],
                [(c < 4 ? 0x80 : 0) | 0x21, 0x06, 0xF4, 0x03, 0], 0, 0x120 + 0x29 * c, 3 + c % 3));
        }

        ev.AddRange([G(3500), W(0xBD, 0x80), G(3500)]);
        return ev;
    }

    // test_ym3812.py:617-627: KSR on odd channels, FNUM bits 8-9 = 0..3, blocks 0-7; NTS 0, keys off, NTS 1, keys on
    private static List<GoldenEvent> KsrNoteSelect()
    {
        var fnums = Enumerable.Range(0, 9).Select(static c => 0x40 + 0x100 * (c % 4)).ToArray();
        var blocks = Enumerable.Range(0, 9).Select(static c => c % 8).ToArray();
        var ev = new List<GoldenEvent> { W(0x01, 0x20), W(0x08, 0x00) };
        for (var c = 0; c < 9; c++)
        {
            var ksr = c % 2 != 0 ? 0x10 : 0;
            ev.AddRange(Voice(c, [0x21, 0x3F, 0x00, 0x0F, 0], [0x21 | ksr, 0x04, 0x56, 0x67, 0], 0, fnums[c],
                blocks[c]));
        }

        ev.AddRange([G(2500), W(0x08, 0x40)]);
        ev.AddRange(Keys(Enumerable.Range(0, 9), fnums, blocks, false));
        ev.Add(G(1500));
        ev.AddRange(Keys(Enumerable.Range(0, 9), fnums, blocks, true));
        ev.Add(G(3000));
        return ev;
    }

    // test_ym3812.py:630-641: EGT 0 on channels 0-4, EGT 1 on 5-8, SL 15/7/15/0/10/15/3/12/15, AR 15, DR 10, RR 5;
    // channels 0, 1 and 5-8 keyed off
    private static List<GoldenEvent> EgtSustainLevel()
    {
        var fnums = Enumerable.Range(0, 9).Select(static c => 0x200 + 0x31 * c).ToArray();
        var blocks = Enumerable.Repeat(4, 9).ToArray();
        int[] sustainLevels = [15, 7, 15, 0, 10, 15, 3, 12, 15];
        var ev = new List<GoldenEvent> { W(0x01, 0x20) };
        for (var c = 0; c < 9; c++)
        {
            ev.AddRange(Voice(c, [0x21, 0x3F, 0x00, 0x0F, 0],
                [(c >= 5 ? 0x20 : 0) | 0x01, 0x04, 0xFA, (sustainLevels[c] << 4) | 5, 0], 0, fnums[c], blocks[c]));
        }

        ev.Add(G(4000));
        ev.AddRange(Keys([0, 1, 5, 6, 7, 8], fnums, blocks, false));
        ev.Add(G(3000));
        return ev;
    }

    // test_ym3812.py:644-651: waveforms 0-3 on modulators and carriers, alg 0 and 1, FB 3; WSE on, off, on
    private static List<GoldenEvent> Waveforms()
    {
        var ev = new List<GoldenEvent> { W(0x01, 0x20) };
        for (var c = 0; c < 9; c++)
        {
            ev.AddRange(Voice(c, [0x21, 0x14 + c, 0xF2, 0x14, c % 4], [0x21, 0x04, 0xF2, 0x14, (c + 1) % 4],
                (3 << 1) | (c % 2), 0x180 + 0x23 * c, 3 + c % 3));
        }

        ev.AddRange([G(1500), W(0x01, 0x00), G(1000), W(0x01, 0x20), G(1500)]);
        return ev;
    }

    // test_ym3812.py:658-694: every channel audible, then random writes to every register class (0xBD bit 5 always
    // 0), random gaps including 0; the order of the generator's draws is the prototype's, left to right
    private static List<GoldenEvent> RandomStream(uint seed, int total = 8000)
    {
        var rng = new XorShift32(seed);
        var ev = RandomSetup(rng);
        var done = 0;
        while (done < total)
        {
            var (register, value) = RandomWrite(rng);
            ev.Add(W(register, value));
            var gap = Math.Min(RandomGap(rng), total - done);
            if (gap != 0)
            {
                ev.Add(G(gap));
                done += gap;
            }
        }

        return ev;
    }

    // test_ym3812.py:661-670: WSE, the LFO depths, NTS, then every channel's operators, C0, A0 and a keyed B0
    private static List<GoldenEvent> RandomSetup(XorShift32 rng)
    {
        var ev = new List<GoldenEvent>();
        ev.Add(W(0x01, rng.Below(10) < 7 ? 0x20 : 0x00));
        ev.Add(W(0xBD, (int)rng.Below(4) << 6));
        ev.Add(W(0x08, (int)rng.Below(2) << 6));
        for (var c = 0; c < 9; c++)
        {
            foreach (var o in new[] { ModulatorOffsets[c], ModulatorOffsets[c] + 3 })
            {
                ev.Add(W(0x20 + o, (int)rng.Below(256)));
                var ksl = (int)rng.Below(4) << 6;
                ev.Add(W(0x40 + o, ksl | (int)rng.Below(28)));
                var attack = (3 + (int)rng.Below(13)) << 4;
                ev.Add(W(0x60 + o, attack | (int)rng.Below(16)));
                ev.Add(W(0x80 + o, (int)rng.Below(256)));
                ev.Add(W(0xE0 + o, (int)rng.Below(4)));
            }

            ev.Add(W(0xC0 + c, (int)rng.Below(16)));
            ev.Add(W(0xA0 + c, (int)rng.Below(256)));
            var block = (1 + (int)rng.Below(6)) << 2;
            ev.Add(W(0xB0 + c, 0x20 | block | (int)rng.Below(4)));
        }

        return ev;
    }

    // test_ym3812.py:673-686: one random write; the class, then the register, then the value
    private static (int Register, int Value) RandomWrite(XorShift32 rng)
    {
        var r = rng.Below(100);
        int register;
        int value;
        if (r < 45)
        {
            var baseRegister = OperatorBases[rng.Below(5)];
            register = baseRegister + OperatorOffsets[rng.Below(18)];
            value = (int)rng.Below(256);
            if ((register & 0xE0) == 0x40 && rng.Below(10) < 6)
            {
                value = (value & 0xC0) | (int)rng.Below(24);
            }
        }
        else if (r < 85)
        {
            var baseRegister = ChannelBases[rng.Below(3)];
            register = baseRegister + (int)rng.Below(9);
            value = (int)rng.Below(256);
        }
        else if (r < 95)
        {
            register = GlobalRegisters[rng.Below(6)];
            value = (int)rng.Below(256) & (register == 0xBD ? 0xDF : 0xFF);
        }
        else
        {
            register = RandomExtraRegisters[rng.Below((uint)RandomExtraRegisters.Length)];
            value = (int)rng.Below(256);
        }

        return (register, value);
    }

    // test_ym3812.py:688-689: the gap after a write, 0 on 40 of 100 draws
    private static int RandomGap(XorShift32 rng)
    {
        var g = rng.Below(100);
        if (g < 40)
        {
            return 0;
        }

        if (g < 80)
        {
            return 1 + (int)rng.Below(19);
        }

        return g < 97 ? 20 + (int)rng.Below(480) : 500 + (int)rng.Below(1500);
    }

    private readonly record struct GoldenEvent(bool IsWrite, int Register, int Value, int Samples);

    /// <summary>test_ym3812.py:552-567: Marsaglia's xorshift32 (shifts 13, 17, 5); Below(n) = Next() mod n.</summary>
    private sealed class XorShift32
    {
        public XorShift32(uint seed)
        {
            State = seed == 0 ? 1 : seed;
        }

        public uint State { get; private set; }

        public uint Next()
        {
            var x = State;
            x ^= x << 13;
            x ^= x >> 17;
            x ^= x << 5;
            State = x;
            return x;
        }

        public uint Below(uint n)
        {
            return Next() % n;
        }
    }
}
