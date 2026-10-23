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

using BethesdaMultitool.Core.Media.Opl.Ymfm;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Media.Opl.Ymfm;

/// <summary>
///     The S4 port of ymfm's YM3812 against ymfm's rules, the C# twins of the prototype's self-checks
///     (TestOutput/music-fm-prototype-20261022/python/test_ym3812.py; its run, 24 of 24 passing and 23 of 23 wrong
///     changes caught, is out/opl2/test_ym3812.txt and test_ym3812_mutate.txt, rerun by this package as
///     receipts/out/test_ym3812.txt). Every expected value is independent of the code under test: a value the porting
///     brief cites, a closed form simulated here from the rule's statement, or a rule restated from ymfm's source at
///     81aec25 (file:line in each test). Where a check could pass by accident a near miss is scored too, and the test
///     fails unless the near miss is rejected. The table pins are FmTablesTests; the nine golden renders,
///     Ym3812GoldenTests.
/// </summary>
public sealed class Ym3812Tests
{
    private const int StepFor440 = 9280;

    // ymfm_opl.cpp:304-307: MULT 0..15 as an x.1 value
    private static readonly uint[] MultiplesTimesTwo = [1, 2, 4, 6, 8, 10, 12, 14, 16, 18, 20, 20, 24, 24, 30, 30];

    // ymfm_opl.h:240: register KSL 0..3 shifts an attenuation of 26 by 0, 2, 1, 3 (the two bits swapped)
    private static readonly uint[] KeyScaleLevels = [0, 26 << 2, 26 << 1, 26 << 3];

    // ymfm_opl.cpp:263: the PM LFO's eight steps at depth 1, and at depth 0 (one bit less)
    private static readonly int[] PmStepsDeep = [8, 4, 0, -4, -8, -4, 0, 4];
    private static readonly int[] PmStepsShallow = [4, 2, 0, -2, -4, -2, 0, 2];

    // the Rates test's AR, DR, RR and SL sets
    private static readonly (int Ar, int Dr, int Rr, int Sl)[] RateSets =
        [(15, 0, 0, 0), (7, 4, 15, 9), (1, 13, 3, 15)];

    // the AM values the AmGate test applies, 0 to past the 10-bit cap
    private static readonly uint[] AmValues = [0, 1, 13, 52, 200, 1023];

    // the Vibrato test's PM values (every value the LFO produces, both signs) and multiples
    private static readonly long[] VibratoPm = [-8, -4, -2, 0, 2, 4, 8];
    private static readonly long[] VibratoMultiples = [1, 2, 30];

    [Fact]
    public void Waveforms_AreYmfmsFour_WithThePlus25FloorOfTheSilentHalves()
    {
        // ymfm_opl.cpp:65-108: wf0 = |sin| attenuation with the sign in bit 15; wf1 half sine, wf2 |sine|, wf3 quarters
        var regs = new OplRegisters();
        var w0 = regs.DebugWaveform(0).ToArray();
        var w1 = regs.DebugWaveform(1).ToArray();
        var w2 = regs.DebugWaveform(2).ToArray();
        var w3 = regs.DebugWaveform(3).ToArray();
        var zero = w0[0];
        Assert.Equal(0x859, zero);
        Assert.Equal(0x859 | 0x8000, w0[512]);
        for (var i = 0; i < 1024; i++)
        {
            Assert.Equal((i & 0x200) != 0 ? zero : w0[i], w1[i]);
            Assert.Equal(w0[i] & 0x7FFF, w2[i]);
            Assert.Equal((i & 0x100) != 0 ? zero : w0[i] & 0x7FFF, w3[i]);
        }

        // the "silent" halves are not silent: the zero value reads +25 (brief section 8), the peak 8,168
        Assert.Equal(25u, FmTables.AttenuationToVolume(zero));
        Assert.Equal(8168u, FmTables.AttenuationToVolume(0));
    }

