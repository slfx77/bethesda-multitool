using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Worlds.Arena;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Arena;

/// <summary>
///     The world sky's loader (<see cref="ArenaWorldSky" />) over a temporary ARENA laid out as retail stores the files
///     (the COLs, the LGTs and WATERANI.RCI loose, the rest in GLOBAL.BSA): it reads each file as the game opens it and
///     declines with the reason when the install or the executable cannot give the sky.
/// </summary>
public sealed class ArenaWorldSkyTests
{
    /// <summary>
    ///     The loader reads the files as ACD.EXE opens them, loose first: with a second DAYTIME.COL of other bytes in
    ///     GLOBAL.BSA, the renderer of the synthetic noon facing south is ACD.EXE's own frame (the resource's noon_h000 row,
    ///     index and colors). ⛔ Near miss: an archive-first reader takes the archived DAYTIME.COL (its strip entries 128 to
    ///     135 differ), so the colors digest fails.
    /// </summary>
    [Fact]
    public void Load_ReadsTheFilesAsTheGameOpensThem()
    {
        var other = (byte[])ArenaSkyTestData.Files[ArenaSkyRules.DaytimeFileName].Clone();
        for (var at = 8; at < other.Length; at++)
        {
            other[at] ^= 0x5A;
        }

        using var install = ArenaSkyTestData.WriteInstall(archivedExtra: (ArenaSkyRules.DaytimeFileName, other));
        using var library = ArenaLevelLibrary.Open(ArchiveReader.Opener, install.Root);
        var noon = ArenaSkyTestData.GoldenRows().Single(static row => row.Name == "noon_h000");
        var sky = new ArenaWorldSky();

        var (renderer, reason) = sky.Load(library, ArenaSkyTestData.Tables, null, ArenaSkyTestData.State(noon));

        Assert.Null(reason);
        Assert.NotNull(renderer);
        var frame = renderer.NativeFrame(noon.Heading);
        Assert.Equal(noon.IndexDigest, ArenaSkyTestData.IndexSha256(frame));
        Assert.Equal(noon.RgbDigest, ArenaSkyTestData.RgbSha256(frame.AsSpan(0, ArenaSkyTestData.GoldenBytes),
            renderer.Colors));
        Assert.NotNull(library.ReadFile(ArenaSkyRules.SunFileName, out var fromArchive));
        Assert.True(fromArchive);
    }

    /// <summary>
    ///     A missing file declines the sky with its name, and the viewer keeps its clear color (the Background line says
    ///     why). ⛔ Near miss: a loader that skipped a missing sun would draw a sky the game never shows.
    /// </summary>
    [Fact]
    public void Load_DeclinesAMissingFile()
    {
        using var install = ArenaSkyTestData.WriteInstall(omit: ArenaSkyRules.SunFileName);
        using var library = ArenaLevelLibrary.Open(ArchiveReader.Opener, install.Root);

        var (renderer, reason) = new ArenaWorldSky().Load(library, ArenaSkyTestData.Tables, null,
            ArenaSkyTestData.NoonLatitude87());

        Assert.Null(renderer);
        Assert.Equal("the install holds no SUN.IMG", reason);
    }

    /// <summary>
    ///     Without the executable's sky tables the sky is declined with the generator's reason. ⛔ Near miss: tables computed
    ///     in their place (no closed form reproduces the sine table, design D1).
    /// </summary>
    [Fact]
    public void Load_DeclinesWithoutTables()
    {
        using var install = ArenaSkyTestData.WriteInstall();
        using var library = ArenaLevelLibrary.Open(ArchiveReader.Opener, install.Root);

        var (renderer, reason) = new ArenaWorldSky().Load(library, null, "the sky's sine table fails its anchors",
            ArenaSkyTestData.NoonLatitude87());

        Assert.Null(renderer);
        Assert.Equal("ACD.EXE's sky reads its sine table, star seed and light ramps from the executable, and the sky's " +
                     "sine table fails its anchors", reason);
    }

    /// <summary>
    ///     A file that does not decode as the game reads it declines with the decoder's reason: a strip whose COL header is
    ///     broken (BMT's check; review R-26), and a water file shorter than one frame.
    /// </summary>
    [Fact]
    public void Load_DeclinesAFileThatDoesNotDecode()
    {
        var broken = (byte[])ArenaSkyTestData.Files[ArenaSkyRules.DaytimeFileName].Clone();
        broken[4] = 0;
        using var install = ArenaSkyTestData.WriteInstall(omit: ArenaSkyRules.DaytimeFileName);
        File.WriteAllBytes(Path.Combine(install.Root, ArenaSkyRules.DaytimeFileName), broken);
        using var library = ArenaLevelLibrary.Open(ArchiveReader.Opener, install.Root);

        var (renderer, reason) = new ArenaWorldSky().Load(library, ArenaSkyTestData.Tables, null,
            ArenaSkyTestData.NoonLatitude87());

        Assert.Null(renderer);
        Assert.NotNull(reason);
        Assert.StartsWith("DAYTIME.COL does not read as a COL palette", reason, StringComparison.Ordinal);

        File.WriteAllBytes(Path.Combine(install.Root, ArenaSkyRules.DaytimeFileName),
            ArenaSkyTestData.Files[ArenaSkyRules.DaytimeFileName]);
        File.WriteAllBytes(Path.Combine(install.Root, ArenaSkyRules.WaterFileName), new byte[10]);
        using var shortWater = ArenaLevelLibrary.Open(ArchiveReader.Opener, install.Root);
        var (none, waterReason) = new ArenaWorldSky().Load(shortWater, ArenaSkyTestData.Tables, null,
            ArenaSkyTestData.NoonLatitude87());
        Assert.Null(none);
        Assert.Equal("WATERANI.RCI is 10 bytes; 0000:DEA8 copies 320 x 100 frames from it", waterReason);
    }
}
