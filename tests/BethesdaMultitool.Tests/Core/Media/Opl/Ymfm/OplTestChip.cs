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

namespace BethesdaMultitool.Tests.Core.Media.Opl.Ymfm;

/// <summary>
///     A <see cref="Ym3812" /> behind ymfm's default interface, reset, driven through its two ports as a host drives
///     it: the prototype's <c>Chip</c> (test_ym3812.py:77-93).
/// </summary>
internal sealed class OplTestChip
{
    /// <summary>The usual OPL2 crystal (Hz).</summary>
    public const uint Clock = 3_579_545;

    /// <summary>The true sample rate, clock / 72 (49,715.903 Hz; ymfm's integer sample_rate says 49,715).</summary>
    public const double SampleRate = Clock / 72.0;

    public OplTestChip()
    {
        Chip = new Ym3812();
        Chip.Reset();
    }

    public Ym3812 Chip { get; }

    public FmEngine Engine => Chip.DebugEngine();

    /// <summary>One register write: the address port, then the data port.</summary>
    public void Write(int register, int value)
    {
        Chip.Write(0, (byte)register);
        Chip.Write(1, (byte)value);
    }

    public short[] Generate(int samples)
    {
        var output = new short[samples];
        Chip.Generate(output);
        return output;
    }

    public FmOperator Operator(int index)
    {
        return Engine.DebugOperator(index);
    }

    /// <summary>
    ///     test_ym3812.py:96-111: channel 0 with modulator op 0 (offset 0x00) and carrier op 3 (offset 0x03); a
    ///     modulator attack rate of 0 keeps the modulator at 0x3FF, so only the carrier sounds.
    /// </summary>
    public void SineVoice(SineVoiceSetup? setup = null)
    {
        var s = setup ?? new SineVoiceSetup();
        Write(0x01, s.WaveformSelect ? 0x20 : 0x00);
        Write(0x20, 0x01);
        Write(0x23, (s.EnvelopeType << 5) | s.Multiple);
        Write(0x40, 0x3F);
        Write(0x43, s.TotalLevel);
        Write(0x60, s.ModulatorAttack << 4);
        Write(0x63, (s.CarrierAttack << 4) | s.CarrierDecay);
        Write(0x80, 0x00);
        Write(0x83, s.CarrierSustain << 4);
        Write(0xE3, s.Waveform);
        Write(0xC0, s.C0);
        Write(0xA0, s.FNumber & 0xFF);
        Write(0xB0, (s.Key ? 0x20 : 0) | (s.Block << 2) | (s.FNumber >> 8));
    }
}

/// <summary>The settings of <see cref="OplTestChip.SineVoice" /> (test_ym3812.py's sine_voice keywords).</summary>
internal sealed class SineVoiceSetup
{
    public int TotalLevel { get; init; }

    public int Multiple { get; init; } = 1;

    public int CarrierAttack { get; init; } = 15;

    public int CarrierDecay { get; init; }

    public int CarrierSustain { get; init; }

    public int EnvelopeType { get; init; } = 1;

    public int ModulatorAttack { get; init; }

    public int Waveform { get; init; }

    public int FNumber { get; init; } = 0x244;

    public int Block { get; init; } = 4;

    public int C0 { get; init; }

    public bool Key { get; init; } = true;

    public bool WaveformSelect { get; init; } = true;
}
