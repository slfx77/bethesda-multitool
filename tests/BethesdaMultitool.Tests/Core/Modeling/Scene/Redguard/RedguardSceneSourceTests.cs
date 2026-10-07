using System.Buffers.Binary;
using System.Numerics;
using System.Security.Cryptography;
using BethesdaMultitool.Core.Formats.Redguard;
using BethesdaMultitool.Core.Modeling.Scene.Redguard;
using Slfx77.Multitool.Core.Models;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.Scene.Redguard;

/// <summary>Bounded source reading, source identity, exact bindings and independently worked placement controls.</summary>
public sealed class RedguardSceneSourceTests
{
    /// <summary>Raw bytes, unknown/native payloads and source offsets survive without a typed-content claim.</summary>
    [Fact]
    public void RetainsOriginalChunksAndFields()
    {
        var bytes = RedguardSceneTestData.Rgm(("MPOB", RedguardSceneTestData.Object()),
            ("MPSO", RedguardSceneTestData.Static()), ("MPSF", RedguardSceneTestData.Flat()),
            ("RAGR", new byte[] { 9, 8, 7 }), ("ZZZZ", new byte[] { 6, 5 }));
        using var stream = new MemoryStream(bytes);
        var source = RedguardSceneSource.Read(stream, "any.extension", CancellationToken.None);
        Assert.True(stream.CanRead);
        Assert.Equal(bytes, source.Bytes.ToArray());
        Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(bytes)), source.Sha256);
        Assert.Equal(new[] { "RAHD", "MPOB", "MPSO", "MPSF", "RAGR", "ZZZZ" }, source.Chunks.Select(static c => c.Tag));
        Assert.Equal(3, source.PlacementCount);
        Assert.Equal(new[] { "WALL", "DOOR" }, source.MeshNames);
        var item = Assert.Single(source.Objects);
        Assert.Equal(new RedguardRgmVector(257, -513, 769), item.Position);
        Assert.Equal(new RedguardRgmVector(256, 640, 128), item.Rotation);
        var flat = Assert.Single(source.Flats);
        Assert.Equal(352, flat.TextureArchive);
        Assert.Equal(17, flat.TextureRecord);
        // World (500, -10, 700) x 256 under Q = diag(1, -1, -1); the staged version-1 frame gave (128000, 2560, 179200).
        Assert.Equal(new Vector3(128000, 2560, -179200), RedguardSceneUnits.WorldPosition(flat.Position));
        var native = source.Chunks[4];
        Assert.Equal(new byte[] { 9, 8, 7 }, source.Bytes.Slice(native.Offset, native.Length).ToArray());
        bytes[0] = 0;
        Assert.Equal((byte)'R', source.Bytes.Span[0]);
    }

    /// <summary>Source order and identity survive repeated requests, while nonmesh rows never become drawable placements.</summary>
    [Fact]
    public void DeduplicatesRequestsWithoutDroppingSourceRows()
    {
        using var stream = new MemoryStream(RedguardSceneTestData.Rgm(
            ("MPSO", RedguardSceneTestData.Static("door")), ("MPOB", RedguardSceneTestData.Object())));
        var source = RedguardSceneSource.Read(stream, "map.rgm", CancellationToken.None);
        Assert.Equal("door", Assert.Single(source.MeshNames));
        Assert.Equal(2, source.PlacementCount);
        using var nonmesh = new MemoryStream(RedguardSceneTestData.Rgm(("MPOB", RedguardSceneTestData.Object(hasMesh: false))));
        var retained = RedguardSceneSource.Read(nonmesh, "map.rgm", CancellationToken.None);
        Assert.Single(retained.Objects);
        Assert.Empty(retained.MeshNames);
        Assert.Equal(0, retained.PlacementCount);
    }

    /// <summary>
    ///     The literal RG.EXE-derived world result rejects old pitch/roll signs and noncommuting order changes: the MPOB at
    ///     stored (257, -513, 769) with angles (256, 640, 128) maps the native point (25600, 5120, 768), the document point
    ///     Q n = (25600, -5120, -768), to Q (Ry(-b) Rx(-a) Rz(-c) n + 256 (pos &gt;&gt; 8)) = (-13356.30, 3807.45, -22850.37),
    ///     where 256 (pos &gt;&gt; 8) = (256, -768, 768) is where RG.EXE draws the object (its translation under Q is (256, 768,
    ///     -768)). Wrong readings: the raw position gives (-13355.30, 3552.45, -22851.37) and translation (257, 513, -769);
    ///     the staged version-1 frame diag(1, -1, 1) gives z = +22851.37, the engine's mirror image.
    /// </summary>
    [Fact]
    public void MultiAxisPlacementAndNativeUnitsAreIndependent()
    {
        using var stream = new MemoryStream(RedguardSceneTestData.Rgm(("MPOB", RedguardSceneTestData.Object())));
        var row = Assert.Single(RedguardSceneSource.Read(stream, "map.rgm", CancellationToken.None).Objects);
        var actual = Vector3.Transform(new Vector3(25600, -5120, -768), RedguardSceneUnits.Object(row));
        Assert.InRange(actual.X, -13356.32f, -13356.28f);
        Assert.InRange(actual.Y, 3807.43f, 3807.48f);
        Assert.InRange(actual.Z, -22850.40f, -22850.34f);
        Assert.Equal(new Vector3(256, 768, -768), RedguardSceneUnits.Object(row).Translation);
        Assert.Equal(1.0 / 20480, RedguardSceneUnits.Units.MetersPerUnit);
        Assert.Equal(SceneValueProvenance.Assumed, RedguardSceneUnits.Units.Provenance);
    }

    /// <summary>
    ///     RG.EXE places an MPOB at 256 (pos &gt;&gt; 8) with an arithmetic shift per component: stored (-1, -256, -257)
    ///     is drawn at (-256, -256, -512), so its translation under Q is (-256, 256, 512); truncating toward zero would give
    ///     (0, -256, -256) natively and the raw position (-1, 256, 257).
    /// </summary>
    [Fact]
    public void ObjectPosition_IsTheEnginesArithmeticShift()
    {
        Assert.Equal(new Vector3(-256, 256, 512),
            RedguardSceneUnits.ObjectPosition(new RedguardRgmVector(-1, -256, -257)));
        Assert.Equal(new Vector3(12365824, 331520, -10846208),
            RedguardSceneUnits.ObjectPosition(new RedguardRgmVector(12365824, -331520, 10846208)));
    }

    /// <summary>Large signed angles exercise the 0x7ff mask; a half-turn or 360-unit interpretation changes the result.</summary>
    [Fact]
    public void SignedAnglesAreMaskedAndSourceValuesRemainRaw()
    {
        var payload = RedguardSceneTestData.Object();
        BinaryPrimitives.WriteInt32LittleEndian(payload.AsSpan(42), 0);
        BinaryPrimitives.WriteInt32LittleEndian(payload.AsSpan(46), -512);
        BinaryPrimitives.WriteInt32LittleEndian(payload.AsSpan(50), 2048);
        using var stream = new MemoryStream(RedguardSceneTestData.Rgm(("MPOB", payload)));
        var row = Assert.Single(RedguardSceneSource.Read(stream, "map.rgm", CancellationToken.None).Objects);
        Assert.Equal(-512, row.Rotation.Y);
        // Angles (0, -512, 2048) mask to (0, 1536, 0): Ry(-1536 units) is a quarter turn taking native (25600, 5120, 768)
        // to (768, 5120, -25600), which Q maps to (768, -5120, 25600); the document input is Q n = (25600, -5120, -768).
        var actual = Vector3.TransformNormal(new Vector3(25600, -5120, -768), RedguardSceneUnits.Object(row));
        Assert.InRange(actual.X, 767.99f, 768.01f);
        Assert.InRange(actual.Y, -5120.01f, -5119.99f);
        Assert.InRange(actual.Z, 25599.99f, 25600.01f);
    }

    /// <summary>The literal asymmetric rotated point rejects matrix transpose, world/native scaling and Y errors.</summary>
    [Fact]
    public void StaticMatrixUsesOriginalColumnOrderAndWorldTranslation()
    {
        using var stream = new MemoryStream(RedguardSceneTestData.Rgm(("MPSO", RedguardSceneTestData.Static())));
        var row = Assert.Single(RedguardSceneSource.Read(stream, "map.rgm", CancellationToken.None).Statics);
        Assert.Equal(268435456, row.Rotation[2]);
        Assert.Equal(-268435456, row.Rotation[6]);
        // world = M n + 256 P with M[r][c] = word 3r + c: native (25600, 5120, 768) -> (768 + 2560, 5120 + 5120,
        // -25600 + 7680) = (3328, 10240, -17920), under Q (3328, -10240, 17920); the document input is Q n. The transposed
        // matrix would give (1792, -10240, -33280) and the staged version-1 frame (3328, -10240, -17920).
        Assert.Equal(new Vector3(3328, -10240, 17920),
            Vector3.Transform(new Vector3(25600, -5120, -768), RedguardSceneUnits.Static(row)));
    }

    /// <summary>Equal record counts cannot hide changed flat resource identity.</summary>
    [Fact]
    public void SameCountTextureMutationChangesTheBinding()
    {
        var payload = RedguardSceneTestData.Flat();
        BinaryPrimitives.WriteUInt16LittleEndian(payload.AsSpan(24), (17 << 7) | 96);
        using var stream = new MemoryStream(RedguardSceneTestData.Rgm(("MPSF", payload)));
        var flat = Assert.Single(RedguardSceneSource.Read(stream, "map.rgm", CancellationToken.None).Flats);
        Assert.Equal(17, flat.TextureArchive);
        Assert.Equal(96, flat.TextureRecord);
        Assert.NotEqual(352, flat.TextureArchive);
    }

    /// <summary>A duplicate interpreted chunk is an ambiguity, while duplicate opaque chunks remain distinct source spans.</summary>
    [Fact]
    public void RefusesInterpretedDuplicatesButRetainsOpaqueDuplicates()
    {
        using var duplicate = new MemoryStream(RedguardSceneTestData.Rgm(("MPOB", []), ("MPOB", [])));
        Assert.Throws<InvalidDataException>(() => RedguardSceneSource.Read(duplicate, "map.rgm", CancellationToken.None));
        using var opaque = new MemoryStream(RedguardSceneTestData.Rgm(("ZZZZ", [1]), ("ZZZZ", [2])));
        Assert.Equal(3, RedguardSceneSource.Read(opaque, "map.rgm", CancellationToken.None).Chunks.Count);
    }

    /// <summary>Framing and count mutations must fail even with an RGM filename and a valid opening tag.</summary>
    [Fact]
    public void RefusesBadTilingCountsAndMissingFooter()
    {
        var valid = RedguardSceneTestData.Rgm(("MPOB", RedguardSceneTestData.Object()));
        var count = valid.ToArray();
        BinaryPrimitives.WriteUInt32LittleEndian(count.AsSpan(24), uint.MaxValue);
        var length = valid.ToArray();
        BinaryPrimitives.WriteUInt32LittleEndian(length.AsSpan(20), 70);
        foreach (var bytes in new[] { count, length, valid[..^4], valid.Concat(new byte[] { 0 }).ToArray() })
        {
            using var stream = new MemoryStream(bytes);
            Assert.Throws<InvalidDataException>(() => RedguardSceneSource.Read(stream, "map.rgm", CancellationToken.None));
        }
    }

    /// <summary>A source ceiling or cancellation cannot close a caller-owned input.</summary>
    [Fact]
    public void CancellationAndOversizePreserveBorrowedSource()
    {
        using var stream = new MemoryStream(RedguardSceneTestData.Rgm());
        using var canceled = new CancellationTokenSource();
        canceled.Cancel();
        Assert.Throws<OperationCanceledException>(() => RedguardSceneSource.Read(stream, "map.rgm", canceled.Token));
        Assert.Equal(0, stream.Position);
        Assert.True(stream.CanRead);
        using var oversized = new MemoryStream(new byte[RedguardSceneSource.MaximumSourceBytes + 1]);
        Assert.Throws<InvalidDataException>(() => RedguardSceneSource.Read(oversized, "map.rgm", CancellationToken.None));
        Assert.Equal(0, oversized.Position);
        Assert.True(oversized.CanRead);
    }

    /// <summary>Placement and chunk limits are distinct from the source byte ceiling.</summary>
    [Fact]
    public void RefusesPlacementAndChunkDirectoryOverflows()
    {
        var row = RedguardSceneTestData.Static().AsSpan(4).ToArray();
        var payload = new byte[4 + 4097 * 66];
        BinaryPrimitives.WriteUInt32LittleEndian(payload, 4097);
        for (var i = 0; i < 4097; i++)
        {
            row.CopyTo(payload, 4 + 66 * i);
        }

        using var placements = new MemoryStream(RedguardSceneTestData.Rgm(("MPSO", payload)));
        Assert.Throws<InvalidDataException>(() => RedguardSceneSource.Read(placements, "map.rgm", CancellationToken.None));
        var chunks = Enumerable.Range(0, 256).Select(static _ => ("ZZZZ", Array.Empty<byte>())).ToArray();
        using var directory = new MemoryStream(RedguardSceneTestData.Rgm(chunks));
        Assert.Throws<InvalidDataException>(() => RedguardSceneSource.Read(directory, "map.rgm", CancellationToken.None));
    }

    /// <summary>Unknown-length sources cannot pass an extra byte or cancellation across the bounded copy boundary.</summary>
    [Fact]
    public void NonseekableReadCeilingAndMidReadCancellationAreEnforced()
    {
        using var exact = new RedguardSceneReadGuardStream([1, 2, 3, 4], -1, -1, seekable: false);
        Assert.Equal(new byte[] { 1, 2, 3, 4 }, RedguardSceneBytes.Read(exact, 4, CancellationToken.None));
        using var extra = new RedguardSceneReadGuardStream([1, 2, 3, 4, 5], -1, -1, seekable: false);
        Assert.Throws<InvalidDataException>(() => RedguardSceneBytes.Read(extra, 4, CancellationToken.None));
        Assert.True(extra.CanRead);
        using var cancellation = new CancellationTokenSource();
        using var canceled = new RedguardSceneReadGuardStream(RedguardSceneTestData.Rgm(), -1, -1, cancellation, false);
        Assert.Throws<OperationCanceledException>(() => RedguardSceneSource.Read(canceled, "map.rgm", cancellation.Token));
        Assert.True(canceled.CanRead);
    }
}