    [Fact]
    public void Constants_MultipleKeyScaleAndSampleRate_AreYmfms()
    {
        var chip = new OplTestChip();

        // ymfm_opl.cpp:304-307: MULT 0..15 as an x.1 value: 0.5, 1, 2, 3, ..., 10, 10, 12, 12, 15, 15
        var multiples = new List<uint>();
        for (var m = 0; m < 16; m++)
        {
            chip.Write(0x20, m);
            chip.Engine.Clock(0x1FF);
            multiples.Add(chip.Operator(0).DebugCache().Multiple);
        }

        Assert.Equal(MultiplesTimesTwo, multiples.ToArray());

        // ymfm_opl.h:240 swaps the two KSL bits: register KSL 0..3 shifts the attenuation by 0, 2, 1, 3 (block 4,
        // FNUM 0x244, whose top 4 bits are 9: fnum_to_atten[9] 50 - 8 x (4 ^ 7) = 26)
        chip.Write(0xA0, 0x44);
        chip.Write(0xB0, (4 << 2) | 0x2);
        var levels = new List<uint>();
        for (var ksl = 0; ksl < 4; ksl++)
        {
            chip.Write(0x40, ksl << 6);
            chip.Engine.Clock(0x1FF);
            levels.Add(chip.Operator(0).DebugCache().TotalLevel);
        }

        Assert.Equal(KeyScaleLevels, levels.ToArray());
        Assert.Equal(56u, OplRegisters.OplKeyScaleAtten(7, 15));
        Assert.Equal(48u, OplRegisters.OplKeyScaleAtten(6, 15));
        Assert.Equal(0u, OplRegisters.OplKeyScaleAtten(0, 15));
        Assert.Equal(0u, OplRegisters.OplKeyScaleAtten(7, 0));

        // ymfm_fm.h:402-409: clock / (4 x 18)
        Assert.Equal(49_715u, chip.Chip.SampleRate(OplTestChip.Clock));
    }

    [Fact]
    public void RoundtripFp_MatchesTheCitedValuesAndTheClosedForm_NotClampThenMask()
    {
        // ymfm.h:227-249, values cited by the brief (section 12)
        (int Input, short Output)[] cited =
        [
            (511, 511), (512, 512), (1023, 1022), (-513, -514), (16447, 16384), (-16447, -16448), (40000, 32767),
            (-40000, -32768),
        ];
        foreach (var (input, output) in cited)
        {
            Assert.Equal(output, YmfmMath.RoundtripFp(input));
        }

        // the closed form: keep the top 9 significant bits below the sign (bit_length - 9 low bits cleared), after the
        // overflow checks
        for (var v = -80_000; v <= 80_000; v++)
        {
            int expected;
            if (v < -32768)
            {
                expected = -32768;
            }
            else if (v > 32767)
            {
                expected = 32767;
            }
            else
            {
                var shift = Math.Max(BitLength(v ^ (v >> 31)) - 9, 0);
                expected = (v >> shift) << shift;
            }

            Assert.Equal(expected, YmfmMath.RoundtripFp(v));
        }

        // near miss: clamp first, then mask, would turn 40,000 into 32,704
        var clamped = Math.Clamp(40_000, -32768, 32767);
        var nearShift = Math.Max(BitLength(clamped ^ (clamped >> 31)) - 9, 0);
        Assert.Equal(32704, (clamped >> nearShift) << nearShift);
        Assert.NotEqual(32704, YmfmMath.RoundtripFp(40_000));
    }

