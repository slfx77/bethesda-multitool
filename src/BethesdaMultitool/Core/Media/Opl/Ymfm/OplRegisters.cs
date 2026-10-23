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
// (https://github.com/aaronsgiles/ymfm, commit 81aec25ccbb98f4873a255f7551ac4dadac59b4a, src/ymfm_opl.h and
// src/ymfm_opl.cpp).
// Modifications:
// - opl_registers_base<Revision> (ymfm_opl.h:113-276, ymfm_opl.cpp:45-375) is fixed at Revision 2, the YM3812
//   (opl2_registers, ymfm_opl.h:276): no template, IsOpl2 true and IsOpl3Plus/IsOpl4Plus false folded into every
//   accessor (the OPL3 register bank, newflag, new2flag, fourop_enable and the OPL3 operator map are not ported;
//   newflag() is 0 on OPL2, so ch_output_any is 1 and a waveform select is 2 bits).
// - The per-family flags are stated as the OPL2 values: DYNAMIC_OPS false, MODULATOR_DELAY true, EG_HAS_DEPRESS,
//   EG_HAS_REVERB and EG_HAS_SSG false (fm_registers_base defaults). Their code is not ported where false.
// - operator_map returns ymfm's fixed OPL2 map instead of filling an out structure; write keeps its two out
//   parameters and starts both at 0 (C++ leaves them unset): a write to 0xB9..0xBF still sets channel = index & 0x0F
//   and returns false, as the C++ does, and every other false return leaves both 0 (the engine reads them only on
//   true).
// - opl_clock_noise_and_lfo and opl_compute_phase_step (static functions in ymfm_opl.cpp) become a method and a static
//   method of this class. The PM term's int32 x uint32 product is written as a uint product (C's conversion).
// - lfo_am_offset and compute_phase_step drop their unused channel offset; test, rhythm_keyon, is_rhythm, ch_output_0
//   to ch_output_3, save_restore and log_keyon are not ported (no OPL2 output path reads them).
// - m_regdata starts zeroed (the C++ constructor leaves it unset until reset).
// - Debug getters added for tests: DebugRegister, DebugWaveform, DebugLfoAm.

namespace BethesdaMultitool.Core.Media.Opl.Ymfm;

/// <summary>
///     ymfm's OPL register class at revision 2 (YM3812): the 256 registers, the four waveforms, the noise and LFO
///     generators, and what an operator's prepare caches from them.
/// </summary>
internal sealed class OplRegisters
{
    /// <summary>ymfm_opl.h:123: one output.</summary>
    public const int Outputs = 1;

    /// <summary>ymfm_opl.h:124: nine channels.</summary>
    public const int Channels = 9;

    /// <summary>ymfm_opl.h:125: every channel's bit.</summary>
    public const uint AllChannels = (1u << Channels) - 1;

    /// <summary>ymfm_opl.h:126: eighteen operators.</summary>
    public const int Operators = Channels * 2;

    /// <summary>ymfm_opl.h:127: four waveforms on OPL2.</summary>
    public const int Waveforms = 4;

    /// <summary>ymfm_opl.h:128: 256 registers.</summary>
    public const int Registers = 0x100;

    /// <summary>ymfm_opl.h:129: the mode register, which controls the timers.</summary>
    public const ushort RegMode = 0x04;

    /// <summary>ymfm_opl.h:130: the clock prescale on OPL2 (one sample per 4 x 18 input clocks).</summary>
    public const byte DefaultPrescale = 4;

    /// <summary>ymfm_opl.h:132: the channels a CSM key-on reaches.</summary>
    public const uint CsmTriggerMask = AllChannels;

    /// <summary>ymfm_opl.h:135: the status bit timer A sets.</summary>
    public const byte StatusTimerA = 0x40;

    /// <summary>ymfm_opl.h:136: the status bit timer B sets.</summary>
    public const byte StatusTimerB = 0x20;

    /// <summary>ymfm_opl.h:137: the busy status bit; OPL exposes none.</summary>
    public const byte StatusBusy = 0;

    /// <summary>ymfm_opl.h:138: the status bit for an asserted IRQ.</summary>
    public const byte StatusIrq = 0x80;

