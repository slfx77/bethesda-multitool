using System.Buffers.Binary;
using System.Security.Cryptography;
using BethesdaMultitool.CLI.Rendering.Npc;
using BethesdaMultitool.Core.Formats.Bsa;
using BethesdaMultitool.Core.Formats.Esm.Plugin.AssetPacking;
using BethesdaMultitool.Core.Formats.FaceGen.Egm;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.FaceGen;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Composition;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.FaceGen.Egm;

/// <summary>
///     The production EGM read path after P71 (<see cref="NpcMeshHelpers.LoadAndCacheEgm" /> over
///     <see cref="MeshArchiveSet" />, <see cref="EgmRenderSource" /> and <see cref="EgmReader" />): its cache, its
///     failure contract and its two consumers, over synthetic archives.
/// </summary>
public sealed class EgmRenderSourceTests
{
    private const string HeadEgm = @"meshes\characters\head\headhuman.egm";
    private const string HeadNif = @"meshes\characters\head\headhuman.nif";

    /// <summary>
    ///     An accepted file is read once per cache: the strict document keeps the source hash, the cache entry records the
    ///     archive and resolved path, a second request (in any letter case, as the cache has always been keyed) returns
    ///     the same document object. Rejects a loader that re-reads per request or drops the source locator.
    /// </summary>
    [Fact]
    public void AcceptedSourceIsReadOnceAndKeepsItsArchiveLocator()
    {
        using var directory = new TempDirectory();
        var bytes = EgmFixture.Create();
        var archive = WriteBsa(directory, (HeadEgm, bytes));
        using var archives = MeshArchiveSet.Open(archive, null);
        var cache = new NpcCompositionCaches().EgmFiles;

        var document = Assert.IsType<EgmDocument>(NpcMeshHelpers.LoadAndCacheEgm(HeadEgm, archives, cache));

        Assert.Equal(Convert.ToHexString(SHA256.HashData(bytes)), document.SourceHash);
        var entry = Assert.Single(cache);
        Assert.Equal(HeadEgm, entry.Key);
        Assert.Equal(EgmRenderSourceStatus.Loaded, entry.Value.Status);
        Assert.Equal(archive + "::" + HeadEgm, entry.Value.SourceLocator);
        Assert.Null(entry.Value.Failure);
        Assert.Same(document, NpcMeshHelpers.LoadAndCacheEgm(HeadEgm.ToUpperInvariant(), archives, cache));
        Assert.Single(cache);
    }

    /// <summary>
    ///     A path no archive supplies keeps the long-standing behavior: null (the part renders unmorphed), cached as
    ///     missing, and the same entry answers the next request. Rejects a loader that turns an absent optional EGM (most
    ///     hats have none) into a failure.
    /// </summary>
    [Fact]
    public void MissingSourceStaysUnmorphedAndIsCachedOnce()
    {
        using var directory = new TempDirectory();
        var archive = WriteBsa(directory, (HeadEgm, EgmFixture.Create()));
        using var archives = MeshArchiveSet.Open(archive, null);
        var cache = new NpcCompositionCaches().EgmFiles;
        const string hat = @"meshes\armor\headgear\none\hat.egm";

        Assert.Null(NpcMeshHelpers.LoadAndCacheEgm(hat, archives, cache));
        var first = cache[hat];
        Assert.Equal(EgmRenderSourceStatus.Missing, first.Status);
        Assert.Null(first.SourceLocator);
        Assert.Null(NpcMeshHelpers.LoadAndCacheEgm(hat, archives, cache));
        Assert.Same(first, cache[hat]);
    }

    /// <summary>
    ///     A file that resolves but fails strict validation throws on every request, naming the path and the archive,
    ///     and is cached as refused (it is not read again). The second column records what the retired parser did with
    ///     the same bytes: it accepted three of these malformed files and evaluated them, and returned null for the
    ///     fourth, which rendered the head unmorphed without a word. Rejects a loader that falls back to "missing".
    /// </summary>
    /// <param name="variant">The malformation applied to the valid fixture.</param>
    /// <param name="retiredParserAccepted">Whether the retired permissive parser returned a document.</param>
    [Theory]
    [InlineData("trailing-byte", true)]
    [InlineData("nan-scale", true)]
    [InlineData("zero-vertices", true)]
    [InlineData("truncated", false)]
    public void RefusedSourceFailsEveryRequestAndIsNeverTreatedAsMissing(string variant, bool retiredParserAccepted)
    {
        var bytes = Malformed(variant);
        Assert.Equal(retiredParserAccepted, LegacyEgmRenderOracle.Parse(bytes) is not null);
        using var directory = new TempDirectory();
        var archive = WriteBsa(directory, (HeadEgm, bytes));
        using var archives = MeshArchiveSet.Open(archive, null);
        var cache = new NpcCompositionCaches().EgmFiles;

        var first = Assert.Throws<InvalidDataException>(() => NpcMeshHelpers.LoadAndCacheEgm(HeadEgm, archives, cache));
        Assert.Contains(HeadEgm, first.Message, StringComparison.Ordinal);
        Assert.Contains(archive, first.Message, StringComparison.Ordinal);
        var entry = cache[HeadEgm];
        Assert.Equal(EgmRenderSourceStatus.Rejected, entry.Status);
        Assert.False(string.IsNullOrWhiteSpace(entry.Failure));
        Assert.Null(entry.Document);
        Assert.Throws<InvalidDataException>(() => NpcMeshHelpers.LoadAndCacheEgm(HeadEgm, archives, cache));
        Assert.Same(entry, cache[HeadEgm]);
    }