    [Fact]
    public void SingleSineOperator_Fnum244Block4_Is439991Hz_AtTheExpectedLevel()
    {
        var chip = new OplTestChip();
        chip.SineVoice();
        chip.Generate(1); // the key-on is seen at the prepare of this sample
        Assert.Equal((uint)StepFor440, chip.Operator(3).DebugCache().PhaseStep);
        var samples = chip.Generate(2 * 49_715);
        var frequency = ZeroCrossFrequency(samples, OplTestChip.SampleRate);
        var formula = 0x244 * 16 * OplTestChip.SampleRate / (1 << 20);
        Assert.InRange(frequency, 439.991 - 0.005, 439.991 + 0.005);
        Assert.InRange(frequency, formula - 0.005, formula + 0.005);

        // 8,168 >> 1 = 4,084 through roundtrip_fp: 4,080 and -4,088; RMS of a sine
        Assert.Equal(4080, samples.Max());
        Assert.Equal(-4088, samples.Min());
        var rms = Math.Sqrt(samples.Sum(static s => (double)s * s) / samples.Length);
        Assert.InRange(rms, 4084 / Math.Sqrt(2) * 0.99, 4084 / Math.Sqrt(2) * 1.01);

        // TL 8 = 6 dB: peak 2,040
        var quieter = new OplTestChip();
        quieter.SineVoice(new SineVoiceSetup { TotalLevel = 8 });
        quieter.Generate(1);
        Assert.Equal(2040, quieter.Generate(49_715).Max());

        // MULT 0 = x 0.5: half the frequency
        var half = new OplTestChip();
        half.SineVoice(new SineVoiceSetup { Multiple = 0 });
        half.Generate(1);
        var halfFrequency = ZeroCrossFrequency(half.Generate(49_715), OplTestChip.SampleRate);
        Assert.InRange(halfFrequency, formula / 2 - 0.005, formula / 2 + 0.005);
    }

    [Fact]
    public void Envelope_AttackAndDecayEndAtThePredictedClocks_AndTheIndexNearMissDisagrees()
    {
        // KSR 0 at block 4 (ksrval 2): AR 8 / DR 4 / SL 1 is rates 34 and 18 with sustain 32; AR 12 / DR 13 / SL 8 is
        // rates 50 and 54 with sustain 256, the every-clock branch; each keyed after five silent spans
        (int Ar, int Dr, int Sl, int RateA, int RateD, int Sustain)[] envelopes =
            [(8, 4, 1, 34, 18, 32), (12, 13, 8, 50, 54, 256)];
        int[] silentSpans = [777, 1000, 1501, 2222, 3333];
        var nearRejected = 0;
        foreach (var envelope in envelopes)
        {
            foreach (var pre in silentSpans)
            {
                if (CheckEnvelope(envelope, pre))
                {
                    nearRejected++;
                }
            }
        }

        // near miss: the step index one bit higher (the prototype's run rejected it on 8 of 10)
        Assert.True(nearRejected > 0, "the index near miss never disagreed with the closed form");
    }

    [Fact]
    public void WaveformSelect_AppliesOnlyWhileWseIsSet()
    {
        var chip = new OplTestChip();
        chip.SineVoice(new SineVoiceSetup { Waveform = 1, WaveformSelect = false });
        chip.Generate(1);
        var before = chip.Generate(4000);
        Assert.Equal(1, chip.Engine.Regs.DebugRegister(0xE3));
        Assert.Equal(0u, chip.Engine.Regs.OpWaveform(3));
        Assert.Equal(-4088, before.Min());

        chip.Write(0x01, 0x20); // WSE on: the stored E0 applies at the next prepare
        chip.Generate(1);
        var halfSine = chip.Generate(4000);
        Assert.Equal(1u, chip.Engine.Regs.OpWaveform(3));
        Assert.Equal(12, halfSine.Min()); // the zero half reads +25 >> 1
        Assert.Equal(4080, halfSine.Max());

        chip.Write(0x01, 0x00); // WSE off again: back to the sine
        chip.Generate(1);
        Assert.Equal(-4088, chip.Generate(4000).Min());
    }

    [Fact]
    public void KeyEdges_SameSampleOffOnIsNoEdge_AClockBetweenReattacks()
    {
        var chip = new OplTestChip();
        chip.SineVoice();
        chip.Generate(300);
        var op = chip.Operator(3);
        chip.Write(0xB0, (4 << 2) | 0x2);
        chip.Write(0xB0, 0x20 | (4 << 2) | 0x2);
        chip.Generate(1);
        Assert.Equal(301u * StepFor440, op.DebugPhase()); // no restart

        chip.Write(0xB0, (4 << 2) | 0x2);
        chip.Generate(1);
        Assert.Equal(EnvelopeState.Release, op.DebugEgState());
        chip.Write(0xB0, 0x20 | (4 << 2) | 0x2);
        chip.Generate(1);
        Assert.Equal((uint)StepFor440, op.DebugPhase()); // re-attack: the phase restarted, one step since
    }