    // ymfm_opl.cpp:51: the top 4 FNUM bits to a key-scale attenuation at block 7, in 0.75 dB units.
    private static readonly byte[] FnumToAtten = [0, 24, 32, 37, 40, 43, 45, 47, 48, 50, 51, 52, 53, 54, 55, 56];

    // ymfm_opl.cpp:263: the PM LFO's eight steps, a 1.3 fraction and sign.
    private static readonly sbyte[] PmScale = [8, 4, 0, -4, -8, -4, 0, 4];

    // ymfm_opl.cpp:150-160: OPL/OPL2 has a fixed map, two operators per channel.
    private static readonly uint[] FixedOperatorMap =
    [
        FmRegisterConstants.OperatorList(0, 3), // Channel 0 operators
        FmRegisterConstants.OperatorList(1, 4), // Channel 1 operators
        FmRegisterConstants.OperatorList(2, 5), // Channel 2 operators
        FmRegisterConstants.OperatorList(6, 9), // Channel 3 operators
        FmRegisterConstants.OperatorList(7, 10), // Channel 4 operators
        FmRegisterConstants.OperatorList(8, 11), // Channel 5 operators
        FmRegisterConstants.OperatorList(12, 15), // Channel 6 operators
        FmRegisterConstants.OperatorList(13, 16), // Channel 7 operators
        FmRegisterConstants.OperatorList(14, 17), // Channel 8 operators
    ];

    private readonly byte[] _regdata = new byte[Registers];
    private readonly ushort[][] _waveform = new ushort[Waveforms][];
    private ushort _lfoAmCounter;
    private ushort _lfoPmCounter;
    private uint _noiseLfsr = 1;
    private byte _lfoAm;

    /// <summary>ymfm_opl.cpp:65-108: build the waveforms.</summary>
    public OplRegisters()
    {
        for (var n = 0; n < Waveforms; n++)
        {
            _waveform[n] = new ushort[FmRegisterConstants.WaveformLength];
        }

        var wf0 = _waveform[0];
        var wf1 = _waveform[1];
        var wf2 = _waveform[2];
        var wf3 = _waveform[3];

        // create the waveforms
        for (uint index = 0; index < FmRegisterConstants.WaveformLength; index++)
        {
            wf0[index] = (ushort)(FmTables.AbsSinAttenuation(index) | (YmfmMath.Bitfield(index, 9) << 15));
        }

        // WAVEFORMS >= 4 on OPL2
        var zeroval = wf0[0];
        for (uint index = 0; index < FmRegisterConstants.WaveformLength; index++)
        {
            wf1[index] = YmfmMath.Bitfield(index, 9) != 0 ? zeroval : wf0[index];
            wf2[index] = (ushort)(wf0[index] & 0x7FFF);
            wf3[index] = YmfmMath.Bitfield(index, 8) != 0 ? zeroval : (ushort)(wf0[index] & 0x7FFF);
        }
    }

    /// <summary>ymfm_opl.h:150-157: a channel number's register offset.</summary>
    public static uint ChannelOffset(uint chnum)
    {
        return chnum;
    }

    /// <summary>
    ///     ymfm_opl.h:160-167: an operator number's register offset (three operators, then a gap of two).
    /// </summary>
    public static uint OperatorOffset(uint opnum)
    {
        return opnum + 2 * (opnum / 6);
    }

    /// <summary>ymfm_opl.cpp:143-160: each channel's operators (OPL2's fixed map).</summary>
    public static ReadOnlySpan<uint> OperatorMap()
    {
        return FixedOperatorMap;
    }

    /// <summary>
    ///     ymfm_opl.cpp:195-227: store a register write; true for a write to a key-on register, with the channel it
    ///     keys (<see cref="FmRegisterConstants.RhythmChannel" /> for 0xBD) and the operators' key-on bits.
    /// </summary>
    public bool Write(ushort index, byte data, out uint channel, out uint opmask)
    {
        channel = 0;
        opmask = 0;

        // writes to the mode register with high bit set ignore the low bits
        if (index == RegMode && YmfmMath.Bitfield(data, 7) != 0)
        {
            _regdata[index] |= 0x80;
        }
        else
        {
            _regdata[index] = data;
        }

        // handle writes to the rhythm keyons
        if (index == 0xBD)
        {
            channel = FmRegisterConstants.RhythmChannel;
            opmask = YmfmMath.Bitfield(data, 5) != 0 ? YmfmMath.Bitfield(data, 0, 5) : 0;
            return true;
        }

        // handle writes to the channel keyons
        if ((index & 0xF0) == 0xB0)
        {
            channel = (uint)(index & 0x0F);
            if (channel < 9)
            {
                opmask = YmfmMath.Bitfield(data, 5) != 0 ? 15u : 0;
                return true;
            }
        }

        return false;
    }

