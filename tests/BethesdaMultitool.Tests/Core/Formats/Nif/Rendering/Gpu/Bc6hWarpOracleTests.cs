// SPDX-License-Identifier: 0BSD

using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Gpu;

/// <summary>Qualifies only the seven declared BC6H mode-11 blocks through actual WARP typed texel loads.</summary>
[Trait("Category", GpuTestGuard.Category)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class Bc6hWarpOracleTests
{
    /// <summary>Native decompression preserves every expected Float32 bit, including HDR, negatives and subnormals.</summary>
    /// <param name="index">One independently packed source block.</param>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    public void TypedLoadPreservesSourceValuesBitForBit(int index)
    {
        GpuTestGuard.SkipUnlessEnabled();
        var vector = Bc6hMode11Vectors.Get(index);
        var bytes = Convert.FromHexString(vector.BlockHex);
        var expected = Bc6hMode11Vectors.ExpectedBits(vector);
        var actual = Capture(vector.Name, bytes, vector.Signed, Bc6hProbeControl.None, expected);
        Assert.Equal(expected, actual);
    }

    /// <summary>
    ///     An interpolated -1 must finish as +0 (Float32 0x00000000), not -0 (0x80000000). The Microsoft BC6H page scales
    ///     before taking the sign; the Khronos BPTC text sets the sign bit from the unscaled value. Fixture 6's red
    ///     channel is the only channel in this oracle where those two published readings differ.
    /// </summary>
    [Fact]
    public void SignedFinishTakesTheSignAfterScaling()
    {
        GpuTestGuard.SkipUnlessEnabled();
        var vector = Bc6hMode11Vectors.Get(6);
        var expected = Bc6hMode11Vectors.ExpectedBits(vector);
        var actual = Capture(vector.Name, Convert.FromHexString(vector.BlockHex), vector.Signed,
            Bc6hProbeControl.None, expected);
        Assert.Equal(new uint[16], Enumerable.Range(0, 16).Select(texel => actual[texel * 4]).ToArray());
        Assert.Equal(expected, actual);
    }

    /// <summary>Two unequal blocks must land in the correct horizontal positions and preserve row-major readback.</summary>
    /// <param name="signed">The signed and unsigned paired fixtures exercise independent native SRVs.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AdjacentBlocksPreservePlacement(bool signed)
    {
        GpuTestGuard.SkipUnlessEnabled();
        var first = Bc6hMode11Vectors.Get(signed ? 2 : 0);
        var second = Bc6hMode11Vectors.Get(signed ? 5 : 4);
        var bytes = Convert.FromHexString(first.BlockHex + second.BlockHex);
        var expected = Bc6hMode11Vectors.JoinExpected(first, second);
        Assert.Equal(expected, Capture(first.Name + "+" + second.Name, bytes, signed, Bc6hProbeControl.None, expected));
        var swapped = Convert.FromHexString(second.BlockHex + first.BlockHex);
        Assert.NotEqual(expected, Capture("control-swapped-blocks-" + (signed ? "sf" : "uf"), swapped, signed,
            Bc6hProbeControl.None, expected));
    }

    /// <summary>Wrong signed interpretation and every lossy native mutation fail only after their pristine case passes.</summary>
    [Fact]
    public void ShaderAndFormatControlsDetectLossAfterPristineSuccess()
    {
        GpuTestGuard.SkipUnlessEnabled();
        var vector = Bc6hMode11Vectors.Get(5);
        var source = Convert.FromHexString(vector.BlockHex);
        var expected = Bc6hMode11Vectors.ExpectedBits(vector);
        Assert.Equal(expected, Capture("controls-pristine-sf-ramp", source, true, Bc6hProbeControl.None, expected));
        foreach (var control in new[] { Bc6hProbeControl.Clamp, Bc6hProbeControl.SwapRedBlue,
                     Bc6hProbeControl.FlipRows, Bc6hProbeControl.ZeroRgb, Bc6hProbeControl.ZeroAlpha })
        {
            Assert.NotEqual(expected, Capture("control-" + control, source, true, control, expected));
        }

        Assert.NotEqual(expected, Capture("control-wrong-uf16-view", source, false, Bc6hProbeControl.None, expected));
        var changed = source.ToArray();
        changed[0] ^= 0x20; // One R0 bit changes; mode, resource size and index stream stay identical.
        Assert.NotEqual(expected, Capture("control-endpoint-bit", changed, true, Bc6hProbeControl.None, expected));
    }

    /// <summary>Records exact input, shader and observed bit identities; receipt fields never define expected values.</summary>
    /// <param name="name">Observation identity for the receipt row.</param>
    /// <param name="bytes">One or two complete blocks.</param>
    /// <param name="signed">Whether the SF16 view is created.</param>
    /// <param name="control">The declared mutation, or None.</param>
    /// <param name="expected">The independently expected bits, recorded beside the observation only.</param>
    /// <returns>The observed Float32 bit patterns.</returns>
    private static uint[] Capture(string name, byte[] bytes, bool signed, Bc6hProbeControl control, uint[] expected)
    {
        TestContext.Current.CancellationToken.ThrowIfCancellationRequested();
        var probe = new Bc6hWarpProbe(bytes, signed, control);
        uint[] actual;
        try
        {
            actual = probe.Capture();
            TestContext.Current.TestOutputHelper?.WriteLine(JsonSerializer.Serialize(new
            {
                schema = "bmt.bc6h-warp-observation/2",
                name,
                signed,
                control = control.ToString(),
                mode = 11,
                nativeFormat = signed ? "BC6H_SF16" : "BC6H_UF16",
                probe.DeviceName,
                os = Environment.OSVersion.VersionString,
                framework = RuntimeInformation.FrameworkDescription,
                formatAssembly = typeof(Vortice.DXGI.Format).Assembly.FullName,
                direct3D12Assembly = typeof(Vortice.Direct3D12.ID3D12Device).Assembly.FullName,
                blockHex = Convert.ToHexString(bytes),
                blockSha256 = Convert.ToHexString(SHA256.HashData(bytes)),
                shaderSha256 = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(probe.ShaderSource))),
                actualFloat32Bits = actual,
                expectedFloat32Bits = expected,
                actualSha256 = Convert.ToHexString(SHA256.HashData(MemoryMarshal.AsBytes(actual.AsSpan()))),
                matches = actual.SequenceEqual(expected),
                allBc6hModesQualified = false
            }));
        }
        catch (Exception failure)
        {
            probe.DisposeAfterFailure(failure);
            throw;
        }

        probe.Dispose();
        return actual;
    }
}