    [Fact]
    public void ModulatorDelay_AdditiveOperator1IsOneSampleLate()
    {
        // ymfm_opl.h:134: MODULATOR_DELAY on OPL2; run a sounds operator 2 alone, run b operator 1 alone with the same
        // envelope; operator 1's term is the previous sample's
        var a = new OplTestChip();
        a.SineVoice(new SineVoiceSetup { C0 = 0x01, ModulatorAttack = 0, CarrierAttack = 15 });
        a.Generate(1);
        var sa = a.Generate(2000);

        var b = new OplTestChip();
        b.SineVoice(new SineVoiceSetup { C0 = 0x01, ModulatorAttack = 0, CarrierAttack = 0 });
        b.Write(0x60, 0xF0);
        b.Write(0x80, 0x00);
        b.Write(0x40, 0x00);
        b.Write(0x20, 0x21);
        b.Generate(1);
        var sb = b.Generate(2000);

        Assert.Equal(4080, sa.Max());
        Assert.Equal(sa[..1999], sb[1..]); // one sample late
        Assert.NotEqual(sa, sb); // near miss: no delay
    }

    [Fact]
    public void Lfo_AmPeaksAndPeriod_PmStepsAndPeriod()
    {
        // ymfm_opl.cpp:235-263: AM 210 x 64 steps, depth 1 peak 52 (4.875 dB), depth 0 peak 13; PM 8,192 steps
        var deep = new OplRegisters();
        deep.Write(0xBD, 0xC0, out _, out _);
        var am = new int[3 * 13440];
        var pm = new int[3 * 13440];
        for (var i = 0; i < am.Length; i++)
        {
            pm[i] = deep.ClockNoiseAndLfo();
            am[i] = deep.DebugLfoAm();
        }

        Assert.Equal(52, am[..13440].Max());
        Assert.Equal(13440, FirstPeriod(am, 13440));
        Assert.Equal(8192, FirstPeriod(pm, 8192));
        Assert.Equal(PmStepsDeep, Enumerable.Range(0, 8).Select(k => pm[1024 * k]).ToArray());

        var shallow = new OplRegisters();
        var am0 = new int[13440];
        var pm0 = new int[13440];
        for (var i = 0; i < am0.Length; i++)
        {
            pm0[i] = shallow.ClockNoiseAndLfo();
            am0[i] = shallow.DebugLfoAm();
        }

        Assert.Equal(13, am0.Max());
        Assert.Equal(PmStepsShallow, Enumerable.Range(0, 8).Select(k => pm0[1024 * k]).ToArray());
    }

    [Fact]
    public void PrepareCadence_IdlePreparesEvery4097Clocks()
    {
        // ymfm_fm.ipp:1287-1302: "m_prepare_count++ >= 4096" prepares on the 4,097th idle clock (near miss 4,096)
        var chip = new OplTestChip();
        chip.Write(0x20, 0x01);
        chip.Engine.Clock(0x1FF); // prepares (modified); the count is reset
        var gaps = new List<int>();
        var n = 0;
        var last = 0;
        while (gaps.Count < 3)
        {
            chip.Engine.Clock(0x1FF);
            n++;
            if (chip.Engine.DebugPrepareCount() == 0)
            {
                gaps.Add(n - last);
                last = n;
            }
        }

        Assert.Equal(3, gaps.Count);
        Assert.All(gaps, static gap => Assert.Equal(4097, gap));
    }

    [Fact]
    public void Writes_TakeEffectAtTheNextSample_NotOneLate()
    {
        var keyedLater = new OplTestChip();
        keyedLater.SineVoice(new SineVoiceSetup { Key = false });
        Assert.All(keyedLater.Generate(5), static s => Assert.Equal((short)0, s));
        keyedLater.Write(0xB0, 0x20 | (4 << 2) | 0x2);
        var xs = keyedLater.Generate(200);

        var keyedInSetup = new OplTestChip();
        keyedInSetup.SineVoice();
        var ys = keyedInSetup.Generate(200);

        Assert.Equal(ys, xs);
        Assert.NotEqual((short)0, xs[0]);
        Assert.NotEqual(ys[..199].Prepend((short)0).ToArray(), xs); // near miss: one sample late
        Assert.Equal(200u * StepFor440, keyedLater.Operator(3).DebugPhase());
    }

