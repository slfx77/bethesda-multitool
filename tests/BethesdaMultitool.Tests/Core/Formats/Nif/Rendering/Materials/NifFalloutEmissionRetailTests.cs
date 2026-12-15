using BethesdaMultitool.Core.Formats.Esm.Plugin.AssetPacking;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Export;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Materials;

/// <summary>
///     A New Vegas model shown by itself must carry the emission that the map draws for the same shapes, and must leave
///     alone what its exports read for their materials.
/// </summary>
[Trait("Category", TestCategories.BucketB)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class NifFalloutEmissionRetailTests
{
    private const string MeshesBsaRelative =
        @"Sample\Builds\Fallout - New Vegas (2022-5-24, Steam - Final)\Data\Fallout - Meshes.bsa";

    public NifFalloutEmissionRetailTests()
    {
        BucketBTestGuard.SkipUnlessEnabled();
    }

    [Theory]
    [InlineData(@"meshes\clutter\casino\slot_machine01tops.nif", true, true)]
    [InlineData(@"meshes\clutter\consoles\mainframe01.nif", true, true)]
    [InlineData(@"meshes\armor\headgear\combatrangerhelmet\combatrangerhelmet.nif", true, false)]
    [InlineData(@"meshes\clutter\junk\nv\nvnukacolaquartz.nif", false, false)]
    public void TheModelAloneHasTheEmissionOfTheMap(string path, bool hasGlowMap, bool plays)
    {
        var (data, nif) = Read(path);
        var map = NifGeometryExtractor.Extract(data, nif, treatRootsAsIdentity: true, collectBillboards: true);
        Assert.NotNull(map);
        var parts = NifExportExtractor.Extract(data, nif, collectBillboards: true).MeshParts
            .Select(static part => part.Submesh).ToArray();
        Assert.NotEmpty(parts);

        var compared = 0;
        foreach (var alone in parts)
        {
            var placed = map.Submeshes.FirstOrDefault(
                candidate => candidate.SourceBlockIndex == alone.SourceBlockIndex);
            if (placed is null)
            {
                continue;
            }

            compared++;
            Assert.Equal(placed.IsLighting30, alone.IsLighting30);
            Assert.Equal(placed.Lighting30GlowMapTexturePath, alone.Lighting30GlowMapTexturePath);
            Assert.Equal(placed.Lighting30EmissionColor, alone.Lighting30EmissionColor);
            Assert.Equal(placed.Lighting30EmissionMultiplier, alone.Lighting30EmissionMultiplier);
            Assert.Equal(placed.EmissiveColor, alone.EmissiveColor);
            Assert.Equal(placed.MaterialGlow is null, alone.MaterialGlow is null);
            foreach (var time in (double[])[0, 1.3, 5.5])
            {
                Assert.Equal(placed.MaterialGlow?.Sample(time, true), alone.MaterialGlow?.Sample(time, true));
            }
        }

        Assert.True(compared > 0, "No shape was found on both sides.");
        Assert.Contains(parts, static part => part.Lighting30EmissionColor is { } color && color != (0f, 0f, 0f));
        Assert.Equal(hasGlowMap, parts.Any(static part => part.Lighting30GlowMapTexturePath is not null));
        Assert.Equal(plays, parts.Any(static part => part.MaterialGlow is not null));
        // The neutral exporters refuse a material that asks for a placed reference's color; a model alone has none.
        Assert.DoesNotContain(parts, static part => part.UsesExternalEmittance);
    }

    private static (byte[] Data, NifInfo Nif) Read(string path)
    {
        var archive = SampleFileFixture.FindSamplePath(MeshesBsaRelative);
        Assert.SkipWhen(archive is null, "FNV PC final meshes BSA not available");
        using var meshes = MeshArchiveSet.Open(archive, null, false);
        Assert.True(meshes.TryExtractFile(path, out var data, out _));
        return (data, Assert.IsType<NifInfo>(NifParser.Parse(data)));
    }
}
