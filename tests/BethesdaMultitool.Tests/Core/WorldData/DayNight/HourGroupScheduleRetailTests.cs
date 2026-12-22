using BethesdaMultitool.Core.Formats.Esm.Plugin.AssetPacking;
using BethesdaMultitool.Core.Formats.Nif.Conversion;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.WorldData.DayNight;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.WorldData.DayNight;

/// <summary>
///     New Vegas's scripted night lights on the real models: what their scripts leave them holding at noon is dark, and at
///     night it is lit. The on and off values were read from the same files by a separate Python reader (December 21).
/// </summary>
[Trait("Category", TestCategories.BucketB)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class HourGroupScheduleRetailTests(ITestOutputHelper output)
{
    private const string Steam = @"Builds\Fallout - New Vegas (2022-5-24, Steam - Final)\Data";
    private const string Xbox = @"Builds\Fallout - New Vegas (2010-8-22, X360 - Final)\Data";

    [Theory]
    [InlineData(Steam)]
    [InlineData(Xbox)]
    public async Task TheStripsLightsAreDarkAtNoonAndLitAtNight(string data)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var master = RealAssetPaths.SampleFile(Path.Combine(data, "FalloutNV.esm"));
        var archive = RealAssetPaths.SampleFile(Path.Combine(data, "Fallout - Meshes.bsa"));
        Assert.SkipWhen(master is null || archive is null, "The staged New Vegas build is unavailable");
        var records = (await RealAssetEsmCache.LoadAsync(master, TestContext.Current.CancellationToken)).Records;
        var schedule = Assert.IsType<DayNightRefSchedule>(
            DayNightRefSchedule.Build(records.Scripts, records.Cells, records.Activators, records.Lights));
        using var meshes = MeshArchiveSet.Open(archive, null, false);

        var dark = 0;
        var lit = 0;
        foreach (var (path, groups) in schedule.ModelGroups.OrderBy(static model => model.Key, StringComparer.Ordinal))
        {
            if (!meshes.TryExtractFile(path, out var bytes, out _))
            {
                output.WriteLine($"not in the archive: {path}");
                continue;
            }

            var noon = Light(bytes, path, groups.GroupsAt(12f));
            var night = Light(bytes, path, groups.GroupsAt(21.5f));
            output.WriteLine($"{path}: noon {noon:F2}, night {night:F2} ({string.Join('/', groups.GroupsAt(12f))} | " +
                             $"{string.Join('/', groups.GroupsAt(21.5f))})");
            dark += noon == 0f ? 1 : 0;
            lit += night > noon ? 1 : 0;
        }

        output.WriteLine($"{schedule.ModelGroups.Count} models, {dark} dark at noon, {lit} brighter at night; " +
                         $"{schedule.RootCount} switched references, {schedule.GatedRefCount} that follow them");
        // Nine stay lit by day because the files say so (Lucky 38's own lamps hold one value in both groups), and five are
        // no brighter at night: three of those, a sign that hides its letters instead (Bison Steve) and a vault door.
        Assert.Equal((57, 48, 52), (schedule.ModelGroups.Count, dark, lit));

        // The Strip's street lamps hang on three switched markers (VStreetLightingScript): off by day, on at night.
        foreach (var (starter, moves) in new[] { (0x0013BAE1u, 20), (0x0013BAE2u, 39), (0x0013BAE3u, 35) })
        {
            Assert.True(schedule.TryGetDisabledAt(starter, 12f, out var offAtNoon) && offAtNoon);
            Assert.True(schedule.TryGetDisabledAt(starter, 23f, out var offAtNight) && !offAtNight);
            Assert.Equal(moves, schedule.GatedRefs.Count(gated => gated.Value.Root == starter) - 1);
        }
    }

    // The brightest scripted material of the model: its emission by its opacity.
    private static float Light(byte[] bytes, string path, IReadOnlyList<string> playing)
    {
        var nif = NifParser.Parse(bytes);
        if (nif is { IsBigEndian: true })
        {
            bytes = Assert.IsType<byte[]>(NifConverter.Convert(bytes).OutputData);
            nif = NifParser.Parse(bytes);
        }

        Assert.NotNull(nif);
        var model = NifGeometryExtractor.Extract(bytes, nif, treatRootsAsIdentity: true, collectBillboards: true,
            hourGroupModelPath: path);
        var brightest = 0f;
        foreach (var part in model?.Submeshes ?? [])
        {
            if (part.MaterialGlow?.HourGroups is null && part.MaterialAlphaController?.HourGroups is null)
            {
                continue;
            }

            var glow = part.MaterialGlow?.At(playing).Sample(10d, true);
            var alpha = part.MaterialAlphaController?.At(playing).ResolveTargetAlpha(10f, true) ?? 1f;
            var emission = glow is { } value
                ? Math.Max(value.Color.X, Math.Max(value.Color.Y, value.Color.Z)) * Math.Max(value.Multiplier, 0f)
                : 1f;
            brightest = Math.Max(brightest, emission * alpha);
        }

        return brightest;
    }
}
