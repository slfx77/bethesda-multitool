using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Gpu;

/// <summary>
///     FO3-IDENTITY R1 on retail data. Fallout 3 shares New Vegas's ADAPT code (C1-C3), and its family defaults are its
///     own records: DefaultImageSpaceInterior 0x160 and DefaultImageSpaceExterior 0x161 are byte-identical in
///     Fallout3.esm and FalloutNV.esm (D-2). The masters are the staged builds the design measured (the Fallout 3 build's
///     Fallout3.esm equals the installed one; the 2022 New Vegas build's FalloutNV.esm is not the installed master).
///     Pinned by FormID and value only.
/// </summary>
[Trait("Category", TestCategories.BucketB)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class Fallout3ImageSpaceDefaultsRetailTests
{
    /// <summary>
    ///     BMT's exterior tint literals are six-decimal roundings of the record's n/255 floats (7, 1 and 10 ulp away), so
    ///     the family defaults are compared with the records within this bound, never exactly.
    /// </summary>
    private const float DefaultsTolerance = 1e-6f;

    /// <summary>Requires the repository's explicit real-asset test opt-in.</summary>
    public Fallout3ImageSpaceDefaultsRetailTests() => BucketBTestGuard.SkipUnlessEnabled();

    /// <summary>
    ///     Applying either master's record over the family defaults gives exactly the same settings (the records are the
    ///     same bytes), and that result is the family default within <see cref="DefaultsTolerance" /> on every HDR and
    ///     cinematic field. Control: Fallout 3's CaveInteriorIM01 (0x00036FBF) applied the same way differs from it.
    /// </summary>
    [Theory]
    [InlineData(0x00000160u, true)]
    [InlineData(0x00000161u, false)]
    public async Task DefaultImageSpaces_AreTheSameRecordsInBothMasters(uint formId, bool interior)
    {
        var fallout3 = await LoadImageSpacesAsync(RealAssetPaths.Fallout3Builds.Steam2026(), "the Fallout 3 build's Fallout3.esm");
        var fo3Record = Assert.Single(fallout3, record => record.FormId == formId);
        var fo3Cave = Assert.Single(fallout3, record => record.FormId == 0x00036FBF);
        var newVegas = await LoadImageSpacesAsync(RealAssetPaths.NewVegasBuilds.Steam2022(),
            "the 2022 New Vegas build's FalloutNV.esm");
        var fnvRecord = Assert.Single(newVegas, record => record.FormId == formId);

        Assert.Equal(fnvRecord.EditorId, fo3Record.EditorId);
        Assert.NotNull(fo3Record.Hdr);
        Assert.NotNull(fo3Record.Cinematic);
        // The family defaults ForGame(Fallout3) starts from, read without the process-wide FALLOUT_VIEWER_* overrides.
        var defaults = interior ? GpuTonemapSettings.EngineInteriorDefaults : GpuTonemapSettings.EngineExteriorDefaults;
        var fromFallout3 = GpuTonemapSettings.ApplyImageSpace(defaults, fo3Record, hdrEnabled: true);
        var fromNewVegas = GpuTonemapSettings.ApplyImageSpace(defaults, fnvRecord, hdrEnabled: true);

        Assert.Equal(fromNewVegas, fromFallout3);
        Assert.Equal(0.9f, fromFallout3.EyeAdaptSpeed);
        AssertNear(defaults, fromFallout3);
        // The cinematic mask is metadata the shipped composite shader does not read: the 152-byte interior DNAM stores
        // 0x02 (Contrast) at +148, where the family default carries All; the 132-byte exterior DNAM stores none.
        Assert.Equal(interior ? ImageSpaceCinematicFlags.Contrast : defaults.CinematicFlags, fromFallout3.CinematicFlags);
        var cave = GpuTonemapSettings.ApplyImageSpace(defaults, fo3Cave, hdrEnabled: true);
        Assert.NotEqual(fromFallout3.EyeAdaptSpeed, cave.EyeAdaptSpeed);
    }

    /// <summary>
    ///     D-1 (owner call 7.1): Fallout3.esm's IMGS EyeAdaptSpeed lies in [0, 1]. Exactly three records fall outside
    ///     BMT's [0.01, 0.999] clamp: CaveInteriorIM01 and GrantTest at 1.0 (the engine takes the current luminance every
    ///     frame) and TranquilityLaneImageSpace at 0.0.
    /// </summary>
    [Fact]
    public async Task Fallout3EyeAdaptSpeeds_SpanZeroToOne()
    {
        var records = await LoadImageSpacesAsync(RealAssetPaths.Fallout3Builds.Steam2026(), "the Fallout 3 build's Fallout3.esm");

        Assert.Equal(1f, Assert.Single(records, record => record.FormId == 0x00036FBF).Hdr?.EyeAdaptSpeed);
        Assert.Equal(1f, Assert.Single(records, record => record.FormId == 0x0001D52C).Hdr?.EyeAdaptSpeed);
        Assert.Equal(0f, Assert.Single(records, record => record.FormId == 0x00024BE8).Hdr?.EyeAdaptSpeed);
        var withHdr = records.Where(record => record.Hdr is not null).ToList();
        Assert.NotEmpty(withHdr);
        Assert.All(withHdr, record => Assert.InRange(record.Hdr!.EyeAdaptSpeed, 0f, 1f));
        var outside = withHdr
            .Where(record => record.Hdr!.EyeAdaptSpeed is < 0.01f or > 0.999f)
            .Select(record => record.FormId)
            .Order()
            .ToArray();
        Assert.Equal(new uint[] { 0x0001D52C, 0x00024BE8, 0x00036FBF }, outside);
    }

    private static async Task<List<ImageSpaceRecord>> LoadImageSpacesAsync(string? path, string what)
    {
        Assert.SkipUnless(path is not null, RealAssetPaths.SkipMessage(what));
        var loaded = await RealAssetEsmCache.LoadAsync(path, TestContext.Current.CancellationToken);
        return loaded.Records.ImageSpaces;
    }

    private static void AssertNear(GpuTonemapSettings expected, GpuTonemapSettings actual)
    {
        (string Field, float Expected, float Actual)[] fields =
        [
            ("EyeAdaptSpeed", expected.EyeAdaptSpeed, actual.EyeAdaptSpeed),
            ("BlurRadius", expected.BlurRadius, actual.BlurRadius),
            ("BlurPasses", expected.BlurPasses, actual.BlurPasses),
            ("EmissiveMult", expected.EmissiveMult, actual.EmissiveMult),
            ("TargetLum", expected.TargetLum, actual.TargetLum),
            ("UpperLumClamp", expected.UpperLumClamp, actual.UpperLumClamp),
            ("BrightScale", expected.BrightScale, actual.BrightScale),
            ("BrightClamp", expected.BrightClamp, actual.BrightClamp),
            ("SunlightScale", expected.SunlightScale, actual.SunlightScale),
            ("Saturation", expected.Saturation, actual.Saturation),
            ("ContrastAvgLum", expected.ContrastAvgLum, actual.ContrastAvgLum),
            ("Contrast", expected.Contrast, actual.Contrast),
            ("Brightness", expected.Brightness, actual.Brightness),
            ("TintR", expected.TintR, actual.TintR),
            ("TintG", expected.TintG, actual.TintG),
            ("TintB", expected.TintB, actual.TintB),
            ("TintAmount", expected.TintAmount, actual.TintAmount)
        ];
        foreach (var (field, expectedValue, actualValue) in fields)
        {
            Assert.True(MathF.Abs(expectedValue - actualValue) <= DefaultsTolerance,
                $"{field}: the family default {expectedValue:R} and the applied record {actualValue:R} differ.");
        }
    }
}
