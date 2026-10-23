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
// - fm_channel<RegisterType> (ymfm_fm.h:250-336, ymfm_fm.ipp:797-960) is fixed to OplRegisters (no template).
// - Only output_2op is ported. output_4op (OPN/OPM/OPL3 four-operator channels) is not ported, and the rhythm
//   outputs (output_rhythm_ch6/7/8, ymfm_fm.ipp:1084-1170) are REFUSED: FmEngine.Output throws before a channel is
//   asked for rhythm output (0xBD bit 5), so nothing is rendered in their place.
// - MODULATOR_DELAY is true on OPL2, so output_2op modulates by the previous sample's operator 1 value
//   (m_feedback[1]) with the other branch of each MODULATOR_DELAY test removed; ch_output_any is 1 on OPL2 (newflag()
//   is 0), so its early return is removed.
// - keyonoff drops its chnum parameter (used only by the keyon log); m_owner, save_restore and the log are not ported.
// - The phase sum phase() + opmod keeps C's uint32 wrap.

namespace BethesdaMultitool.Core.Media.Opl.Ymfm;

/// <summary>ymfm_fm.ipp:797-960: one OPL2 channel, its two operators and operator 1's feedback memory.</summary>
internal sealed class FmChannel
{
    private readonly uint _choffs;
    private readonly short[] _feedback = new short[2];
    private readonly FmOperator?[] _op = new FmOperator?[4];
    private readonly OplRegisters _regs;
    private short _feedbackIn;

    /// <summary>ymfm_fm.ipp:797-806.</summary>
    public FmChannel(OplRegisters regs, uint choffs)
    {
        _regs = regs;
        _choffs = choffs;
    }

    /// <summary>The channel's register offset.</summary>
    public uint Choffs => _choffs;

    /// <summary>ymfm_fm.ipp:813-818: clear the feedback memory.</summary>
    public void Reset()
    {
        // reset our data
        _feedback[0] = 0;
        _feedback[1] = 0;
        _feedbackIn = 0;
    }

    /// <summary>ymfm_fm.h:268-274: assign operator <paramref name="index" /> (or none).</summary>
    public void Assign(int index, FmOperator? op)
    {
        _op[index] = op;
        op?.SetChoffs(_choffs);
    }

    /// <summary>
    ///     ymfm_fm.ipp:839-851: set or clear one key-on source on each operator, bit n of the states for operator n.
    /// </summary>
    public void KeyOnOff(uint states, KeyonType type)
    {
        for (var opnum = 0; opnum < _op.Length; opnum++)
        {
            _op[opnum]?.KeyOnOff(YmfmMath.Bitfield(states, opnum), type);
        }
    }

    /// <summary>ymfm_fm.ipp:857-869: prepare every operator; true if any is active.</summary>
    public bool Prepare()
    {
        uint activeMask = 0;

        // prepare all operators and determine if they are active
        for (var opnum = 0; opnum < _op.Length; opnum++)
        {
            if (_op[opnum]?.Prepare() == true)
            {
                activeMask |= 1u << opnum;
            }
        }

        return activeMask != 0;
    }

    /// <summary>ymfm_fm.ipp:876-890: shift operator 1's feedback memory, then clock every operator.</summary>
    public void Clock(uint envCounter, int lfoRawPm)
    {
        // clock the feedback through
        _feedback[0] = _feedback[1];
        _feedback[1] = _feedbackIn;

        foreach (var op in _op)
        {
            op?.Clock(envCounter, lfoRawPm);
        }
    }

    /// <summary>
    ///     ymfm_fm.ipp:913-958: add this two-operator channel's output: connection 0 = operator 1 modulates operator
    ///     2, connection 1 = both summed and clamped; operator 1 may feed back on itself. OPL2 modulates by the
    ///     previous sample's operator 1 (MODULATOR_DELAY).
    /// </summary>
    public void Output2Op(ref YmfmOutput output, int rshift, int clipmax)
    {
        // The first 2 operators should be populated
        var op0 = _op[0] ?? throw new InvalidOperationException("Channel operator 1 is not assigned.");
        var op1 = _op[1] ?? throw new InvalidOperationException("Channel operator 2 is not assigned.");

        // AM amount is the same across all operators; compute it once
        var amOffset = _regs.LfoAmOffset();

        // operator 1 has optional self-feedback
        var opmod = 0;
        var feedback = _regs.ChFeedback(_choffs);
        if (feedback != 0)
        {
            opmod = (_feedback[0] + _feedback[1]) >> (int)(10 - feedback);
        }

        // compute the 14-bit volume/value of operator 1 and update the feedback (ymfm's op1value, read only when
        // MODULATOR_DELAY is false, is not kept)
        _feedbackIn = (short)op0.ComputeVolume(unchecked(op0.Phase + (uint)opmod), amOffset);

        // Algorithms for two-operator case:
        //    0: O1 -> O2 -> out
        //    1: (O1 + O2) -> out
        int result;
        if (YmfmMath.Bitfield(_regs.ChAlgorithm(_choffs), 0) == 0)
        {
            // some OPL chips use the previous sample for modulation instead of
            // the current sample (MODULATOR_DELAY, true on OPL2)
            opmod = _feedback[1] >> 1;
            result = op1.ComputeVolume(unchecked(op1.Phase + (uint)opmod), amOffset) >> rshift;
        }
        else
        {
            result = _feedback[1] >> rshift;
            result += op1.ComputeVolume(op1.Phase, amOffset) >> rshift;
            var clipmin = -clipmax - 1;
            result = YmfmMath.Clamp(result, clipmin, clipmax);
        }

        // add to the output
        output.Data += result;
    }

    /// <summary>The operator at <paramref name="index" /> (ymfm_fm.h:306).</summary>
    public FmOperator? DebugOperator(int index)
    {
        return _op[index];
    }
}
