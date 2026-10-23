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
// - envelope_state (ymfm.h:258-267) becomes a C# enum with its values unchanged; EG_STATES becomes
//   OpDataCache.EnvelopeStates.

namespace BethesdaMultitool.Core.Media.Opl.Ymfm;

/// <summary>ymfm.h:258-267: an operator's envelope stage, used as the index of its cached rates.</summary>
internal enum EnvelopeState
{
    /// <summary>OPLL only; never entered on OPL2.</summary>
    Depress = 0,

    /// <summary>Attack: the attenuation falls toward 0.</summary>
    Attack = 1,

    /// <summary>Decay: the attenuation rises toward the sustain level.</summary>
    Decay = 2,

    /// <summary>Sustain: held (EGT 1) or decaying at the release rate (EGT 0).</summary>
    Sustain = 3,

    /// <summary>Release: the attenuation rises at the release rate.</summary>
    Release = 4,

    /// <summary>OPQ/OPZ only; never entered on OPL2.</summary>
    Reverb = 5,
}
