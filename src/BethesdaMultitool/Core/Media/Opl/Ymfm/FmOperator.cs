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
// (https://github.com/aaronsgiles/ymfm, commit 81aec25ccbb98f4873a255f7551ac4dadac59b4a, src/ymfm_fm.h and
// src/ymfm_fm.ipp).
// Modifications:
// - fm_operator<RegisterType> (ymfm_fm.h:165-242, ymfm_fm.ipp:373-786) is fixed to OplRegisters (no template).
// - The SSG-EG paths (clock_ssg_eg_state, m_ssg_inverted and its tests in clock, start_attack, start_release and
//   envelope_attenuation), the OPLL depress stage, the OPQ/OPZ reverb stage and compute_noise_volume (OPM) are not
//   ported: OPL2's EG_HAS_SSG, EG_HAS_DEPRESS and EG_HAS_REVERB are false, so on OPL2 that code never runs;
//   start_attack loses its is_restart parameter, which only SSG-EG passes as true.
// - The attack step keeps C's arithmetic: ~m_env_attenuation promotes to int, its product with the uint32 increment
//   is a uint32 and the shift is logical; the uint16 sum is truncated as the C++ assignment truncates it.
// - m_owner (unused on this path), save_restore and the keyon log are not ported.
// - Debug getter added for tests: DebugPhase (the raw 10.10 phase).

namespace BethesdaMultitool.Core.Media.Opl.Ymfm;

/// <summary>ymfm_fm.ipp:373-786: one operator (slot) of the OPL2: its envelope generator and its phase.</summary>
internal sealed class FmOperator
{
    /// <summary>ymfm_fm.h:168: the attenuation above which the operator is treated as silent.</summary>
    public const uint EgQuiet = 0x380;

    private readonly OpDataCache _cache = new();
    private readonly uint _opoffs;
    private readonly OplRegisters _regs;
    private uint _choffs;
    private uint _phase;
    private ushort _envAttenuation = 0x3FF;
    private EnvelopeState _envState = EnvelopeState.Release;
    private byte _keyState;
    private byte _keyonLive;

    /// <summary>ymfm_fm.ipp:373-386.</summary>
    public FmOperator(OplRegisters regs, uint opoffs)
    {
        _regs = regs;
        _opoffs = opoffs;
    }

    /// <summary>The operator's register offset.</summary>
    public uint Opoffs => _opoffs;

    /// <summary>The register offset of the channel it is assigned to.</summary>
    public uint Choffs => _choffs;

    /// <summary>ymfm_fm.h:194: the current phase, the top bits of the 10.10 value.</summary>
    public uint Phase => _phase >> 10;

    /// <summary>ymfm_fm.ipp:393-403: back to the power-on state.</summary>
    public void Reset()
    {
        // reset our data
        _phase = 0;
        _envAttenuation = 0x3FF;
        _envState = EnvelopeState.Release;
        _keyState = 0;
        _keyonLive = 0;
    }

    /// <summary>ymfm_fm.h:185: set the channel this operator belongs to.</summary>
    public void SetChoffs(uint choffs)
    {
        _choffs = choffs;
    }

    /// <summary>
    ///     ymfm_fm.ipp:426-438: cache the register data, clock the key state; true while the operator is not silent
    ///     after its release.
    /// </summary>
    public bool Prepare()
    {
        // cache the data
        _regs.CacheOperatorData(_choffs, _opoffs, _cache);

        // clock the key state
        ClockKeystate(_keyonLive != 0 ? 1u : 0u);
        _keyonLive = (byte)(_keyonLive & ~(1 << (int)KeyonType.Csm));

        // we're active until we're quiet after the release
        return _envState != EnvelopeState.Release || _envAttenuation < EgQuiet;
    }

    /// <summary>
    ///     ymfm_fm.ipp:445-460: clock the envelope on an envelope cycle (<paramref name="envCounter" /> is an x.2
    ///     value), then the phase.
    /// </summary>
    public void Clock(uint envCounter, int lfoRawPm)
    {
        // clock the envelope if on an envelope cycle; env_counter is a x.2 value
        if (YmfmMath.Bitfield(envCounter, 0, 2) == 0)
        {
            ClockEnvelope(envCounter >> 2);
        }

        // clock the phase
        ClockPhase(lfoRawPm);
    }

    /// <summary>ymfm_fm.ipp:469-490: the operator's 14-bit signed output for a phase and an AM offset.</summary>
    public int ComputeVolume(uint phase, uint amOffset)
    {
        // the low 10 bits of phase represents a full 2*PI period over
        // the full sin wave

        // early out if the envelope is effectively off
        if (_envAttenuation > EgQuiet)
        {
            return 0;
        }

        // get the absolute value of the sin, as attenuation, as a 4.8 fixed point value
        uint sinAttenuation = _cache.Waveform[phase & (FmRegisterConstants.WaveformLength - 1)];

        // get the attenuation from the envelope generator as a 4.6 value, shifted up to 4.8
        var envAttenuation = EnvelopeAttenuation(amOffset) << 2;

        // combine into a 5.8 value, then convert from attenuation to 13-bit linear volume
        var result = (int)FmTables.AttenuationToVolume((sinAttenuation & 0x7FFF) + envAttenuation);

        // negate if in the negative part of the sin wave (sign bit gives 14 bits)
        return YmfmMath.Bitfield(sinAttenuation, 15) != 0 ? -result : result;
    }