    [Fact]
    public void Rates_KsrNoteSelectSustain15AndEgt_RestatedFromYmfm_WithEveryNearMissRejected()
    {
        // ymfm_opl.cpp:296-341 and ymfm_fm.h:145-148, restated (WantRates): keycode = block << 1 | FNUM bit (9 - NTS);
        // ksrval = keycode >> (KSR ? 0 : 2); eff(R) = 0 if R == 0 else min(4R + ksrval, 63); rates [eff(AR), eff(DR),
        // EGT ? 0 : eff(RR), eff(RR)]; sustain (SL | ((SL + 1) & 0x10)) << 5. Every register a case sets is written
        // before its clock, so the cases need no order.
        var chip = new OplTestChip();
        var observed = new List<(RateCase Case, EgRates Rates)>();
        foreach (var c in RateCases())
        {
            chip.Write(0x08, c.NoteSelect << 6);
            chip.Write(0xA0, 0x55);
            chip.Write(0xB0, (c.Block << 2) | c.FnumHigh);
            chip.Write(0x23, (c.Hold << 5) | (c.KeyScale << 4) | 1);
            chip.Write(0x63, (c.Rates.Ar << 4) | c.Rates.Dr);
            chip.Write(0x83, (c.Rates.Sl << 4) | c.Rates.Rr);
            chip.Engine.Clock(0x1FF);
            var cache = chip.Operator(3).DebugCache();
            observed.Add((c, new EgRates(cache.EgRate[1], cache.EgRate[2], cache.EgRate[3], cache.EgRate[4],
                cache.EgSustain)));
        }

        Assert.Equal(768, observed.Count);
        Assert.Equal(0, Disagreements(observed, static c => WantRates(c, c.NoteSelect, c.KeyScale, c.Hold, true,
            c.Rates.Rr)));

        // each near miss (NTS ignored, KSR ignored, SL 15 not promoted, EGT 0 holding, release at the decay rate) must
        // disagree somewhere; the prototype's run counted 72, 328, 256, 256 and 512 of 768
        Assert.Equal(72, Disagreements(observed, static c => WantRates(c, 0, c.KeyScale, c.Hold, true, c.Rates.Rr)));
        Assert.Equal(328, Disagreements(observed, static c => WantRates(c, c.NoteSelect, 0, c.Hold, true, c.Rates.Rr)));
        Assert.Equal(256, Disagreements(observed, static c => WantRates(c, c.NoteSelect, c.KeyScale, c.Hold, false,
            c.Rates.Rr)));
        Assert.Equal(256, Disagreements(observed, static c => WantRates(c, c.NoteSelect, c.KeyScale, 1, true,
            c.Rates.Rr)));
        Assert.Equal(512, Disagreements(observed, static c => WantRates(c, c.NoteSelect, c.KeyScale, c.Hold, true,
            c.Rates.Dr)));
    }

    [Fact]
    public void AmGate_AppliesOnlyToAnOperatorWithAmSet()
    {
        // ymfm_fm.ipp:767-786 restated: min((attenuation >> eg_shift) + (AM ? am : 0) + total_level, 0x3FF)
        var chip = new OplTestChip();
        chip.SineVoice(new SineVoiceSetup { TotalLevel = 5 });
        chip.Generate(64);
        var op = chip.Operator(3);
        var bad = 0;
        var near = 0;
        for (var amBit = 0; amBit < 2; amBit++)
        {
            chip.Write(0x23, (amBit << 7) | 0x21);
            chip.Generate(1);
            var cache = op.DebugCache();
            var baseValue = (uint)(op.DebugEgAttenuation() >> cache.EgShift) + cache.TotalLevel;
            var amSet = amBit != 0;
            foreach (var am in AmValues)
            {
                var got = op.EnvelopeAttenuation(am);
                var applied = amSet ? am : 0;
                if (got != Math.Min(baseValue + applied, 0x3FFu))
                {
                    bad++;
                }

                if (got != Math.Min(baseValue, 0x3FFu))
                {
                    near++;
                }
            }
        }

        Assert.Equal(0, bad);
        Assert.Equal(5, near); // near miss "AM never applied" disagrees on the five non-zero AM values with AM set
    }

