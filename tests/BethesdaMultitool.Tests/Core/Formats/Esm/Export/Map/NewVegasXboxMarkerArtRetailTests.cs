using System.Globalization;
using System.Security.Cryptography;
using BethesdaMultitool.Core.Formats.Esm.Export.Map;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Modeling.Nif;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.Export.Map;

/// <summary>
///     Opt-in (<c>RUN_BUCKET_B=1</c>) check that the 2D map's marker art of each New Vegas Xbox 360 build is read from
///     the build's own Fallout - Textures.bsa: every one of the 14 mapped marker types resolves, through the provider
///     the world map and its image export use, to its icon_map_*.ddx made a DDS whose pixel blocks equal the
///     independent Python model's.
/// </summary>
/// <remarks>
///     Measured December 17, 2026 outside the app
///     (<c>TestOutput/matrix-plan-20261116/NV-X360-PROTO-MARKERS/oracle</c>): <c>bsa_digests.py</c>, a BSA reader of
///     its own, finds the same 15 files under
///     <c>textures\interface\icons\world map</c> (the 14 types and icon_map_undiscovered, not counting the inverted
///     copies) in the final build and the three prototypes (July and August 2010, February 2011), each byte for byte
///     the same. The expected blocks are the final build's rows of
///     <c>Resources/Ddx/xdr-chain-digests-x360-final-textures.tsv</c>, written by the independent model of the
///     engine's 3XDR layout (<see cref="BethesdaMultitool.Tests.Core.Modeling.Nif.NifDdxThreeXdrChainRetailTests" />).
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class NewVegasXboxMarkerArtRetailTests
{
    private const string DigestRelativePath =
        @"tests\BethesdaMultitool.Tests\Resources\Ddx\xdr-chain-digests-x360-final-textures.tsv";

    private const string IconFolder = @"textures\interface\icons\world map\";

    /// <summary>
    ///     The build's master names its Data folder; the provider reads the build's Fallout - Textures.bsa (the PC
    ///     release's Fallout - Textures2.bsa is not there) and every mapped type gets a one-level DDS of the measured
    ///     size whose blocks hash to the model's digest.
    /// </summary>
    /// <param name="build">The Xbox 360 build.</param>
    /// <param name="data">Its Data folder, relative to the build.</param>
    [Theory]
    [InlineData("Fallout - New Vegas (2010-8-22, X360 - Final)", "Data")]
    [InlineData("Fallout - New Vegas (2010-8-22, X360 - Prototype)", @"Diskuild_1.0.0.252\Data")]
    [InlineData("Fallout - New Vegas (2010-7-21, X360 - Prototype)", @"FalloutNV\Data")]
    [InlineData("Fallout - New Vegas (2011-2-15, X360 - Prototype)", @"FalloutNV\Data")]
    public void EveryMappedTypeDrawsTheBuildsOwnArt(string build, string data)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var master = RealAssetPaths.SampleFile(Path.Combine("Builds", build, data, "FalloutNV.esm"));
        Assert.SkipWhen(master is null, RealAssetPaths.SkipMessage(build));
        var digests = Digests();
        Assert.Equal(15, digests.Count);

        using var provider = new ArchiveFirstMapMarkerIconProvider(BethesdaGame.FalloutNewVegas, [master]);
        Assert.EndsWith("Fallout - Textures.bsa", provider.ArchivePath, StringComparison.OrdinalIgnoreCase);
        var drawn = new List<string>();
        foreach (var entry in MapMarkerCatalog.For(BethesdaGame.FalloutNewVegas)
                     .Where(static entry => entry.IconKey.StartsWith("icon_map_", StringComparison.Ordinal)))
        {
            var payload = Assert.IsType<MapMarkerIconPayload>(provider.Resolve(entry, static art => art));
            Assert.Equal(MapMarkerIconPayloadFormat.Dds, payload.Format);
            Assert.True(NifDdsHeader.TryRead(payload.Bytes, out var dds), $"{entry.IconKey}: not a readable DDS");
            var expected = digests[entry.IconKey];
            Assert.Equal((expected.Width, expected.Height, 1), (dds.Width, dds.Height, dds.Levels));
            var size = (int)NifDdsHeader.LevelBytes(dds.Width, dds.Height, 0, Assert.IsType<int>(dds.BlockBytes));
            Assert.Equal(expected.Bytes, size);
            Assert.Equal(dds.DataOffset + size, payload.Bytes.Length);
            Assert.Equal(expected.Sha256,
                Convert.ToHexStringLower(SHA256.HashData(payload.Bytes.AsSpan(dds.DataOffset, size))));
            drawn.Add(entry.IconKey);
        }

        Assert.Equal(14, drawn.Count);
        Assert.Equal(digests.Keys.Where(static key => key != "icon_map_undiscovered").Order(StringComparer.Ordinal),
            drawn.Order(StringComparer.Ordinal));
    }

    /// <summary>The model's rows for the marker art: icon key to size, level-0 bytes and digest.</summary>
    private static Dictionary<string, (int Width, int Height, int Bytes, string Sha256)> Digests()
    {
        var rows = new Dictionary<string, (int, int, int, string)>(StringComparer.Ordinal);
        foreach (var line in File.ReadLines(Path.Combine(SourceContract.RepoRoot, DigestRelativePath)))
        {
            if (line.StartsWith('#') || !line.StartsWith(IconFolder + "icon_map_", StringComparison.Ordinal))
            {
                continue;
            }

            var columns = line.Split('\t');
            var key = Path.GetFileNameWithoutExtension(columns[0]);
            rows[key] = (int.Parse(columns[2], CultureInfo.InvariantCulture),
                int.Parse(columns[3], CultureInfo.InvariantCulture),
                int.Parse(columns[5], CultureInfo.InvariantCulture), columns[7]);
        }

        return rows;
    }
}