    /// <summary>ymfm_fm.ipp:518-522: set or clear one key-on source.</summary>
    public void KeyOnOff(uint on, KeyonType type)
    {
        _keyonLive = (byte)((_keyonLive & ~(1 << (int)type)) | (int)(YmfmMath.Bitfield(on, 0) << (int)type));
    }

    /// <summary>The envelope state (ymfm_fm.h:209).</summary>
    public EnvelopeState DebugEgState()
    {
        return _envState;
    }

    /// <summary>The envelope attenuation (ymfm_fm.h:210).</summary>
    public ushort DebugEgAttenuation()
    {
        return _envAttenuation;
    }

    /// <summary>The cached register data (ymfm_fm.h:212).</summary>
    public OpDataCache DebugCache()
    {
        return _cache;
    }

    /// <summary>The raw 10.10 phase (for tests; not in ymfm).</summary>
    public uint DebugPhase()
    {
        return _phase;
    }

    /// <summary>
    ///     ymfm_fm.ipp:767-786: the envelope's attenuation with AM (when the operator's AM bit is set) and the cached
    ///     total level added, clamped to 0x3FF.
    /// </summary>
    public uint EnvelopeAttenuation(uint amOffset)
    {
        var result = (uint)(_envAttenuation >> _cache.EgShift);

        // add in LFO AM modulation
        if (_regs.OpLfoAmEnable(_opoffs) != 0)
        {
            result += amOffset;
        }

        // add in total level and KSL from the cache
        result += _cache.TotalLevel;

        // clamp to max, apply shift, and return
        return Math.Min(result, 0x3FFu);
    }

    // ymfm_fm.ipp:531-555: start the attack (OPL2 has no SSG-EG restart)
    private void StartAttack()
    {
        // don't change anything if already in attack state
        if (_envState == EnvelopeState.Attack)
        {
            return;
        }

        _envState = EnvelopeState.Attack;

        // reset the phase when we start an attack due to a key on
        _phase = 0;

        // if the attack rate >= 62 then immediately go to max attenuation
        if (_cache.EgRate[(int)EnvelopeState.Attack] >= 62)
        {
            _envAttenuation = 0;
        }
    }

    // ymfm_fm.ipp:562-578: start the release
    private void StartRelease()
    {
        // don't change anything if already in release state
        if (_envState >= EnvelopeState.Release)
        {
            return;
        }

        _envState = EnvelopeState.Release;
    }

    // ymfm_fm.ipp:585-611: act on a change of the key state
    private void ClockKeystate(uint keystate)
    {
        // has the key changed?
        if ((keystate ^ _keyState) == 0)
        {
            return;
        }

        _keyState = (byte)keystate;

        // if the key has turned on, start the attack; otherwise, start the release
        if (keystate != 0)
        {
            StartAttack();
        }
        else
        {
            StartRelease();
        }
    }

    // ymfm_fm.ipp:674-740: one envelope step
    private void ClockEnvelope(uint envCounter)
    {
        // handle attack->decay transitions
        if (_envState == EnvelopeState.Attack && _envAttenuation == 0)
        {
            _envState = EnvelopeState.Decay;
        }

        // handle decay->sustain transitions; it is important to do this immediately
        // after the attack->decay transition above in the event that the sustain level
        // is set to 0 (in which case we will skip right to sustain without doing any
        // decay)
        if (_envState == EnvelopeState.Decay && _envAttenuation >= _cache.EgSustain)
        {
            _envState = EnvelopeState.Sustain;
        }

        // fetch the appropriate 6-bit rate value from the cache
        uint rate = _cache.EgRate[(int)_envState];

        // compute the rate shift value; this is the shift needed to
        // apply to the env_counter such that it becomes a 5.11 fixed
        // point number
        var rateShift = (int)(rate >> 2);
        envCounter <<= rateShift;

        // see if the fractional part is 0; if not, it's not time to clock
        if (YmfmMath.Bitfield(envCounter, 0, 11) != 0)
        {
            return;
        }

        // determine the increment based on the non-fractional part of env_counter
        var relevantBits = YmfmMath.Bitfield(envCounter, rateShift <= 11 ? 11 : rateShift, 3);
        var increment = FmTables.AttenuationIncrement(rate, relevantBits);

        // attack is the only one that increases
        if (_envState == EnvelopeState.Attack)
        {
            // glitch means that attack rates of 62/63 don't increment if
            // changed after the initial key on (where they are handled
            // specially); nukeykt confirms this happens on OPM, OPN, OPL/OPLL
            // at least so assuming it is true for everyone
            if (rate < 62)
            {
                // C: ~uint16 promotes to int, times uint32 is a uint32 product, logical shift, uint16 assignment
                var step = unchecked((uint)~(int)_envAttenuation * increment) >> 4;
                _envAttenuation = unchecked((ushort)(_envAttenuation + step));
            }

            return;
        }

        // all other cases are similar: non-SSG-EG cases just apply the increment
        uint attenuation = _envAttenuation + increment;

        // clamp the final attenuation
        if (attenuation >= 0x400)
        {
            attenuation = 0x3FF;
        }

        _envAttenuation = (ushort)attenuation;
    }

    // ymfm_fm.ipp:749-759: advance the phase, recomputing the step each sample while PM is active
    private void ClockPhase(int lfoRawPm)
    {
        // read from the cache, or recalculate if PM active
        var phaseStep = _cache.PhaseStep;
        if (phaseStep == OpDataCache.PhaseStepDynamic)
        {
            phaseStep = _regs.ComputePhaseStep(_opoffs, _cache, lfoRawPm);
        }

        // finally apply the step to the current phase value
        _phase += phaseStep;
    }
}