    [Fact]
    public void Vibrato_InCsUint32Arithmetic_SignInvertedNearMissRejected_AndTheVibGate()
    {
        // ymfm_opl.cpp:348-375 restated in C's uint32 arithmetic (VibratoPhaseStep), over every 13-bit block_freq;
        // near miss: the PM sign inverted
        var cases = (
            from blockFreq in Enumerable.Range(0, 8192)
            from pm in VibratoPm
            from multiple in VibratoMultiples
            select (BlockFreq: (long)blockFreq, Pm: pm, Multiple: multiple,
                Got: (long)OplRegisters.OplComputePhaseStep((uint)blockFreq, (uint)multiple, (int)pm))).ToList();
        Assert.Equal(172_032, cases.Count);
        Assert.Equal(0, cases.Count(static c => c.Got != VibratoPhaseStep(c.BlockFreq, c.Pm, c.Multiple)));
        Assert.Equal(128_512, cases.Count(static c => c.Got != VibratoPhaseStep(c.BlockFreq, -c.Pm, c.Multiple)));

        // the VIB bit (0x20 bit 6) gates the PM value
        var chip = new OplTestChip();
        chip.SineVoice(new SineVoiceSetup { FNumber = 0x2C4, Block = 5 });
        chip.Generate(1);
        for (var vib = 0; vib < 2; vib++)
        {
            chip.Write(0x23, (vib << 6) | 0x21);
            chip.Generate(1);
            var cache = chip.Operator(3).DebugCache();
            Assert.Equal(OplRegisters.OplComputePhaseStep(cache.BlockFreq, cache.Multiple, 8 * vib),
                chip.Engine.Regs.ComputePhaseStep(3, cache, 8));
        }
    }

    [Fact]
    public void RhythmMode_IsRefusedAtTheNextSample_NotAtTheWrite_AndNotRenderedAsMelodic()
    {
        // FmEngine.Output refuses 0xBD bit 5 (ymfm's rhythm outputs, ymfm_fm.ipp:1084-1170, are not ported): the write
        // is stored, the next sample throws (near miss: a refusal at the write would fail the test at Write)
        var rhythm = new OplTestChip();
        rhythm.SineVoice();
        rhythm.Generate(10);
        rhythm.Write(0xBD, 0x20);
        var refusal = Assert.Throws<NotSupportedException>(() => rhythm.Generate(1));
        Assert.Contains("rhythm mode", refusal.Message, StringComparison.Ordinal);

        // set and cleared again between two samples: no sample is made with it, so nothing is refused, and the output
        // equals a chip that never saw the two writes (no rhythm key-on: BD bits 0 to 4 are 0)
        var toggled = new OplTestChip();
        toggled.SineVoice();
        var reference = new OplTestChip();
        reference.SineVoice();
        Assert.Equal(reference.Generate(10), toggled.Generate(10));
        toggled.Write(0xBD, 0x20);
        toggled.Write(0xBD, 0x00);
        Assert.Equal(reference.Generate(200), toggled.Generate(200));
    }

    private static byte Eff(int rate, int ksrval)
    {
        return rate == 0 ? (byte)0 : (byte)Math.Min(4 * rate + ksrval, 63);
    }