    /// <summary>ymfm_opl.cpp:116-119: every register to 0.</summary>
    public void Reset()
    {
        Array.Clear(_regdata);
    }

    /// <summary>
    ///     ymfm_opl.cpp:235-271: clock the 23-bit noise generator and the two fixed-rate LFOs; returns the PM LFO's
    ///     value for this sample.
    /// </summary>
    public int ClockNoiseAndLfo()
    {
        // OPL has a 23-bit noise generator for the rhythm section, running at
        // a constant rate, used only for percussion input
        _noiseLfsr <<= 1;
        _noiseLfsr |= YmfmMath.Bitfield(_noiseLfsr, 23) ^ YmfmMath.Bitfield(_noiseLfsr, 9) ^
                      YmfmMath.Bitfield(_noiseLfsr, 8) ^ YmfmMath.Bitfield(_noiseLfsr, 1);

        // OPL has two fixed-frequency LFOs, one for AM, one for PM

        // the AM LFO has 210*64 steps; at a nominal 50kHz output,
        // this equates to a period of 50000/(210*64) = 3.72Hz
        uint amCounter = _lfoAmCounter++;
        if (amCounter >= 210 * 64 - 1)
        {
            _lfoAmCounter = 0;
        }

        // low 8 bits are fractional; depth 0 is divided by 2, while depth 1 is times 2
        var shift = 9 - 2 * (int)LfoAmDepth();

        // AM value is the upper bits of the value, inverted across the midpoint
        // to produce a triangle
        _lfoAm = (byte)((amCounter < 105 * 64 ? amCounter : 210 * 64 + 63 - amCounter) >> shift);

        // the PM LFO has 8192 steps, or a nominal period of 6.1Hz
        uint pmCounter = _lfoPmCounter++;

        // PM LFO is broken into 8 chunks, each lasting 1024 steps; the PM value
        // depends on the upper bits of FNUM, so this value is a fraction and
        // sign to apply to that value, as a 1.3 value
        return PmScale[YmfmMath.Bitfield(pmCounter, 10, 3)] >> (int)(LfoPmDepth() ^ 1);
    }

    /// <summary>ymfm_opl.h:183: restart both LFOs.</summary>
    public void ResetLfo()
    {
        _lfoAmCounter = 0;
        _lfoPmCounter = 0;
    }

    /// <summary>ymfm_opl.h:187: the AM LFO's current value (the same for every channel on OPL).</summary>
    public uint LfoAmOffset()
    {
        return _lfoAm;
    }

    /// <summary>ymfm_opl.h:190: the noise generator's output bit.</summary>
    public uint NoiseState()
    {
        return _noiseLfsr >> 23;
    }

