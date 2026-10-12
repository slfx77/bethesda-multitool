using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.BrotherhoodOfSteel;

/// <summary>
///     The PS2 UV check slice S3 deferred to S4 (BoS level plan, S3 Bucket-B: "PS2 UVs inside 16 x size on
///     24,897,444/24,897,444 (control: whole-texel reading fits 0 elements)"), opt-in (<c>RUN_BUCKET_B=1</c>). Figures
///     measured beforehand by the S4 package's scripts/census_uv.py over the retail data, never read back from the code
///     under test.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class BosWorldUvRetailTests
{
    /// <summary>
    ///     ⚑ Every slot UV of every textured PS2 element (its packet decoded per element reference, the descriptor its cell
    ///     and offset name) lies strictly below 16 x the texture's width and height: the UV is in sixteenths of a texel.
    ///     ⛔ Control: read as whole texels (u at most the width, v at most the height), no element fits, though 224,785
    ///     single UVs do.
    /// </summary>
    [Fact]
    public void Ps2Uvs_StayInsideSixteenTimesTheTextureSize()
    {
        var root = RequirePs2Build();
        var locator = new BosLevelLocator(root);
        var census = new UvCensus();
        foreach (var directory in locator.Levels)
        {
            Assert.True(locator.TryLoad(directory, out var level, out var reason), reason);
            census.Add(level, ReadPack(root, level));
        }

        Assert.Equal((79449, 764), (census.Elements, census.Untextured));
        Assert.Equal((24897444L, 24897444L), (census.Uvs, census.UvsInside));
        Assert.Equal(79449, census.ElementsInside);
        Assert.Equal((224785L, 0), (census.UvsWholeTexel, census.ElementsWholeTexel));
    }

    private static BosWorldTexturePack ReadPack(string root, BosLevel level)
    {
        var clumpPath = level.TextureClumpPath;
        Assert.NotNull(clumpPath);
        var section = Assert.NotNull(level.TexturePack);
        using var stream = File.OpenRead(Path.Combine(root, clumpPath));
        var bytes = BosClumpFile.ReadSection(stream, section);
        Assert.True(BosWorldTexturePack.TryRead(bytes, level.World, level.Directory.Code, out var pack, out var error),
            error);
        return pack;
    }

    private static string RequirePs2Build()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var build = RealAssetPaths.Consoles.BrotherhoodOfSteelPs2Build();
        Assert.SkipWhen(build is null, RealAssetPaths.SkipMessage("Fallout: Brotherhood of Steel PS2 build tree"));
        Assert.SkipWhen(!Directory.Exists(Path.Combine(build, "DATA")),
            RealAssetPaths.SkipMessage("the PS2 build's DATA tree"));
        return build;
    }

    /// <summary>The UV counts over every level, per element reference.</summary>
    private sealed class UvCensus
    {
        public int Elements { get; private set; }

        public int Untextured { get; private set; }

        public long Uvs { get; private set; }

        public long UvsInside { get; private set; }

        public int ElementsInside { get; private set; }

        public long UvsWholeTexel { get; private set; }

        public int ElementsWholeTexel { get; private set; }

        public void Add(BosLevel level, BosWorldTexturePack pack)
        {
            var section = level.World.Section.Span;
            var byPacket = new Dictionary<uint, List<BosVifUv>>();
            foreach (var element in level.World.Elements)
            {
                if (element.IsWater)
                {
                    continue;
                }

                if (element.TextureCell == 0 || !pack.TryFind(element, out _, out var descriptor))
                {
                    Untextured++;
                    continue;
                }

                if (!byPacket.TryGetValue(element.PayloadOffset, out var uvs))
                {
                    uvs = SlotUvs(section, element);
                    byPacket[element.PayloadOffset] = uvs;
                }

                Elements++;
                Uvs += uvs.Count;
                var inside = uvs.Count(uv => uv.U < 16 * descriptor.Width && uv.V < 16 * descriptor.Height);
                var whole = uvs.Count(uv => uv.U <= descriptor.Width && uv.V <= descriptor.Height);
                UvsInside += inside;
                UvsWholeTexel += whole;
                ElementsInside += inside == uvs.Count ? 1 : 0;
                ElementsWholeTexel += whole == uvs.Count ? 1 : 0;
            }
        }

        private static List<BosVifUv> SlotUvs(ReadOnlySpan<byte> section, BosWorldElement element)
        {
            var packet = section.Slice((int)element.PayloadOffset, (int)element.Word08 * BosVifStream.QwordLength);
            Assert.True(BosVifBatch.TryReadPacket(packet, BosVifRow.Zero, BosVifLayout.World, out var batches,
                out var error), error);
            var uvs = new List<BosVifUv>();
            foreach (var batch in batches)
            {
                foreach (var uv in batch.SlotUvs)
                {
                    uvs.Add(Assert.NotNull(uv));
                }
            }

            return uvs;
        }
    }
}