    // one envelope keyed after pre silent samples, checked against the closed form; true when the index near miss
    // disagrees with it
    private static bool CheckEnvelope((int Ar, int Dr, int Sl, int RateA, int RateD, int Sustain) envelope, int pre)
    {
        var chip = new OplTestChip();
        chip.SineVoice(new SineVoiceSetup
        {
            CarrierAttack = envelope.Ar, CarrierDecay = envelope.Dr, CarrierSustain = envelope.Sl, Key = false,
        });
        chip.Generate(pre);
        chip.Write(0xB0, 0x20 | (4 << 2) | 0x2); // key on: seen at the next clock
        var clock0 = (long)(chip.Engine.DebugEnvCounter() / 4) + 1;
        var predicted = PredictEnvelope(clock0, 0x3FF, envelope.RateA, envelope.RateD, envelope.Sustain, 0);
        var near = PredictEnvelope(clock0, 0x3FF, envelope.RateA, envelope.RateD, envelope.Sustain, 1);
        var op = chip.Operator(3);
        var (seenDecay, seenSustain) = FirstStateClocks(chip, op, predicted.Sustain - clock0 + 50);

        var hold = op.DebugEgAttenuation();
        chip.Generate(3000);
        var rates = op.DebugCache().EgRate;
        Assert.Equal(new byte[] { (byte)envelope.RateA, (byte)envelope.RateD, 0, 0 }, rates[1..5]);
        Assert.Equal(predicted.Decay, seenDecay);
        Assert.Equal(predicted.Sustain, seenSustain);
        Assert.True(hold >= envelope.Sustain, $"held attenuation {hold} below the sustain level {envelope.Sustain}");
        Assert.Equal(hold, op.DebugEgAttenuation()); // EGT 1 holds
        return near != predicted;
    }

    // the clocks (env_counter >> 2) at which the operator is first seen in DECAY and in SUSTAIN over the next samples
    private static (long? Decay, long? Sustain) FirstStateClocks(OplTestChip chip, FmOperator op, long samples)
    {
        long? decay = null;
        long? sustain = null;
        for (var n = 0; n < samples; n++)
        {
            chip.Generate(1);
            var clock = (long)(chip.Engine.DebugEnvCounter() / 4);
            var state = op.DebugEgState();
            if (state == EnvelopeState.Decay)
            {
                decay ??= clock;
            }
            else if (state == EnvelopeState.Sustain)
            {
                sustain ??= clock;
            }
        }

        return (decay, sustain);
    }

    // the 768 cases of the Rates test: NTS, block, FNUM bits 8-9, KSR, EGT, then the rate set
    private static IEnumerable<RateCase> RateCases()
    {
        return
            from noteSelect in Enumerable.Range(0, 2)
            from block in Enumerable.Range(0, 8)
            from fnumHigh in Enumerable.Range(0, 4)
            from keyScale in Enumerable.Range(0, 2)
            from hold in Enumerable.Range(0, 2)
            from rates in RateSets
            select new RateCase(noteSelect, block, fnumHigh, keyScale, hold, rates);
    }

    // the restated rate rule for a case; each near miss changes one argument
    private static EgRates WantRates(RateCase c, int noteSelect, int keyScale, int hold, bool promote, int release)
    {
        var blockFreq = (c.Block << 10) | (c.FnumHigh << 8) | 0x55;
        var keycode = (c.Block << 1) | ((blockFreq >> (9 - noteSelect)) & 1);
        var ksrval = keycode >> (keyScale != 0 ? 0 : 2);
        var sl = c.Rates.Sl;
        var sustain = promote ? sl | ((sl + 1) & 0x10) : sl;
        var sustainRate = hold != 0 ? (byte)0 : Eff(release, ksrval);
        return new EgRates(Eff(c.Rates.Ar, ksrval), Eff(c.Rates.Dr, ksrval), sustainRate, Eff(release, ksrval),
            (uint)(sustain << 5));
    }

    private static int Disagreements(List<(RateCase Case, EgRates Rates)> observed, Func<RateCase, EgRates> want)
    {
        return observed.Count(o => o.Rates != want(o.Case));
    }

    // ymfm_opl.cpp:348-375 in C's uint32 arithmetic (int32 x uint32 is a uint32 product, then a logical shift), with
    // explicit 32-bit masks as the prototype wrote it
    private static long VibratoPhaseStep(long blockFreq, long pm, long multiple)
    {
        const long mask = 0xFFFFFFFF;
        var hi = (blockFreq >> 7) & 7;
        var block = (int)((blockFreq >> 10) & 7);
        var add = (((pm & mask) * hi) & mask) >> 1;
        var fnum = ((((blockFreq & 0x3FF) << 2) + add) & mask) & 0xFFF;
        return (((((fnum << block) & mask) >> 2) * multiple) & mask) >> 1;
    }