    /// <summary>ymfm_opl.cpp:282-341: fill an operator's cache from the registers.</summary>
    public void CacheOperatorData(uint choffs, uint opoffs, OpDataCache cache)
    {
        // set up the easy stuff
        cache.Waveform = _waveform[OpWaveform(opoffs) % Waveforms];

        // get frequency from the channel
        var blockFreq = cache.BlockFreq = ChBlockFreq(choffs);

        // compute the keycode: block_freq is:
        //
        //     111  |
        //     21098|76543210
        //     BBBFF|FFFFFFFF
        //     ^^^??
        //
        // the 4-bit keycode uses the top 3 bits plus one of the next two bits
        var keycode = YmfmMath.Bitfield(blockFreq, 10, 3) << 1;

        // lowest bit is determined by note_select(); note that it is
        // actually reversed from what the manual says, however
        keycode |= YmfmMath.Bitfield(blockFreq, 9 - (int)NoteSelect(), 1);

        // no detune adjustment on OPL
        cache.Detune = 0;

        // multiple value, as an x.1 value (0 means 0.5)
        // replace the low bit with a table lookup to give 0,1,2,3,4,5,6,7,8,9,10,10,12,12,15,15
        var multiple = OpMultiple(opoffs);
        cache.Multiple = ((multiple & 0xE) | YmfmMath.Bitfield(0xC2AA, (int)multiple)) * 2;
        if (cache.Multiple == 0)
        {
            cache.Multiple = 1;
        }

        // phase step, or PHASE_STEP_DYNAMIC if PM is active; this depends on block_freq, detune,
        // and multiple, so compute it after we've done those
        cache.PhaseStep = OpLfoPmEnable(opoffs) == 0
            ? ComputePhaseStep(opoffs, cache, 0)
            : OpDataCache.PhaseStepDynamic;

        // total level, scaled by 8
        cache.TotalLevel = OpTotalLevel(opoffs) << 3;

        // pre-add key scale level
        var ksl = OpKsl(opoffs);
        if (ksl != 0)
        {
            var keyScale = OplKeyScaleAtten(YmfmMath.Bitfield(blockFreq, 10, 3), YmfmMath.Bitfield(blockFreq, 6, 4));
            cache.TotalLevel += keyScale << (int)ksl;
        }

        // 4-bit sustain level, but 15 means 31 so effectively 5 bits
        cache.EgSustain = OpSustainLevel(opoffs);
        cache.EgSustain |= (cache.EgSustain + 1) & 0x10;
        cache.EgSustain <<= 5;

        // determine KSR adjustment for envelope rates
        var ksrval = keycode >> (int)(2 * (OpKsr(opoffs) ^ 1));
        cache.EgRate[(int)EnvelopeState.Attack] =
            (byte)FmRegisterConstants.EffectiveRate(OpAttackRate(opoffs) * 4, ksrval);
        cache.EgRate[(int)EnvelopeState.Decay] =
            (byte)FmRegisterConstants.EffectiveRate(OpDecayRate(opoffs) * 4, ksrval);
        cache.EgRate[(int)EnvelopeState.Sustain] = OpEgSustain(opoffs) != 0
            ? (byte)0
            : (byte)FmRegisterConstants.EffectiveRate(OpReleaseRate(opoffs) * 4, ksrval);
        cache.EgRate[(int)EnvelopeState.Release] =
            (byte)FmRegisterConstants.EffectiveRate(OpReleaseRate(opoffs) * 4, ksrval);
        cache.EgRate[(int)EnvelopeState.Depress] = 0x3F;
    }

    /// <summary>
    ///     ymfm_opl.cpp:372-375: an operator's phase step, with the PM LFO's value applied only while its VIB bit (0x20
    ///     bit 6) is set.
    /// </summary>
    public uint ComputePhaseStep(uint opoffs, OpDataCache cache, int lfoRawPm)
    {
        return OplComputePhaseStep(cache.BlockFreq, cache.Multiple, OpLfoPmEnable(opoffs) != 0 ? lfoRawPm : 0);
    }

    /// <summary>
    ///     ymfm_opl.cpp:45-53: a key-scale attenuation from the block (3 bits) and the top 4 FNUM bits, in 0.75 dB
    ///     units (6 dB per octave).
    /// </summary>
    public static uint OplKeyScaleAtten(uint block, uint fnum4Msb)
    {
        // this table uses the top 4 bits of FNUM and are the maximal values
        // (for when block == 7). Values for other blocks can be computed by
        // subtracting 8 for each block below 7.
        var result = FnumToAtten[fnum4Msb] - 8 * (int)(block ^ 7);
        return (uint)Math.Max(0, result);
    }

