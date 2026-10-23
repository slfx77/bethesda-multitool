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
// - ymfm_output<NumOutputs> (ymfm.h:289-318) is fixed at one output, the OPL2's (opl2_registers OUTPUTS = 1), so its
//   int32 data[1] becomes one int field; clear, clamp16 and roundtrip_fp keep their arithmetic and return nothing.

namespace BethesdaMultitool.Core.Media.Opl.Ymfm;

/// <summary>ymfm.h:289-318: the chip's one output (OPL2 is mono), summed over the channels for one sample.</summary>
internal struct YmfmOutput
{
    /// <summary>The output value (ymfm's <c>data[0]</c>).</summary>
    public int Data;

    /// <summary>ymfm.h:292-297: set the output to 0.</summary>
    public void Clear()
    {
        Data = 0;
    }

    /// <summary>ymfm.h:300-305: clamp the output to a 16-bit signed value.</summary>
    public void Clamp16()
    {
        Data = YmfmMath.Clamp(Data, -32768, 32767);
    }

    /// <summary>ymfm.h:308-313: run the output through the YM3014 DAC's round trip.</summary>
    public void RoundtripFp()
    {
        Data = YmfmMath.RoundtripFp(Data);
    }
}
