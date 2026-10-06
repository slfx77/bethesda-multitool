using System.Buffers.Binary;
using System.Runtime.InteropServices;
using BethesdaMultitool.Core.Formats.Nif.Decoding;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Animation;
using BethesdaMultitool.Core.Modeling.Nif;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Animation;

/// <summary>Literal source-layout controls; no production encoder supplies the expected words or extents.</summary>
public sealed class NifLegacyMorphViewsTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void LegacyController_PreservesAbsentWeightsAndIndependentTail(bool bigEndian)
    {
        var bytes = Controller(bigEndian);
        var original = (byte[])bytes.Clone();
        Assert.True(NifGeomMorpherReader.TryReadControllerView(bytes, Info(bigEndian), Block(bytes, "NiGeomMorpherController"),
            out var view, TestContext.Current.CancellationToken));
        Assert.True(view.ConsumedExactly);
        Assert.Equal(new[] { -1, 23 }, view.Items.Select(static item => item.InterpolatorRef));
        Assert.All(view.Items, static item => Assert.Null(item.WeightBits));
        Assert.Equal(new uint[] { 0, 0xDEADBEEF, 0x80000000 }, view.LegacyUnknownWords);
        Assert.Equal((ushort)12, view.Header.Flags);
        Assert.Equal(0x3F800000u, view.Header.FrequencyBits);
        Assert.Equal(0x80000000u, view.Header.PhaseBits);
        Assert.Equal(7, view.Header.TargetRef);
        Assert.Equal(9, view.DataRef);
        Assert.Equal(original, bytes);
        Assert.False(NifGeometryMorphReader.TryRead(bytes, Info(bigEndian), Block(bytes, "NiGeomMorpherController"), out _));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ModernController_KeepsEveryStoredWordAndNoLegacyTail(bool bigEndian)
    {
        var bytes = Controller(bigEndian, modern: true);
        Assert.True(NifGeomMorpherReader.TryReadControllerView(bytes, Info(bigEndian, modern: true),
            Block(bytes, "NiGeomMorpherController"), out var view));
        Assert.True(view.ConsumedExactly);
        Assert.Null(view.LegacyUnknownWords);
        Assert.Equal(new uint?[] { 0x80000000, 0xFF7FFFFF }, view.Items.Select(static item => item.WeightBits));
    }

    [Theory]
    [InlineData(0x14000005u, 11u, 11u)]
    [InlineData(0x14000004u, 10u, 11u)]
    [InlineData(0x14000004u, 12u, 11u)]
    [InlineData(0x14000004u, 11u, 9u)]
    [InlineData(0x14000004u, 11u, 10u)]
    [InlineData(0x14000004u, 11u, 12u)]
    public void NeighbouringLayouts_AreNotGuessed(uint version, uint user, uint bs)
    {
        var info = new NifInfo { BinaryVersion = version, UserVersion = user, BsVersion = bs };
        var controller = Controller(false);
        var frames = Frames(false);
        Assert.False(NifGeomMorpherReader.TryReadControllerView(controller, info, Block(controller, "NiGeomMorpherController"), out _));
        Assert.False(NifGeomMorpherReader.TryReadMorphDataView(frames, info, Block(frames, "NiMorphData"), out _));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(25)]
    [InlineData(26)]
    [InlineData(28)]
    [InlineData(32)]
    [InlineData(33)]
    [InlineData(36)]
    [InlineData(37)]
    [InlineData(44)]
    [InlineData(45)]
    [InlineData(48)]
    [InlineData(52)]
    [InlineData(60)]
    public void TruncatedController_DoesNotPublish(int length)
    {
        var bytes = Controller(false)[..length];
        Assert.False(NifGeomMorpherReader.TryReadControllerView(bytes, Info(false), Block(bytes, "NiGeomMorpherController"), out var view));
        Assert.Null(view);
    }

    [Theory]
    [InlineData(33)]
    [InlineData(45)]
    public void OverCapCounts_AreRejectedBeforeArrayPublication(int offset)
    {
        var bytes = Controller(false);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(offset), 65537);
        Assert.False(NifGeomMorpherReader.TryReadControllerView(bytes, Info(false), Block(bytes, "NiGeomMorpherController"), out var view));
        Assert.Null(view);
    }

    [Fact]
    public void TrailingControllerBytes_CannotMasqueradeAsExactConsumption()
    {
        byte[] bytes = [.. Controller(false), 0xAB];
        Assert.True(NifGeomMorpherReader.TryReadControllerView(bytes, Info(false), Block(bytes, "NiGeomMorpherController"), out var view));
        Assert.False(view.ConsumedExactly);
    }

    [Fact]
    public void EmptyLegacyTail_IsPresentRatherThanModernAbsence()
    {
        var bytes = Controller(false)[..49];
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(45), 0);
        Assert.True(NifGeomMorpherReader.TryReadControllerView(bytes, Info(false), Block(bytes, "NiGeomMorpherController"), out var view));
        Assert.True(view.ConsumedExactly);
        Assert.NotNull(view.LegacyUnknownWords);
        Assert.Empty(view.LegacyUnknownWords);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void InlineNames_KeepEmptyNulHighBytesAndBorrowOriginalMemory(bool bigEndian)
    {
        var bytes = Frames(bigEndian);
        var original = (byte[])bytes.Clone();
        Assert.True(NifGeomMorpherReader.TryReadMorphDataView(bytes, Info(bigEndian), Block(bytes, "NiMorphData"), out var view));
        Assert.True(view.ConsumedExactly);
        Assert.Equal(3u, view.NumMorphs);
        Assert.Equal(1u, view.NumVertices);
        Assert.All(view.FrameNames, static name => Assert.Null(name.HeaderIndex));
        Assert.Empty(view.FrameNames[0].InlineBytes!.Value.ToArray());
        Assert.Equal(new byte[] { 0x41, 0, 0xE9 }, view.FrameNames[1].InlineBytes!.Value.ToArray());
        Assert.Equal(new byte[] { 0x41, 0, 0xE9 }, view.FrameNames[2].InlineBytes!.Value.ToArray());
        Assert.True(MemoryMarshal.TryGetArray(view.FrameNames[1].InlineBytes!.Value, out var segment));
        Assert.Same(bytes, segment.Array);
        var strings = new NifHeaderStringTable(0, 3, [[0x41, 0, 0x3F]]);
        Assert.Equal(0, NifModelAnimationMorphs.FrameIndex(view, strings, []));
        Assert.Equal(1, NifModelAnimationMorphs.FrameIndex(view, strings, [0x41, 0, 0xE9]));
        Assert.Equal(-1, NifModelAnimationMorphs.FrameIndex(view, strings, [0x41, 0, 0x3F]));
        Assert.Equal(original, bytes);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(4)]
    [InlineData(9)]
    public void ImpossibleMorphCountsOrNameExtent_AreRefused(int offset)
    {
        var bytes = Frames(false);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(offset), uint.MaxValue);
        Assert.False(NifGeomMorpherReader.TryReadMorphDataView(bytes, Info(false), Block(bytes, "NiMorphData"), out var view));
        Assert.Null(view);
    }

    [Fact]
    public void MorphData_TruncationAndTrailingBytesAreDistinct()
    {
        var bytes = Frames(false);
        foreach (var length in new[] { 0, 8, 12, 24, bytes.Length - 1 })
            Assert.False(NifGeomMorpherReader.TryReadMorphDataView(bytes[..length], Info(false),
                new BlockInfo { TypeName = "NiMorphData", Size = length }, out _));
        byte[] trailing = [.. bytes, 0];
        Assert.True(NifGeomMorpherReader.TryReadMorphDataView(trailing, Info(false), Block(trailing, "NiMorphData"), out var view));
        Assert.False(view.ConsumedExactly);
    }

    [Fact]
    public void IndexedNames_DoNotBecomeInlineOrInventMissingNames()
    {
        var bytes = new byte[17];
        BinaryPrimitives.WriteUInt32LittleEndian(bytes, 2);
        bytes[8] = 1;
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(9), -1);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(13), 0);
        Assert.True(NifGeomMorpherReader.TryReadMorphDataView(bytes, Info(false, modern: true), Block(bytes, "NiMorphData"), out var view));
        Assert.All(view.FrameNames, static name => Assert.Null(name.InlineBytes));
        Assert.Equal(new int?[] { -1, 0 }, view.FrameNames.Select(static name => name.HeaderIndex));
        var strings = new NifHeaderStringTable(0, 0, [[]]);
        Assert.Equal(1, NifModelAnimationMorphs.FrameIndex(view, strings, []));
    }

    [Fact]
    public void Cancellation_PreventsBothViewsAndNameLookup()
    {
        var token = new CancellationToken(canceled: true);
        var controller = Controller(false);
        var frames = Frames(false);
        Assert.Throws<OperationCanceledException>(() => NifGeomMorpherReader.TryReadControllerView(controller, Info(false), Block(controller, "NiGeomMorpherController"), out _, token));
        Assert.Throws<OperationCanceledException>(() => NifGeomMorpherReader.TryReadMorphDataView(frames, Info(false), Block(frames, "NiMorphData"), out _, token));
        Assert.True(NifGeomMorpherReader.TryReadMorphDataView(frames, Info(false), Block(frames, "NiMorphData"), out var view));
        Assert.Throws<OperationCanceledException>(() => NifModelAnimationMorphs.FrameIndex(view, new NifHeaderStringTable(0, 0, []), [], token));
    }

    private static NifInfo Info(bool bigEndian, bool modern = false) => new()
    {
        BinaryVersion = modern ? 0x14020007u : 0x14000004u, UserVersion = 11, BsVersion = modern ? 34u : 11u,
        IsBigEndian = bigEndian
    };

    private static BlockInfo Block(byte[] bytes, string type) => new() { TypeName = type, Size = bytes.Length };

    private static byte[] Controller(bool bigEndian, bool modern = false)
    {
        var bytes = new byte[modern ? 53 : 61];
        Write(bytes, 0, uint.MaxValue, bigEndian);
        if (bigEndian) BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(4), 12);
        else BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(4), 12);
        Write(bytes, 6, 0x3F800000, bigEndian); Write(bytes, 10, 0x80000000, bigEndian);
        Write(bytes, 18, 0x40000000, bigEndian); Write(bytes, 22, 7, bigEndian);
        Write(bytes, 28, 9, bigEndian); Write(bytes, 33, 2, bigEndian);
        Write(bytes, 37, uint.MaxValue, bigEndian);
        if (modern)
        {
            Write(bytes, 41, 0x80000000, bigEndian); Write(bytes, 45, 23, bigEndian); Write(bytes, 49, 0xFF7FFFFF, bigEndian);
        }
        else
        {
            Write(bytes, 41, 23, bigEndian); Write(bytes, 45, 3, bigEndian);
            Write(bytes, 53, 0xDEADBEEF, bigEndian); Write(bytes, 57, 0x80000000, bigEndian);
        }
        return bytes;
    }

    private static byte[] Frames(bool bigEndian)
    {
        var bytes = new byte[63]; // prefix9 + (4+0+12) + twice(4+3+12).
        Write(bytes, 0, 3, bigEndian); Write(bytes, 4, 1, bigEndian); bytes[8] = 1;
        Write(bytes, 25, 3, bigEndian); bytes[29] = 0x41; bytes[30] = 0; bytes[31] = 0xE9;
        Write(bytes, 44, 3, bigEndian); bytes[48] = 0x41; bytes[49] = 0; bytes[50] = 0xE9;
        return bytes;
    }

    private static void Write(byte[] bytes, int offset, uint word, bool bigEndian)
    {
        if (bigEndian) BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(offset), word);
        else BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(offset), word);
    }
}