    /// <summary>
    ///     The PlayStation 3 build stores FREGM002 big-endian, every header word, scale and packed component swapped; the
    ///     production path loads it and decodes the little-endian fixture's values, and a big-endian file one byte short is
    ///     refused and reported like any other refusal, naming its length. Rejects a loader that still refuses the console
    ///     layout, and a reader that reports a truncated big-endian file through its oversized little-endian counts.
    /// </summary>
    [Fact]
    public void BigEndianSourceLoadsAndATruncatedOneIsReported()
    {
        using var directory = new TempDirectory();
        var little = EgmReader.Read(EgmFixture.Create(), TestContext.Current.CancellationToken);
        var archive = WriteBsa(directory, (HeadEgm, EgmFixture.CreateBigEndian()));
        using (var archives = MeshArchiveSet.Open(archive, null))
        {
            var source = EgmRenderSource.Read(HeadEgm, archives);
            Assert.Equal(EgmRenderSourceStatus.Loaded, source.Status);
            var document = Assert.IsType<EgmDocument>(source.RequireDocument());
            Assert.True(document.IsBigEndian);
            Assert.Equal(little.VertexCount, document.VertexCount);
            Assert.Equal(little.BasisKey, document.BasisKey);
            var expectedModes = little.SymmetricModes.Concat(little.AsymmetricModes).ToArray();
            var actualModes = document.SymmetricModes.Concat(document.AsymmetricModes).ToArray();
            Assert.Equal(expectedModes.Length, actualModes.Length);
            for (var index = 0; index < expectedModes.Length; index++)
            {
                Assert.Equal(BitConverter.SingleToUInt32Bits(expectedModes[index].Scale),
                    BitConverter.SingleToUInt32Bits(actualModes[index].Scale));
                Assert.Equal(expectedModes[index].PackedDeltas.ToArray(), actualModes[index].PackedDeltas.ToArray());
            }
        }

        var truncatedArchive = WriteBsa(directory, (HeadEgm, EgmFixture.CreateBigEndian()[..^1]), "truncated.bsa");
        using var truncatedArchives = MeshArchiveSet.Open(truncatedArchive, null);
        var truncated = EgmRenderSource.Read(HeadEgm, truncatedArchives);
        Assert.Equal(EgmRenderSourceStatus.Rejected, truncated.Status);
        Assert.Contains("exact encoded length is 166", truncated.Failure, StringComparison.Ordinal);
        Assert.Throws<InvalidDataException>(() => truncated.RequireDocument());
    }

    /// <summary>
    ///     The attached-part consumer: <see cref="NpcMeshHelpers.LoadAndApplyEgm" /> morphs only the largest submesh, with
    ///     the retired evaluator's exact bits (the base coordinate 16777216 makes the in-place rounding visible: each
    ///     +1 contribution rounds away separately, where summing first would give 16777218), leaves the smaller submesh
    ///     alone and recomputes the bounds. Rejects routing attached parts through the pre-skin accumulator.
    /// </summary>
    [Fact]
    public void AttachedPartMorphMatchesTheRetiredInPlaceBits()
    {
        using var directory = new TempDirectory();
        var bytes = EgmFixture.Create();
        var archive = WriteBsa(directory, (HeadEgm, bytes));
        using var archives = MeshArchiveSet.Open(archive, null);
        float[] basePositions = [16777216, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14];
        float[] smallPositions = [-1, -2, -3, -4, -5, -6];
        var model = new NifRenderableModel();
        var small = new RenderableSubmesh { Positions = (float[])smallPositions.Clone(), Triangles = [] };
        var large = new RenderableSubmesh { Positions = (float[])basePositions.Clone(), Triangles = [] };
        model.Submeshes.Add(small);
        model.Submeshes.Add(large);
        float[] symmetric = [1, 0];
        float[] asymmetric = [-0.5f];

        NpcMeshHelpers.LoadAndApplyEgm(HeadEgm, model, symmetric, asymmetric, archives,
            new NpcCompositionCaches().EgmFiles, false);

        var expected = (float[])basePositions.Clone();
        LegacyEgmRenderOracle.ApplyInPlace(expected,
            Assert.IsType<LegacyEgmRenderOracle.Document>(LegacyEgmRenderOracle.Parse(bytes)), symmetric, asymmetric, 5);
        Assert.Equal(Bits(expected), Bits(large.Positions));
        Assert.Equal(16777216f, large.Positions[0]);
        Assert.Equal(Bits(smallPositions), Bits(small.Positions));
        Assert.Equal(16777216f, model.MaxX);
        Assert.Equal(-4f, model.MinX);
    }