    /// <summary>
    ///     ymfm_opl.cpp:348-369: the phase step from a block and frequency number, a frequency multiple (x.1) and a PM
    ///     value. C's arithmetic is kept: the PM product is a uint32 and its shift is logical.
    /// </summary>
    public static uint OplComputePhaseStep(uint blockFreq, uint multiple, int lfoRawPm)
    {
        // OPL phase calculation has no detuning, but uses FNUMs like
        // the OPN version, and computes PM a bit differently

        // extract frequency number as a 12-bit fraction
        var fnum = YmfmMath.Bitfield(blockFreq, 0, 10) << 2;

        // apply the phase adjustment based on the upper 3 bits
        // of FNUM and the PM depth parameters
        fnum += unchecked((uint)lfoRawPm * YmfmMath.Bitfield(blockFreq, 7, 3)) >> 1;

        // keep fnum to 12 bits
        fnum &= 0xFFF;

        // apply block shift to compute phase step
        var block = YmfmMath.Bitfield(blockFreq, 10, 3);
        var phaseStep = (fnum << (int)block) >> 2;

        // apply frequency multiplier (which is cached as an x.1 value)
        return (phaseStep * multiple) >> 1;
    }

    // system-wide registers (ymfm_opl.h:203-218)

    /// <summary>ymfm_opl.h:203: waveform select enable (0x01 bit 5), OPL2 only.</summary>
    public uint WaveformEnable()
    {
        return Byte(0x01, 5, 1);
    }

    /// <summary>ymfm_opl.h:204: timer A's value, 8 bits widened to 10.</summary>
    public uint TimerAValue()
    {
        return Byte(0x02, 0, 8) * 4;
    }

    /// <summary>ymfm_opl.h:205: timer B's value.</summary>
    public uint TimerBValue()
    {
        return Byte(0x03, 0, 8);
    }

    /// <summary>ymfm_opl.h:206: the status bits the mode register masks.</summary>
    public uint StatusMask()
    {
        return Byte(0x04, 0, 8) & 0x78;
    }

    /// <summary>ymfm_opl.h:207: the IRQ reset bit.</summary>
    public uint IrqReset()
    {
        return Byte(0x04, 7, 1);
    }

    /// <summary>ymfm_opl.h:208: reset timer B's status.</summary>
    public uint ResetTimerB()
    {
        return Byte(0x04, 7, 1) | Byte(0x04, 5, 1);
    }

    /// <summary>ymfm_opl.h:209: reset timer A's status.</summary>
    public uint ResetTimerA()
    {
        return Byte(0x04, 7, 1) | Byte(0x04, 6, 1);
    }

    /// <summary>ymfm_opl.h:210 (enable_timer_b()): timer B is always enabled on OPL.</summary>
    public static uint EnableTimerB => 1;

    /// <summary>ymfm_opl.h:211 (enable_timer_a()): timer A is always enabled on OPL.</summary>
    public static uint EnableTimerA => 1;

    /// <summary>ymfm_opl.h:212: load (start) timer B.</summary>
    public uint LoadTimerB()
    {
        return Byte(0x04, 1, 1);
    }

    /// <summary>ymfm_opl.h:213: load (start) timer A.</summary>
    public uint LoadTimerA()
    {
        return Byte(0x04, 0, 1);
    }

    /// <summary>ymfm_opl.h:214: composite sine mode (0x08 bit 7).</summary>
    public uint Csm()
    {
        return Byte(0x08, 7, 1);
    }

    /// <summary>ymfm_opl.h:215: note select (0x08 bit 6).</summary>
    public uint NoteSelect()
    {
        return Byte(0x08, 6, 1);
    }

    /// <summary>ymfm_opl.h:216: AM depth (0xBD bit 7).</summary>
    public uint LfoAmDepth()
    {
        return Byte(0xBD, 7, 1);
    }

    /// <summary>ymfm_opl.h:217: PM depth (0xBD bit 6).</summary>
    public uint LfoPmDepth()
    {
        return Byte(0xBD, 6, 1);
    }

    /// <summary>ymfm_opl.h:218: rhythm mode (0xBD bit 5).</summary>
    public uint RhythmEnable()
    {
        return Byte(0xBD, 5, 1);
    }

    // per-channel registers (ymfm_opl.h:225-228)

    /// <summary>ymfm_opl.h:225: block (B0 bits 2-4), FNUM high (B0 bits 0-1) and FNUM low (A0) as 13 bits.</summary>
    public uint ChBlockFreq(uint choffs)
    {
        return Word(0xB0, 0, 5, 0xA0, 0, 8, choffs);
    }

    /// <summary>ymfm_opl.h:226: feedback (C0 bits 1-3).</summary>
    public uint ChFeedback(uint choffs)
    {
        return Byte(0xC0, 1, 3, choffs);
    }

