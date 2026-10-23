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
// - ym3812 (ymfm_opl.h:594-630, ymfm_opl.cpp:1114-1243) keeps reset, sample_rate, invalidate_caches, read_status,
//   read, write_address, write_data, write and generate; save_restore is not ported.
// - generate takes a Span<short> and writes each sample's one output after the YM3014 round trip (the value
//   roundtrip_fp returns, which fits 16 bits) instead of filling an array of ymfm_output<1>; the per-sample steps
//   (clock all channels, output with a right shift of 1 and clip 32,767, round trip) are ymfm's.
// - A constructor without an interface uses ymfm's default interface (YmfmInterface).
// - Debug getter added for tests: DebugEngine.

namespace BethesdaMultitool.Core.Media.Opl.Ymfm;

/// <summary>
///     ymfm's YM3812 (OPL2), ported from ymfm 81aec25 (BSD-3, Aaron Giles): two ports (address, data), the status
///     read, and one mono sample per 72 input clocks: 3,579,545 / 72 = 49,715.903 Hz at the usual crystal, which
///     <see cref="SampleRate" /> truncates to 49,715 (ymfm's integer). A caller that paces writes or resamples must
///     use the exact clock / 72.0: the integer is 18 ppm off (65 ms of drift an hour). A register write takes effect
///     at the next generated sample. Rhythm mode output is refused (see <see cref="FmEngine.Output" />).
/// </summary>
internal sealed class Ym3812
{
    private readonly FmEngine _fm;
    private byte _address;

    /// <summary>ymfm_opl.cpp:1114-1118: a chip behind ymfm's default interface.</summary>
    public Ym3812()
        : this(new YmfmInterface())
    {
    }

    /// <summary>ymfm_opl.cpp:1114-1118.</summary>
    public Ym3812(YmfmInterface intf)
    {
        _fm = new FmEngine(intf);
    }

    /// <summary>ymfm_opl.cpp:1125-1129: reset the engine (status, registers, channels, operators).</summary>
    public void Reset()
    {
        // reset the engines
        _fm.Reset();
    }

    /// <summary>
    ///     ymfm_opl.h:611: the output rate for an input clock, clock / 72 on OPL2 in integer arithmetic (49,715 for
    ///     3,579,545, whose exact rate is 49,715.903 Hz): a label, not a rate to pace or resample with.
    /// </summary>
    public uint SampleRate(uint inputClock)
    {
        return _fm.SampleRate(inputClock);
    }

    /// <summary>ymfm_opl.h:612: mark every channel modified, so the next sample prepares.</summary>
    public void InvalidateCaches()
    {
        _fm.InvalidateCaches();
    }

    /// <summary>ymfm_opl.cpp:1147-1150: the status register; bits 1 and 2 always read as set.</summary>
    public byte ReadStatus()
    {
        return (byte)(_fm.Status() | 0x06);
    }

    /// <summary>
    ///     ymfm_opl.cpp:1157-1171: a read from port <paramref name="offset" />: the status, or 0xFF from port 1.
    /// </summary>
    public byte Read(uint offset)
    {
        byte result = 0xFF;

        // case 1: "inhibit" according to datasheet
        if ((offset & 1) == 0)
        {
            // status port
            result = ReadStatus();
        }

        return result;
    }

    /// <summary>ymfm_opl.cpp:1178-1186: set the register address.</summary>
    public void WriteAddress(byte data)
    {
        // YM3812 doesn't expose a busy signal, but it does indicate that
        // address writes should be no faster than every 12 clocks
        _fm.Intf.SetBusyEnd(12u * _fm.ClockPrescale);

        // just set the address
        _address = data;
    }

    /// <summary>ymfm_opl.cpp:1194-1202: write the register at the current address.</summary>
    public void WriteData(byte data)
    {
        // YM3812 doesn't expose a busy signal, but it does indicate that
        // data writes should be no faster than every 84 clocks
        _fm.Intf.SetBusyEnd(84u * _fm.ClockPrescale);

        // write to FM
        _fm.Write(_address, data);
    }

    /// <summary>
    ///     ymfm_opl.cpp:1210-1222: a write to port <paramref name="offset" />: 0 the address, 1 the data.
    /// </summary>
    public void Write(uint offset, byte data)
    {
        if ((offset & 1) == 0)
        {
            // address port
            WriteAddress(data);
        }
        else
        {
            // data port
            WriteData(data);
        }
    }

    /// <summary>
    ///     ymfm_opl.cpp:1229-1243: generate <paramref name="output" />'s length of samples, one output each: clock the
    ///     chip, sum the channels with a right shift of 1 and a clip at 32,767 ("mixing details for YM3812 need
    ///     verification", ymfm says), then round-trip the YM3014 DAC's 3-bit exponent and 10-bit mantissa.
    /// </summary>
    public void Generate(Span<short> output)
    {
        for (var samp = 0; samp < output.Length; samp++)
        {
            // clock the system
            _fm.Clock(OplRegisters.AllChannels);

            // update the FM content; mixing details for YM3812 need verification
            var sample = default(YmfmOutput);
            _fm.Output(ref sample, 1, 32767, OplRegisters.AllChannels);

            // YM3812 uses an external DAC (YM3014) with mantissa/exponent format
            // convert to 10.3 floating point value and back to simulate truncation
            sample.RoundtripFp();
            output[samp] = (short)sample.Data;
        }
    }

    /// <summary>The engine (for tests; not in ymfm's ym3812).</summary>
    public FmEngine DebugEngine()
    {
        return _fm;
    }
}
