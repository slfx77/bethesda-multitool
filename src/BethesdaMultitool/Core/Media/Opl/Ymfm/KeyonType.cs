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
// - keyon_type (ymfm_fm.h:44-49) becomes a C# enum with its values unchanged.

namespace BethesdaMultitool.Core.Media.Opl.Ymfm;

/// <summary>
///     ymfm_fm.h:44-49: the three key-on sources of an operator; it is keyed while any of them is on (the bit of each
///     source in the operator's live key-on byte is its value).
/// </summary>
internal enum KeyonType
{
    /// <summary>A channel's own key-on (register B0 bit 5 on OPL).</summary>
    Normal = 0,

    /// <summary>A rhythm-mode key-on (register BD bits 0 to 4 on OPL).</summary>
    Rhythm = 1,

    /// <summary>A composite sine mode key-on from timer A.</summary>
    Csm = 2,
}
