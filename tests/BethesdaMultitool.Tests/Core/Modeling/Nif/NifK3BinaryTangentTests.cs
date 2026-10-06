using System.Buffers.Binary;
using System.Numerics;
using BethesdaMultitool.Core.Modeling.Nif;
using Slfx77.Multitool.Core.Models;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.Nif;

/// <summary>Independent literal axis/handedness and retained-bit controls for the legacy tangent payload.</summary>
public sealed class NifK3BinaryTangentTests
{
    /// <summary>Storage order is all V then all U, with source magnitudes and both mirrored signs retained.</summary>
    [Fact]
    public void TwoStoredArraysKeepOrderMagnitudeAndMirroredHandedness()
    {
        var payload = Payload();
        var result = Read(payload);
        Assert.Null(result.Reason);
        Assert.Equal(new[] { 7 }, result.Blocks);
        var tangents = Assert.IsType<SceneTangents>(result.Tangents);
        Assert.Equal(new[] { new Vector4(2, 0, 0, -1), new Vector4(-3, 0, 0, 1), new Vector4(1, 1, 0, -1) },
            tangents.Values.ToArray());
        Assert.Equal(2, result.Attributes.Count);
        for (var vertex = 0; vertex < 3; vertex++)
        {
            Assert.Equal(payload.AsSpan(vertex * 12, 12).ToArray(), result.Attributes[0].GetTupleBytes(vertex).ToArray());
            Assert.Equal(payload.AsSpan(36 + vertex * 12, 12).ToArray(), result.Attributes[1].GetTupleBytes(vertex).ToArray());
        }

        Assert.Equal(1, result.Facts["handednessPositive"]!.GetValue<int>());
        Assert.Equal(2, result.Facts["handednessNegative"]!.GetValue<int>());
        Assert.Equal(0, result.Facts["handednessUndetermined"]!.GetValue<int>());
        payload[0] ^= 0xFF;
        Assert.NotEqual(payload[0], result.Attributes[0].GetTupleBytes(0)[0]);
    }

    /// <summary>Opposite finite vectors remain authored data, rather than being dropped by a determinant test.</summary>
    [Fact]
    public void CollinearSourceDirectionsRemainExact()
    {
        var payload = Payload();
        BinaryPrimitives.WriteSingleLittleEndian(payload.AsSpan(0), -2f);
        BinaryPrimitives.WriteSingleLittleEndian(payload.AsSpan(4), 0f);
        var result = Read(payload);
        Assert.Null(result.Reason);
        Assert.Equal(new Vector4(2, 0, 0, 1), result.Tangents!.Values[0]);
        Assert.Equal(-2f, BinaryPrimitives.ReadSingleLittleEndian(result.Attributes[0].GetTupleBytes(0)));
        Assert.Equal(1, result.Facts["handednessUndetermined"]!.GetValue<int>());
    }

    /// <summary>A nonfinite source payload retains its NaN payload bits and cannot produce a fabricated finite basis.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(36)]
    public void NonfiniteInEitherArrayIsRetainedWithoutTypedTangents(int offset)
    {
        var payload = Payload();
        BinaryPrimitives.WriteUInt32LittleEndian(payload.AsSpan(offset), 0x7FC01234);
        var result = Read(payload);
        Assert.Null(result.Tangents);
        Assert.Contains("nonfinite", result.Reason, StringComparison.Ordinal);
        Assert.Equal(0x7FC01234u,
            BinaryPrimitives.ReadUInt32LittleEndian(result.Attributes[offset == 0 ? 0 : 1].GetTupleBytes(0)));
    }

    /// <summary>One missing or surplus float breaks the vertex-domain proof even though every remaining float is valid.</summary>
    [Theory]
    [InlineData(-4)]
    [InlineData(4)]
    public void WrongPayloadExtentDoesNotInventAVertexDomain(int delta)
    {
        var payload = new byte[72 + delta];
        Payload().AsSpan(0, Math.Min(payload.Length, 72)).CopyTo(payload);
        var result = Read(payload);
        Assert.Null(result.Tangents);
        Assert.Empty(result.Attributes);
        Assert.Contains("24 bytes", result.Reason, StringComparison.Ordinal);
    }

    /// <summary>No authored normals means retained vectors without inferred handedness.</summary>
    [Fact]
    public void MissingNormalsRetainsArraysWithoutGuessingHandedness()
    {
        var result = NifModelBinaryTangentReader.ReadPayload(Payload(), Vertices(), false, 7,
            TestContext.Current.CancellationToken);
        Assert.Null(result.Tangents);
        Assert.Equal(2, result.Attributes.Count);
        Assert.Contains("no authored normals", result.Reason, StringComparison.Ordinal);
    }

    /// <summary>Cancellation wins before payload allocation and interpretation.</summary>
    [Fact]
    public void CanceledReadDoesNotInterpretPayload()
    {
        Assert.Throws<OperationCanceledException>(() =>
            NifModelBinaryTangentReader.ReadPayload(Payload(), Vertices(), true, 7, new CancellationToken(true)));
    }

    private static NifModelBinaryTangentResult Read(byte[] payload)
    {
        return NifModelBinaryTangentReader.ReadPayload(payload, Vertices(), true, 7,
            TestContext.Current.CancellationToken);
    }

    private static SceneVertex[] Vertices()
    {
        return Enumerable.Range(0, 3)
            .Select(_ => new SceneVertex(Vector3.Zero, Vector3.UnitZ, Vector4.One, Vector2.Zero)).ToArray();
    }

    private static byte[] Payload()
    {
        float[] values = [0, 4, 0, 0, 5, 0, -2, 2, 0, 2, 0, 0, -3, 0, 0, 1, 1, 0];
        var bytes = new byte[values.Length * 4];
        for (var i = 0; i < values.Length; i++)
        {
            BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(i * 4), values[i]);
        }

        return bytes;
    }
}
