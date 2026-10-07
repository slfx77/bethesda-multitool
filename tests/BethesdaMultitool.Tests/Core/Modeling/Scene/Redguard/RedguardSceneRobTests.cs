using System.Buffers.Binary;
using BethesdaMultitool.Core.Modeling.Scene.Redguard;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.Scene.Redguard;

/// <summary>Selected-only ROB extraction, exact source identity and discriminating placeholder/tiling controls.</summary>
public sealed class RedguardSceneRobTests
{
    /// <summary>Only zero size chooses .3DC, including the measured 0x5a000200 type-word exception.</summary>
    [Fact]
    public void PlaceholderUsesSizeAndInlineWinsWithoutFallback()
    {
        var bytes = RedguardSceneTestData.Rob(("BEAMA001", 0x5a000200, []), ("CV_FISH", 512, [1, 2, 3]));
        using var stream = new MemoryStream(bytes);
        stream.Position = 7;
        var result = RedguardSceneRob.ReadSelected(stream, ["beama001", "CV_FISH", "ABSENT"], CancellationToken.None);
        Assert.Equal(2, result.Count);
        Assert.Equal("BEAMA001.3DC", result["beama001"].PlaceholderName);
        Assert.Equal((uint)0x5a000200, BinaryPrimitives.ReadUInt32LittleEndian(result["BEAMA001"].Header.Span[12..]));
        Assert.Null(result["CV_FISH"].PlaceholderName);
        Assert.Equal(new byte[] { 1, 2, 3 }, result["CV_FISH"].Payload.ToArray());
        Assert.False(result.ContainsKey("ABSENT"));
        Assert.Equal(7, stream.Position);
        Assert.True(stream.CanRead);
    }

    /// <summary>The same archive-local name in different maps never shares extracted data.</summary>
    [Fact]
    public void PerMapIdentityAndRepeatedRequestsRemainDistinct()
    {
        using var first = new MemoryStream(RedguardSceneTestData.Rob(("GR_COMP", 0, [11])));
        using var second = new MemoryStream(RedguardSceneTestData.Rob(("GR_COMP", 0, [22])));
        var a = RedguardSceneRob.ReadSelected(first, ["GR_COMP", "gr_comp"], CancellationToken.None);
        var b = RedguardSceneRob.ReadSelected(second, ["GR_COMP"], CancellationToken.None);
        Assert.Single(a);
        Assert.Equal((byte)11, a["GR_COMP"].Payload.Span[0]);
        Assert.Equal((byte)22, b["GR_COMP"].Payload.Span[0]);
    }

    /// <summary>Unselected payload is never read, even though every directory header and footer is validated.</summary>
    [Fact]
    public void DoesNotReadUnplacedMeshPayloads()
    {
        var bytes = RedguardSceneTestData.Rob(("UNUSED", 0, [9, 8, 7]), ("WANTED", 0, [1, 2]));
        using var stream = new RedguardSceneReadGuardStream(bytes, 100, 103);
        var result = RedguardSceneRob.ReadSelected(stream, ["WANTED"], CancellationToken.None);
        Assert.Equal(new byte[] { 1, 2 }, Assert.Single(result).Value.Payload.ToArray());
    }

    /// <summary>A malformed final terminator fails before even an earlier valid selected payload can be read.</summary>
    [Fact]
    public void ValidatesWholeDirectoryBeforePayloadRead()
    {
        var bytes = RedguardSceneTestData.Rob(("WANTED", 0, [9, 8, 7]));
        bytes[^1] = 0;
        using var stream = new RedguardSceneReadGuardStream(bytes, 100, 103);
        Assert.Throws<InvalidDataException>(() => RedguardSceneRob.ReadSelected(stream, ["WANTED"], CancellationToken.None));
        Assert.True(stream.CanRead);
        Assert.Equal(0, stream.Position);
    }

    /// <summary>Ambiguous names and a same-length wrong forward pointer cannot silently select a segment.</summary>
    [Fact]
    public void RefusesDuplicateNamesAndWrongForwardPointers()
    {
        using var duplicate = new MemoryStream(RedguardSceneTestData.Rob(("SAME", 0, [1]), ("same", 0, [2])));
        Assert.Throws<InvalidDataException>(() => RedguardSceneRob.ReadSelected(duplicate, ["SAME"], CancellationToken.None));
        var bytes = RedguardSceneTestData.Rob(("WANTED", 0, [9]));
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(20), 80);
        using var pointer = new MemoryStream(bytes);
        Assert.Throws<InvalidDataException>(() => RedguardSceneRob.ReadSelected(pointer, ["WANTED"], CancellationToken.None));
    }

    /// <summary>An oversized selected payload is refused before allocation or payload I/O.</summary>
    [Fact]
    public void SelectedMeshCeilingPrecedesPayloadRead()
    {
        var bytes = RedguardSceneTestData.Rob(("WANTED", 0, new byte[RedguardSceneRob.MaximumMeshBytes + 1]));
        using var stream = new RedguardSceneReadGuardStream(bytes, 100, bytes.Length - 4);
        Assert.Throws<InvalidDataException>(() => RedguardSceneRob.ReadSelected(stream, ["WANTED"], CancellationToken.None));
    }

    /// <summary>Cancellation raised by a partial stream read is observed before further scanning or extraction.</summary>
    [Fact]
    public void MidReadCancellationRestoresPositionAndKeepsOwnership()
    {
        using var cancellation = new CancellationTokenSource();
        using var stream = new RedguardSceneReadGuardStream(RedguardSceneTestData.Rob(("WANTED", 0, [1])),
            -1, -1, cancellation);
        stream.Position = 3;
        Assert.Throws<OperationCanceledException>(() => RedguardSceneRob.ReadSelected(stream, ["WANTED"], cancellation.Token));
        Assert.Equal(3, stream.Position);
        Assert.True(stream.CanRead);
    }

    /// <summary>Segment names are not filesystem paths, and a traversal-shaped request performs no read.</summary>
    [Fact]
    public void UnsafeRequestDoesNotOpenAnotherArchiveOrFile()
    {
        using var stream = new MemoryStream(RedguardSceneTestData.Rob(("WANTED", 0, [1])));
        Assert.Throws<InvalidDataException>(() => RedguardSceneRob.ReadSelected(stream, ["../OTHER"], CancellationToken.None));
        Assert.Equal(0, stream.Position);
    }

    /// <summary>
    ///     Many individually legal selected payloads cannot exceed the aggregate allocation bound: one payload more than
    ///     the aggregate holds at the per-mesh ceiling is refused before any payload is read.
    /// </summary>
    [Fact]
    public void AggregateCeilingPrecedesAnyPayloadRead()
    {
        var payload = new byte[RedguardSceneRob.MaximumMeshBytes];
        var count = (int)(RedguardSceneRob.MaximumSelectedBytes / RedguardSceneRob.MaximumMeshBytes) + 1;
        var entries = Enumerable.Range(0, count).Select(index => ("MESH" + index, 0u, payload)).ToArray();
        var bytes = RedguardSceneTestData.Rob(entries);
        using var stream = new RedguardSceneReadGuardStream(bytes, 100, 100 + payload.Length);
        var names = entries.Select(static item => item.Item1).ToArray();
        Assert.Throws<InvalidDataException>(() => RedguardSceneRob.ReadSelected(stream, names, CancellationToken.None));
        Assert.Equal(0, stream.Position);
    }
}
