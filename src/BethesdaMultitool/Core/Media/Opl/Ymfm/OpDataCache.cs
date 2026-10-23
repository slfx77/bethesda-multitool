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
// - opdata_cache (ymfm_fm.h:63-78) becomes a sealed class the operator owns and the registers fill by reference, as
//   the C++ struct is used; its waveform pointer becomes a reference to one of the register class's waveform arrays.
// - Its fields start at 0 (the C++ struct leaves them unset until the first prepare); eg_shift is 0 as in ymfm.

namespace BethesdaMultitool.Core.Media.Opl.Ymfm;

/// <summary>
///     ymfm_fm.h:63-78: what an operator's prepare computes from the registers and keeps static while it clocks.
/// </summary>
internal sealed class OpDataCache
{
    /// <summary>ymfm_fm.h:67: a phase step of this value means "recompute every sample" (PM is active).</summary>
    public const uint PhaseStepDynamic = 1;

    /// <summary>ymfm.h:266: the number of envelope states, the length of <see cref="EgRate" />.</summary>
    public const int EnvelopeStates = 6;

    /// <summary>The operator's waveform: 1,024 sign-and-attenuation entries (ymfm's <c>waveform</c> pointer).</summary>
    public ushort[] Waveform = [];

    /// <summary>The phase step, or <see cref="PhaseStepDynamic" /> while PM is active.</summary>
    public uint PhaseStep;

    /// <summary>Total level x 8 plus the key-scale attenuation.</summary>
    public uint TotalLevel;

    /// <summary>The channel's raw block and frequency number (used to compute the phase step).</summary>
    public uint BlockFreq;

    /// <summary>The detune value; always 0 on OPL.</summary>
    public int Detune;

    /// <summary>The frequency multiple as an x.1 value (1 means 0.5).</summary>
    public uint Multiple;

    /// <summary>The sustain level, shifted up to envelope units.</summary>
    public uint EgSustain;

    /// <summary>The envelope rate per <see cref="EnvelopeState" />, key scaling included.</summary>
    public readonly byte[] EgRate = new byte[EnvelopeStates];

    /// <summary>The envelope shift; always 0 on OPL.</summary>
    public byte EgShift;
}
