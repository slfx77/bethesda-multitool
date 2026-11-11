using System.Security.Cryptography;
using BethesdaMultitool.Core.Formats.Bsa.Ba2;
using BethesdaMultitool.Core.Formats.Nif.Materials;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Materials;

/// <summary>
///     Bucket B: the layer-stack census over the retail compiled material database (SF-LAYERS). The exact pins were
///     re-derived with BMT's OWN rules (review finding D6; SF-LAYERS/stage/rederive_census.py and
///     rederive_census.txt): <c>GetEffectiveBaseObject</c> with its parent-resource fallback (which moves no retail
///     object), per (class, slot) inheritance, roots as the distinct values of the resource map, and the mask as the
///     texture-path replay (TextureFile fills only an empty path, MRTextureFile replaces, an empty MR path clears).
///     That replay is why BlendersWithoutMask is 3,686 where counting component presence gives the design's 3,634.
/// </summary>
/// <remarks>
///     Memory: one 105 MB database, no master. Near miss of the read-slot pin (measured by the same script): the
///     blender in slot i (not i - 1) for layer i reads 9,541 slots and leaves 8,786 empty, where the read rule reads
///     18,222 and leaves 105.
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
public sealed class StarfieldLayerStackRetailTests
{
    /// <summary>materials\materialsbeta.cdb of Steam build 23518663 (105,037,616 bytes).</summary>
    private const string PinnedDatabaseSha256 = "dffdfff899945cc836a373028e917a9561d730dee10a2b7e8d7a90e383bbad1d";

    /// <summary>
    ///     Bounded relations on any database; exact counts on the pinned one. Another hash means a patched database:
    ///     the measured values are written to the test output instead (no fixture churn on a Starfield update).
    /// </summary>
    [Fact]
    [Trait("Category", BucketBTestGuard.Category)]
    public void RetailDatabase_LayerStackCensus()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var archivePath = RealAssetPaths.SteamGameFile("Starfield", @"Data\Starfield - Materials.ba2");
        Assert.SkipUnless(archivePath is not null, RealAssetPaths.SkipMessage("Starfield materials archive"));

        using var extractor = new Ba2Extractor(archivePath);
        var entry = extractor.Archive.FindFile(@"materials\materialsbeta.cdb");
        Assert.NotNull(entry);
        var bytes = extractor.ExtractFile(entry);
        var db = StarfieldMaterialDatabase.Parse(bytes);
        Assert.NotNull(db);
        Assert.Equal(db.ComponentTableCount, db.ComponentChunkCount);

        var census = db.BuildLayerStackCensus();

        // Relations that hold on any database the shader's rules apply to.
        Assert.InRange(census.ReferencedBlenders, 1, 1_000_000);
        Assert.Equal(census.ReferencedBlenders, census.BlendersRootedAtBlendersRoot);
        Assert.Equal(0, census.RootBlenderOwnedComponents);
        Assert.Equal(0, census.RootsWithLayerGaps);
        Assert.Equal(census.ReferencedBlenders, census.EffectiveModes.Sum());
        Assert.Equal(census.ReadSlots, census.ReadSlotModes.Sum());
        Assert.Equal(
            census.ReadSlotModes[(int)StarfieldLayerBlendMode.PositionContrast],
            census.ReadPositionContrastFloatPresence.Sum() + census.ReadPositionContrastUnresolvedFloats);
        Assert.InRange(census.MultiLayerRoots, 1, census.FileBackedRoots);
        Assert.InRange(census.EmptyReadSlots, 0, census.ReadSlots);

        var hash = Convert.ToHexStringLower(SHA256.HashData(bytes));
        if (!string.Equals(hash, PinnedDatabaseSha256, StringComparison.Ordinal))
        {
            TestContext.Current.TestOutputHelper?.WriteLine(
                $"materialsbeta.cdb {hash} is not the pinned database; measured census: {census}; effective modes " +
                $"{string.Join(", ", census.EffectiveModes)}; read-slot modes {string.Join(", ", census.ReadSlotModes)}; " +
                $"PositionContrast float presence {string.Join(", ", census.ReadPositionContrastFloatPresence)}; " +
                $"unresolved {census.ReadPositionContrastUnresolvedFloats}");
            return;
        }

        Assert.Equal(21_998, census.ReferencedBlenders);
        // Height, Linear, Additive, PositionContrast, CharacterCombine, Skin, unauthored, unknown.
        Assert.Equal([0, 438, 62, 13_572, 3_473, 133, 4_320, 0], census.EffectiveModes);
        Assert.Equal(48_749, census.FileBackedRoots);
        Assert.Equal(8_756, census.MultiLayerRoots);
        Assert.Equal(30, census.RootsOverFiveLayers);
        Assert.Equal(18_222, census.ReadSlots);
        Assert.Equal(105, census.EmptyReadSlots);
        Assert.Equal([0, 425, 61, 13_511, 3_473, 123, 629, 0], census.ReadSlotModes);
        Assert.Equal(519, census.RootsWithUnauthoredReadSlot);
        Assert.Equal(703, census.RootsWithLayerOffUvOne);
        Assert.Equal(18, census.RootsWithBlenderOffUvOne);
        Assert.Equal(18_253, census.BlendersOnMultiLayerRoots);
        Assert.Equal(3_686, census.BlendersWithoutMask);
        Assert.Equal([3_251, 7_077, 1_223, 1_960], census.ReadPositionContrastFloatPresence);
        Assert.Equal(18, census.BlendParamComponents);
    }
}