    /// <summary>ymfm_opl.h:227: the connection (C0 bit 0): 0 FM, 1 additive.</summary>
    public uint ChAlgorithm(uint choffs)
    {
        return Byte(0xC0, 0, 1, choffs);
    }

    // per-operator registers (ymfm_opl.h:235-246)

    /// <summary>ymfm_opl.h:235: AM (0x20 bit 7).</summary>
    public uint OpLfoAmEnable(uint opoffs)
    {
        return Byte(0x20, 7, 1, opoffs);
    }

    /// <summary>ymfm_opl.h:236: VIB (0x20 bit 6).</summary>
    public uint OpLfoPmEnable(uint opoffs)
    {
        return Byte(0x20, 6, 1, opoffs);
    }

    /// <summary>ymfm_opl.h:237: EGT, the sustain hold (0x20 bit 5).</summary>
    public uint OpEgSustain(uint opoffs)
    {
        return Byte(0x20, 5, 1, opoffs);
    }

    /// <summary>ymfm_opl.h:238: KSR (0x20 bit 4).</summary>
    public uint OpKsr(uint opoffs)
    {
        return Byte(0x20, 4, 1, opoffs);
    }

    /// <summary>ymfm_opl.h:239: MULT (0x20 bits 0-3).</summary>
    public uint OpMultiple(uint opoffs)
    {
        return Byte(0x20, 0, 4, opoffs);
    }

    /// <summary>ymfm_opl.h:240: KSL (0x40 bits 6-7), its two bits swapped.</summary>
    public uint OpKsl(uint opoffs)
    {
        var temp = Byte(0x40, 6, 2, opoffs);
        return YmfmMath.Bitfield(temp, 1) | (YmfmMath.Bitfield(temp, 0) << 1);
    }

    /// <summary>ymfm_opl.h:241: TL (0x40 bits 0-5).</summary>
    public uint OpTotalLevel(uint opoffs)
    {
        return Byte(0x40, 0, 6, opoffs);
    }

    /// <summary>ymfm_opl.h:242: AR (0x60 bits 4-7).</summary>
    public uint OpAttackRate(uint opoffs)
    {
        return Byte(0x60, 4, 4, opoffs);
    }

    /// <summary>ymfm_opl.h:243: DR (0x60 bits 0-3).</summary>
    public uint OpDecayRate(uint opoffs)
    {
        return Byte(0x60, 0, 4, opoffs);
    }

    /// <summary>ymfm_opl.h:244: SL (0x80 bits 4-7).</summary>
    public uint OpSustainLevel(uint opoffs)
    {
        return Byte(0x80, 4, 4, opoffs);
    }

    /// <summary>ymfm_opl.h:245: RR (0x80 bits 0-3).</summary>
    public uint OpReleaseRate(uint opoffs)
    {
        return Byte(0x80, 0, 4, opoffs);
    }

    /// <summary>ymfm_opl.h:246: the waveform (0xE0 bits 0-1) while waveform select is enabled, else 0.</summary>
    public uint OpWaveform(uint opoffs)
    {
        return WaveformEnable() != 0 ? Byte(0xE0, 0, 2, opoffs) : 0;
    }

    /// <summary>A register's stored value (for tests; not in ymfm).</summary>
    public byte DebugRegister(int index)
    {
        return _regdata[index];
    }

    /// <summary>Waveform <paramref name="index" /> (for tests; not in ymfm).</summary>
    public ReadOnlySpan<ushort> DebugWaveform(int index)
    {
        return _waveform[index];
    }

    /// <summary>The AM LFO's current value (for tests; not in ymfm).</summary>
    public byte DebugLfoAm()
    {
        return _lfoAm;
    }

    // ymfm_opl.h:250-253: a field of one register
    private uint Byte(uint offset, int start, int count, uint extraOffset = 0)
    {
        return YmfmMath.Bitfield(_regdata[offset + extraOffset], start, count);
    }

    // ymfm_opl.h:256-259: two registers' fields joined
    private uint Word(uint offset1, int start1, int count1, uint offset2, int start2, int count2, uint extraOffset = 0)
    {
        return (Byte(offset1, start1, count1, extraOffset) << count2) | Byte(offset2, start2, count2, extraOffset);
    }
}
