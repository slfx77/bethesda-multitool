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
// (https://github.com/aaronsgiles/ymfm, commit 81aec25ccbb98f4873a255f7551ac4dadac59b4a, src/ymfm_fm.h).
// Modifications:
// - fm_registers_base (ymfm_fm.h:86-149) keeps only what the OPL2 path reads: RHYTHM_CHANNEL, WAVEFORM_LENGTH,
//   operator_list and effective_rate. Its per-family flags (DYNAMIC_OPS, EG_HAS_DEPRESS, EG_HAS_REVERB, EG_HAS_SSG,
//   MODULATOR_DELAY) and default accessors (status_mask, irq_reset, noise_enable, rhythm_enable, op_ssg_eg_enable,
//   op_ssg_eg_mode) are not ported here: OplRegisters states the OPL2 values, and the code those flags switch off on
//   OPL2 (SSG-EG, the depress and reverb stages, dynamic operators) is not ported at all.

namespace BethesdaMultitool.Core.Media.Opl.Ymfm;

/// <summary>
///     ymfm_fm.h:86-149: the constants and helpers every ymfm register class shares, as the OPL2 path uses them.
/// </summary>
internal static class FmRegisterConstants
{
    /// <summary>ymfm_fm.h:90: the channel a register write reports for the rhythm key-ons (0xBD on OPL).</summary>
    public const uint RhythmChannel = 0xFF;

    /// <summary>ymfm_fm.h:93: the length of a full waveform.</summary>
    public const uint WaveformLength = 0x400;

    /// <summary>
    ///     ymfm_fm.h:138-141: four operator numbers packed into one value, 0xFF meaning none.
    /// </summary>
    public static uint OperatorList(byte o1 = 0xFF, byte o2 = 0xFF, byte o3 = 0xFF, byte o4 = 0xFF)
    {
        return (uint)o1 | ((uint)o2 << 8) | ((uint)o3 << 16) | ((uint)o4 << 24);
    }

    /// <summary>
    ///     ymfm_fm.h:145-148: a raw ADSR rate with the key-scale rate added, 0 kept 0, clamped to 63.
    /// </summary>
    public static uint EffectiveRate(uint rawrate, uint ksr)
    {
        return rawrate == 0 ? 0 : Math.Min(rawrate + ksr, 63);
    }
}
