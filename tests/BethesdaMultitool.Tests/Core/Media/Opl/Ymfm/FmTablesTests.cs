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

using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using BethesdaMultitool.Core.Media.Opl.Ymfm;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Media.Opl.Ymfm;

/// <summary>
///     <see cref="FmTables" /> holds ymfm's literal tables (ymfm_fm.ipp at 81aec25): each pinned by the SHA-256 of its
///     decimal values joined with commas, hashes computed from the raw source at the commit by the S4 prototype
///     (TestOutput/music-fm-prototype-20261022/python/test_ym3812.py:51-67; rechecked by this package,
///     receipts/out/test_ym3812.txt). The prototype generated the sin and power tables by formula; the port keeps the
///     literals, and the near misses show the pin rejects the nearest wrong formula (floor for round) and a single
///     altered entry.
/// </summary>
public sealed class FmTablesTests
{
    private const string SinSha256 = "6b40fef7a74d130f89dfcb6b5dc8e87bbf6a125faed7392560ec4a29121882db";
    private const string PowerSha256 = "88f019f4b87fc8547c1a54aa1305c29c368b6064395d6b72722f115b76a992fa";
    private const string IncrementSha256 = "8a0215e38a1b8b74af3c215c1f54c20292a93c3676d60596044a871f14dcc030";

    // ymfm_fm.ipp's sin_table[0..3] as ymfm writes them (0x859, 0x6c3, 0x607, 0x58b)
    private static readonly int[] FirstSinEntries = [0x859, 0x6C3, 0x607, 0x58B];

    [Fact]
    public void Tables_EqualYmfmsLiterals_AndTheNearMissesDiffer()
    {
        Assert.Equal(256, FmTables.SinTable.Length);
        Assert.Equal(256, FmTables.PowerTable.Length);
        Assert.Equal(64, FmTables.IncrementTable.Length);
        Assert.Equal(SinSha256, Sha(FmTables.SinTable.ToArray().Select(static v => (long)v)));
        Assert.Equal(PowerSha256, Sha(FmTables.PowerTable.ToArray().Select(static v => (long)v)));
        Assert.Equal(IncrementSha256, Sha(FmTables.IncrementTable.ToArray().Select(static v => (long)v)));

        // spot values ymfm writes: sin[0..3] 0x859, 0x6c3, 0x607, 0x58b; sin[248..255] 0; X(0x3fa) = 8168, X(0) = 4096
        Assert.Equal(FirstSinEntries, FmTables.SinTable[..4].ToArray().Select(static v => (int)v).ToArray());
        Assert.All(FmTables.SinTable[248..].ToArray(), static v => Assert.Equal((ushort)0, v));
        Assert.Equal(8168, FmTables.PowerTable[0]);
        Assert.Equal(4096, FmTables.PowerTable[255]);

        // near misses: the floor of the formulas the prototype rounded, and the increment table's last entry altered
        var floorSin = Enumerable.Range(0, 256)
            .Select(static i => (long)Math.Floor(-Math.Log2(Math.Sin((i + 0.5) * Math.PI / 512)) * 256));
        var floorPower = Enumerable.Range(0, 256)
            .Select(static i => ((long)Math.Floor((Math.Pow(2.0, (255 - i) / 256.0) - 1.0) * 1024.0) | 0x400) << 2);
        var alteredIncrement = FmTables.IncrementTable.ToArray().Select(static v => (long)v).ToArray();
        alteredIncrement[^1] = 0;
        Assert.NotEqual(SinSha256, Sha(floorSin));
        Assert.NotEqual(PowerSha256, Sha(floorPower));
        Assert.NotEqual(IncrementSha256, Sha(alteredIncrement));
    }

    [Fact]
    public void Lookups_ReadTheTablesAsYmfmDoes()
    {
        // abs_sin_attenuation mirrors the second quarter: input 0x1FF reads entry 0, 0x100 reads entry 0xFF
        Assert.Equal(0x859u, FmTables.AbsSinAttenuation(0x000));
        Assert.Equal(0x859u, FmTables.AbsSinAttenuation(0x1FF));
        Assert.Equal(0u, FmTables.AbsSinAttenuation(0x100));

        // attenuation_to_volume: power[input & 0xFF] >> (input >> 8); 0 is the peak 8,168, 0x859 is +25
        Assert.Equal(8168u, FmTables.AttenuationToVolume(0));
        Assert.Equal(25u, FmTables.AttenuationToVolume(0x859));
        Assert.Equal(8168u >> 3, FmTables.AttenuationToVolume(0x300));

        // attenuation_increment: nibble index of the rate's word (rate 53 = 0x42224222: index 1 is 2, index 3 is 4)
        Assert.Equal(2u, FmTables.AttenuationIncrement(53, 1));
        Assert.Equal(4u, FmTables.AttenuationIncrement(53, 3));
        Assert.Equal(0u, FmTables.AttenuationIncrement(0, 5));
    }

    private static string Sha(IEnumerable<long> values)
    {
        var text = string.Join(",", values.Select(static v => v.ToString(CultureInfo.InvariantCulture)));
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.ASCII.GetBytes(text)));
    }
}