    private static int BitLength(int value)
    {
        return 32 - System.Numerics.BitOperations.LeadingZeroCount((uint)value);
    }

    private static int FirstPeriod(int[] values, int length)
    {
        var head = values.AsSpan(0, length);
        for (var p = 1; p + length <= values.Length; p++)
        {
            if (values.AsSpan(p, length).SequenceEqual(head))
            {
                return p;
            }
        }

        return -1;
    }

    /// <summary>
    ///     test_ym3812.py:114-120: frequency from interpolated positive-going zero crossings, first to last.
    /// </summary>
    private static double ZeroCrossFrequency(short[] samples, double sampleRate)
    {
        var crossings = new List<double>();
        for (var i = 1; i < samples.Length; i++)
        {
            if (samples[i - 1] < 0 && samples[i] >= 0)
            {
                crossings.Add(i - 1 + (double)-samples[i - 1] / (samples[i] - samples[i - 1]));
            }
        }

        return (crossings.Count - 1) * sampleRate / (crossings[^1] - crossings[0]);
    }

    /// <summary>
    ///     test_ym3812.py:236-265: the closed form of the brief (section 6), not the port: at clock c (env_counter
    ///     &gt;&gt; 2) the ATTACK -&gt; DECAY and DECAY -&gt; SUSTAIN checks, then a step: with rs = rate &gt;&gt; 2,
    ///     when rs &lt;= 11 every 2^(11 - rs) clocks with index (c &gt;&gt; (11 - rs)) &amp; 7, when rs &gt;= 12 every
    ///     clock with index c &amp; 7; the increment is that nibble of the increment table (pinned in FmTablesTests).
    ///     Attack: att += (-(att + 1) x inc) &gt;&gt; 4 below rate 62; otherwise att += inc, capped at 0x3FF.
    ///     <paramref name="indexShift" /> 1 is the near miss (the index one bit higher). Returns the clocks DECAY and
    ///     SUSTAIN begin.
    /// </summary>
    private static (long? Decay, long Sustain) PredictEnvelope(long clock0, int attenuation0, int rateAttack,
        int rateDecay, int sustain, int indexShift)
    {
        var attenuation = attenuation0;
        var attack = true;
        var decay = false;
        long? decayClock = null;
        for (var c = clock0; c < clock0 + 1_000_000; c++)
        {
            if (attack && attenuation == 0)
            {
                attack = false;
                decay = true;
                decayClock = c;
            }

            if (decay && attenuation >= sustain)
            {
                return (decayClock, c);
            }

            var increment = EnvelopeIncrement(c, attack ? rateAttack : rateDecay, indexShift);
            attenuation = attack
                ? AttackStep(attenuation, increment, rateAttack)
                : Math.Min(attenuation + increment, 0x3FF);
        }

        throw new InvalidOperationException("The envelope never reached its sustain level.");
    }

    // the closed form's increment at clock c: 0 on a clock the rate does not step on (a step of 0 changes nothing)
    private static int EnvelopeIncrement(long c, int rate, int indexShift)
    {
        var rs = rate >> 2;
        long index;
        if (rs <= 11)
        {
            if (c % (1L << (11 - rs)) != 0)
            {
                return 0;
            }

            index = (c >> (11 - rs + indexShift)) & 7;
        }
        else
        {
            index = (c >> indexShift) & 7;
        }

        return (int)((FmTables.IncrementTable[rate] >> (4 * (int)index)) & 0xF);
    }

    // an attack step below rate 62 (62 and 63 attack at the key-on, not by steps)
    private static int AttackStep(int attenuation, int increment, int rate)
    {
        return rate < 62 ? attenuation + ((-(attenuation + 1) * increment) >> 4) : attenuation;
    }

    // one Rates case: NTS, block, FNUM bits 8-9, KSR, EGT and the rate set
    private readonly record struct RateCase(int NoteSelect, int Block, int FnumHigh, int KeyScale, int Hold,
        (int Ar, int Dr, int Rr, int Sl) Rates);

    // an operator's cached rates for attack, decay, sustain and release, and its sustain level
    private readonly record struct EgRates(byte Attack, byte Decay, byte Sustain, byte Release, uint SustainLevel);
}
