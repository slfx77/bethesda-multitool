using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Formats.Bsa.Ba2;
using BethesdaMultitool.Core.Modeling.Nif;
using BethesdaMultitool.Tests.Core.Modeling.Nif;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Models;
using Xunit;
using static BethesdaMultitool.Tests.Core.Modeling.Nif.NifModelTestSupport;

namespace BethesdaMultitool.Tests.Core.Modeling.RealAsset;

/// <summary>
///     Bucket B for cut-2 TEXTURES-BC slice T1 (<c>RUN_BUCKET_B=1</c>): retail signed textures extracted by BMT's own BA2
///     reader (<see cref="Ba2Extractor" />, whose <see cref="Ba2DdsHeaderWriter" /> header is what the NIF reader sees)
///     are described as signed by the real reader: a Fallout 76 BC5_SNORM normal map (FourCC BC5S), a Starfield
///     R8G8B8A8_SNORM normal (the DDPF_BUMPDUDV masks) and a Starfield BC5_SNORM normal. The entries were picked by the
///     header-only receipt <c>TestOutput/cut2-small-slices-20261003/T1/measure/ba2_test_entries.json</c> (records 3394,
///     4174 and 4179 of their archives); their extent, mip count and DXGI value are pinned first, so another entry fails.
///     Control: an unsigned cube map from the same Fallout 76 archive (record 6509, BC1_UNORM written as FourCC DXT1;
///     <c>measure/ba2_format_histogram.json</c>), which Shared's inspection refuses as a cube, takes the same header path
///     and gets no domain row. The BC4_UNORM entry beside the signed one (record 3393, FourCC BC4U) is admitted by Shared's
///     inspection and shows that path adds none. Each row pins its path by level zero's mip presence (Unknown from the
///     header, Authored from inspection).
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class NifTextureDomainRetailTests
{
    [Theory]
    [InlineData("Fallout76", "SeventySix - Textures01.ba2", @"textures\setdressing\office\screen_n.dds", 64, 64, 7, 84,
        "BC5", "Rg", 8d, "snorm", true)]
    [InlineData("Starfield", "Starfield - Textures05.ba2",
        @"textures\effects\utility\utilitynormalanglegradient_normal.dds", 512, 1, 10, 31, "none", "Rgba", 32d,
        "snorm", true)]
    [InlineData("Starfield", "Starfield - Textures05.ba2", @"textures\effects\utility\utilitynormalround_normal.dds",
        256, 256, 9, 84, "BC5", "Rg", 8d, "snorm", true)]
    [InlineData("Fallout76", "SeventySix - Textures01.ba2", @"textures\shared\cubemaps\shinybright_e.dds", 32, 32, 6, 71,
        "BC1", "Unknown", 4d, null, true)]
    [InlineData("Fallout76", "SeventySix - Textures01.ba2", @"textures\setdressing\office\screen_r.dds", 64, 64, 7, 80,
        "BC4", "R", 4d, null, false)]
    public void RetailExtraction_DescribesTheDeclaredDomain(string game, string archive, string entry, int width,
        int height, int mips, int dxgi, string compression, string channels, double bitsPerPixel, string? domain,
        bool headerPath)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var data = RealAssetPaths.SteamGameDirectory(game, "Data");
        Assert.SkipWhen(data is null, RealAssetPaths.SkipMessage(game + " Data"));
        var path = Path.Combine(data, archive);
        Assert.SkipWhen(!File.Exists(path), RealAssetPaths.SkipMessage(archive));

        using var extractor = new Ba2Extractor(path);
        var record = Assert.Single(extractor.Archive.Files,
            file => string.Equals(file.Name, entry, StringComparison.OrdinalIgnoreCase));
        var texture = record.Texture!;
        Assert.Equal(width, (int)texture.Width);
        Assert.Equal(height, (int)texture.Height);
        Assert.Equal(mips, (int)texture.MipCount);
        Assert.Equal(dxgi, (int)texture.Format);
        var dds = extractor.ExtractFile(record);

        var document = NifModelTextureSourceTests
            .ReadTextures(NifModelTextureSourceTests.PerPixel(0, entry), (entry, dds)).Document;
        var source = Assert.Single(document.Images).Source!;
        Assert.Equal(headerPath ? SceneTextureMipPresence.Unknown : SceneTextureMipPresence.Authored,
            source.Descriptor.MipLevels[0].Presence);
        Assert.Equal(compression, source.Descriptor.Compression);
        Assert.Equal(Enum.Parse<SceneTextureChannels>(channels), source.Descriptor.Channels);
        Assert.Equal(bitsPerPixel, source.Descriptor.BitsPerPixel);
        Assert.Equal(width, source.Descriptor.Width);
        Assert.Equal(height, source.Descriptor.Height);

        var rows = Rows(document, NifModelTextureSource.TextureDomainKind);
        if (domain is null)
        {
            Assert.Empty(rows);
            Assert.DoesNotContain(document.Diagnostics, d => d.Code == NifModelTextureSource.TextureDomainDiagnostic);
            return;
        }

        var payload = JsonNode.Parse(Assert.Single(rows).PayloadJson)!;
        Assert.Equal(domain, (string)payload["domain"]!);
        Assert.Single(document.Diagnostics, d => d.Code == NifModelTextureSource.TextureDomainDiagnostic);
        if (compression == "BC5")
        {
            var rule = Assert.IsType<SceneNormalZReconstruction>(Assert.Single(source.DisplayTransforms));
            Assert.True(rule.InputSigned);
        }
    }
}