    /// <summary>
    ///     The base-head consumer: <see cref="NpcCompositionPlanner.CreatePlan" /> stores the strict document's pre-skin
    ///     displacements (literal values from <see cref="EgmFixture" />, equal to the retired evaluator's bits); a missing
    ///     head EGM leaves no displacement; a truncated one fails the plan, where the retired path returned null and the
    ///     head rendered unmorphed without a word. Rejects a planner that swallows the refusal.
    /// </summary>
    [Fact]
    public void HeadPlanCarriesStrictDisplacementsAndFailsOnARefusedEgm()
    {
        var bytes = EgmFixture.Create();
        float[] symmetric = [0.5f, 2];
        float[] asymmetric = [-0.25f];
        var appearance = new NpcAppearance
        {
            BaseHeadNifPath = HeadNif,
            FaceGenSymmetricCoeffs = symmetric,
            FaceGenAsymmetricCoeffs = asymmetric
        };
        var options = new NpcCompositionOptions
        {
            HeadOnly = true,
            IncludeEquipment = false,
            IncludeWeapon = false,
            ApplyEgm = true,
            ApplyEgt = false
        };
        using var textures = new NifTextureResolver();
        using var directory = new TempDirectory();

        var valid = WriteBsa(directory, (HeadEgm, bytes), "valid.bsa");
        using (var archives = MeshArchiveSet.Open(valid, null))
        {
            var head = NpcCompositionPlanner.CreatePlan(appearance, archives, textures, new NpcCompositionCaches(),
                options).Head;
            Assert.Equal(new float[] { 1, 0, 2, 0, 0.5f, 0, 0, 0, 1, 2, 2, -0.5f, -0.5f, 2.5f, -4 },
                head.HeadPreSkinMorphDeltas);
            var legacy = Assert.IsType<LegacyEgmRenderOracle.Document>(LegacyEgmRenderOracle.Parse(bytes));
            Assert.Equal(Bits(LegacyEgmRenderOracle.ComputeAccumulatedDeltas(legacy, symmetric, asymmetric, 5)),
                Bits(head.HeadPreSkinMorphDeltas));
        }

        var missing = WriteBsa(directory, (@"meshes\characters\head\other.egm", bytes), "missing.bsa");
        using (var archives = MeshArchiveSet.Open(missing, null))
        {
            Assert.Null(NpcCompositionPlanner.CreatePlan(appearance, archives, textures, new NpcCompositionCaches(),
                options).Head.HeadPreSkinMorphDeltas);
        }

        var truncated = bytes[..^1];
        Assert.Null(LegacyEgmRenderOracle.Parse(truncated));
        var refused = WriteBsa(directory, (HeadEgm, truncated), "refused.bsa");
        using (var archives = MeshArchiveSet.Open(refused, null))
        {
            var failure = Assert.Throws<InvalidDataException>(() => NpcCompositionPlanner.CreatePlan(appearance,
                archives, textures, new NpcCompositionCaches(), options));
            Assert.Contains(HeadEgm, failure.Message, StringComparison.Ordinal);
        }
    }

    /// <summary>The valid fixture with one malformation applied.</summary>
    private static byte[] Malformed(string variant)
    {
        var bytes = EgmFixture.Create();
        switch (variant)
        {
            case "trailing-byte":
                return [.. bytes, 0];
            case "nan-scale":
                BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(64), float.NaN);
                return bytes;
            case "zero-vertices":
                BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(8), 0);
                return bytes;
            case "truncated":
                return bytes[..^1];
            default:
                throw new ArgumentOutOfRangeException(nameof(variant), variant, "Unknown malformation.");
        }
    }

    private static uint[] Bits(float[]? values) => values?.Select(BitConverter.SingleToUInt32Bits).ToArray() ?? [];

    private static string WriteBsa(TempDirectory directory, (string Path, byte[] Data) file, string name = "meshes.bsa")
    {
        var path = Path.Combine(directory.Path, name);
        using var writer = BsaWriter.CreateWithAutoFlags([file.Path]);
        writer.AddFile(file.Path, file.Data);
        writer.Write(path);
        return path;
    }

    private sealed class TempDirectory : IDisposable
    {
        public TempDirectory()
        {
            Directory.CreateDirectory(Path);
        }

        public string Path { get; } = System.IO.Path.Combine(
            System.IO.Path.GetTempPath(),
            "EgmRenderSourceTests_" + Guid.NewGuid().ToString("N"));

        public void Dispose()
        {
            if (Directory.Exists(Path))
            {
                Directory.Delete(Path, true);
            }
        }
    }
}
