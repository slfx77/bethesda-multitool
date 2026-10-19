using BethesdaMultitool.Core.Formats.Redguard;
using BethesdaMultitool.Core.Worlds.Redguard;
using BethesdaMultitool.Tests.Core.Formats.Redguard;
using Slfx77.Multitool.Core.Worlds;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Redguard;

/// <summary>
///     The world source loads each document's sky as RG.EXE resolves it (<see cref="RedguardWorldSky" />), on the
///     synthetic install of <see cref="RedguardWorldTestData" />: world 1 draws its band from SYSTEM.INI, system\sky.GXA,
///     test.COL and HAZE.000; worlds without a sky draw RG.EXE's clear; an unregistered map and an install without
///     SYSTEM.INI draw none, with the reason in the Inspection panel.
/// </summary>
public sealed class RedguardWorldSkyTests
{
    /// <summary>
    ///     TEST under world 1 draws the band: 320 x 400 from SYSTEM.INI's resolution 2, scale 256, drifting, rotates 3 and
    ///     40, HAZE.000 (world 1 declares no haze), background 0, no load remap (the image palette is test.COL shifted
    ///     right 2); its proof frame is RG.EXE's band over the files as written: it hashes to RG.EXE's own frame of that
    ///     state (0xA2237 emulated on the same xorshift32 image and HAZE table; TestOutput/redguard-sky-digests-20261019,
    ///     digests.json "worldSource") and equals the test's independent transcription; the Inspection panel describes it.
    /// </summary>
    [Fact]
    public async Task World1_DrawsItsBandFromTheInstallsFiles()
    {
        using var install = RedguardWorldTestData.CreateInstall(sky: true);
        await using var source = RedguardWorldSource.Open(install.Root);
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);

        var level = await source.LoadLevelAsync("redguard/map/TEST", token);

        Assert.NotNull(level);
        var sky = level.Sky;
        Assert.True(sky is not null, level.SkyReason);
        Assert.True(sky.IsBand);
        Assert.True(sky.IsAnimated);
        var settings = sky.Settings;
        Assert.Equal((RedguardScreenMode.Mode320x400, 256, 3, 40, 0, 0),
            (settings.ScreenMode, settings.ScreenScale, settings.XRotate, settings.YRotate, settings.HazeNumber,
                (int)settings.Background));
        var tables = sky.Tables;
        Assert.NotNull(tables);
        Assert.False(tables.LoadRemap);

        var (texels, haze) = RedguardSkyTestData.Xorshift(RedguardWorldTestData.SkySeed, 512);
        var expected = RedguardSkyReference.Engine(new SkyState(320, 400, 256, 37, 1500, 777, 1, 3, 40, 0),
            new SkyImage(texels, 512, haze));
        var native = sky.NativeFrame(37, 1500, 777);
        Assert.Equal("41768e834bc8629782090360aae001c1c09b04ab5752b9ec7c32cd4e8976b5fe",
            RedguardSkyTestData.IndexSha256(native));
        Assert.Equal(expected, native);

        var entry = Entry(catalog, "redguard/map/TEST");
        var scene = await source.LoadSceneAsync(entry, token);
        Assert.NotNull(scene);
        var described = RedguardWorldInspection.DescribeSceneElement(entry, scene, RedguardWorldLegend.GeometryElement);
        Assert.NotNull(described);
        Assert.Contains(new KeyValuePair<string, string>(RedguardWorldSky.PropertyName, sky.Summary()),
            described.Properties);
    }

    /// <summary>
    ///     Worlds without a sky draw RG.EXE's clear in their own palette: HALL (world 5, test.COL) and TEST under world 7
    ///     (night.COL, whose entry 0 is (7, 0, 255)); the clear of background 0 is one pixel of entry 0.
    /// </summary>
    [Fact]
    public async Task WorldsWithoutASky_DrawTheClear()
    {
        using var install = RedguardWorldTestData.CreateInstall(sky: true);
        await using var source = RedguardWorldSource.Open(install.Root);
        var token = TestContext.Current.CancellationToken;
        await source.LoadCatalogAsync(token);

        var hall = await source.LoadLevelAsync("redguard/map/HALL", token);
        var night = await source.LoadLevelAsync("redguard/map/TEST/world/7", token);

        Assert.NotNull(hall);
        Assert.NotNull(night);
        var hallSky = hall.Sky;
        var nightSky = night.Sky;
        Assert.True(hallSky is not null, hall.SkyReason);
        Assert.True(nightSky is not null, night.SkyReason);
        Assert.False(hallSky.IsBand || hallSky.IsAnimated);
        Assert.False(nightSky.IsBand || nightSky.IsAnimated);

        var image = nightSky.Describe(1920, 1080, 0, 0, 1);
        Assert.Equal((1, 1), (image.Width, image.Height));
        var pixel = new uint[1];
        nightSky.Fill(image, 0, pixel);
        Assert.Equal(RedguardSkyTables.Pack(7, 0, 255), pixel[0]);
    }

    /// <summary>
    ///     No background is drawn for an unregistered map (LOOSE: no WORLD.INI world) or an install without SYSTEM.INI
    ///     (RG.EXE has no path for one), and the reason reaches the Inspection text.
    /// </summary>
    [Fact]
    public async Task NoWorldOrNoSystemIni_DrawsNone_AndSaysWhy()
    {
        var token = TestContext.Current.CancellationToken;
        using var install = RedguardWorldTestData.CreateInstall(sky: true);
        await using var source = RedguardWorldSource.Open(install.Root);
        await source.LoadCatalogAsync(token);
        var loose = await source.LoadLevelAsync("redguard/map/LOOSE", token);
        Assert.NotNull(loose);
        Assert.Null(loose.Sky);
        Assert.Contains("no WORLD.INI world", RedguardWorldSky.Describe(loose), StringComparison.Ordinal);

        using var bare = RedguardWorldTestData.CreateInstall();
        await using var bareSource = RedguardWorldSource.Open(bare.Root);
        await bareSource.LoadCatalogAsync(token);
        var test = await bareSource.LoadLevelAsync("redguard/map/TEST", token);
        Assert.NotNull(test);
        Assert.Null(test.Sky);
        Assert.Contains(RedguardSystemIni.FileName, test.SkyReason, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Registry paths resolve segment by segment without regard to case; a parent or drive segment resolves nothing.
    /// </summary>
    [Fact]
    public void RegistryPaths_ResolveWithoutRegardToCase()
    {
        using var install = RedguardWorldTestData.CreateInstall(sky: true);
        var files = RedguardWorldInstall.Open(install.Root);

        Assert.NotNull(files.FindRegistryFile("SYSTEM\\SKY.gxa"));
        Assert.NotNull(files.FindRegistryFile("3DART/haze.000"));
        Assert.NotNull(files.FindRegistryFile("system.ini"));
        Assert.Null(files.FindRegistryFile("system\\..\\WORLD.INI"));
        Assert.Null(files.FindRegistryFile(Path.Combine(Path.GetPathRoot(install.Root)!, RedguardWorldIni.FileName)));
        Assert.Null(files.FindRegistryFile(Path.DirectorySeparatorChar + RedguardWorldIni.FileName));
        Assert.Null(files.FindRegistryFile("system\\gone.gxa"));
    }

    private static WorldEntry Entry(WorldCatalog catalog, string id)
    {
        Assert.True(catalog.TryGetEntry(id, out var entry), "the catalog lists " + id);
        return entry;
    }
}
