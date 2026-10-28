using System.Security.Cryptography;
using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Formats.Arena.Generation;
using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Worlds.Arena;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Arena;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of the Arena exterior background on the retail Steam install: the executable's
///     tables, ACD.EXE's own frames on the 27 retail golden states through the world sky's loader, and the DFA decoder
///     against the game's on the sky's animations.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class ArenaSkyRetailTests
{
    /// <summary>
    ///     ACD.EXE v1.07's sky tables: the sine table's SHA-256 (design D1; equal in A.EXE v1.06 and v1.04), the star seed
    ///     0x12345679, the ramp rows 10 down to 0 and the window colors (63, 41, 0) to (3, 3, 0); the Steam A.EXE v1.06 the
    ///     same values at its own offsets (skipped when the install holds none). ⛔ Near miss: a computed table (round(32,768
    ///     sin) clamped, the closest closed form, matches 463 of the 640 entries).
    /// </summary>
    [Fact]
    public void Tables_AreTheExecutables()
    {
        var root = RequireRoot();
        var tables = ReadTables(root, ArenaWorldGenerator.CdExecutableName);
        Assert.NotNull(tables);

        Assert.Same(ArenaGenerationBuild.AcdExeV107, tables.Build);
        Assert.Equal(ArenaSkyTables.RetailSineSha256, SineSha256(tables));
        Assert.Equal(ArenaSkyTables.RetailStarSeed, tables.StarSeed);
        Assert.Equal(new[] { 10, 9, 8, 7, 6, 5, 4, 4, 3, 3, 2, 2, 1, 1, 0, 0 }, tables.LightRamp);
        Assert.Equal(((byte)63, (byte)41, (byte)0), tables.WindowRamp[0]);
        Assert.Equal(((byte)3, (byte)3, (byte)0), tables.WindowRamp[15]);
        Assert.Equal(463, Enumerable.Range(0, ArenaSkyTables.SineEntries).Count(entry =>
            tables.Sine[entry] == Math.Clamp(Math.Round(32768 * Math.Sin(2 * Math.PI * entry / 512)), -32768, 32767)));

        var older = ReadTables(root, ArenaWorldGenerator.ExecutableName);
        Assert.SkipWhen(older is null, "The install holds no A.EXE.");
        Assert.Same(ArenaGenerationBuild.AExeV106, older.Build);
        Assert.Equal(ArenaSkyTables.RetailSineSha256, SineSha256(older));
        Assert.Equal(tables.StarSeed, older.StarSeed);
        Assert.Equal(tables.LightRamp, older.LightRamp);
        Assert.Equal(tables.WindowRamp, older.WindowRamp);
    }

    /// <summary>
    ///     ⚑ The native frame equals ACD.EXE v1.07's own frame on all 27 retail golden states (rows 0 to 145, index and
    ///     colors), each built from the row's explicit inputs over the install's files (through the world sky's loader,
    ///     loose first, then GLOBAL.BSA) and ACD.EXE's tables: the default moment at Solitude, Senchal, North Point (seed 0),
    ///     Stormhold, Markgran Forest (VOLCANO2), Tear (VOLCANO3), Gilane (desert) and Hegathe at the headings that show their
    ///     sky objects, plus night, dawn, dusk, morning, overcast, rain, fog and date-0 states.
    /// </summary>
    [Fact]
    public void GoldenStates_MatchAcdExe()
    {
        var root = RequireRoot();
        var tables = ReadTables(root, ArenaWorldGenerator.CdExecutableName);
        Assert.NotNull(tables);
        using var library = ArenaLevelLibrary.Open(ArchiveReader.Opener, root);
        var sky = new ArenaWorldSky();
        var rows = ArenaSkyTestData.GoldenRows().Where(static row => row.Set == "retail").ToList();
        Assert.Equal(27, rows.Count);
        foreach (var row in rows)
        {
            var (renderer, reason) = sky.Load(library, tables, null, ArenaSkyTestData.State(row));
            Assert.True(renderer is not null, row.Name + ": " + reason);

            var frame = renderer.NativeFrame(row.Heading);

            Assert.Equal(row.LightRow, renderer.LightRow);
            Assert.True(row.IndexDigest == ArenaSkyTestData.IndexSha256(frame), row.Name + ": index");
            Assert.True(row.RgbDigest == ArenaSkyTestData.RgbSha256(frame.AsSpan(0, ArenaSkyTestData.GoldenBytes),
                renderer.Colors), row.Name + ": colors");
        }
    }

    /// <summary>
    ///     BMT's DFA decoder equals the game's 0000:5656 on every frame of the retail MOON01, MOON02 and VOLCANO2 (design D5,
    ///     review check R2): the SHA-256 of every frame's palette indices concatenated in frame order (review R-9).
    /// </summary>
    [Fact]
    public void DfaFrames_EqualTheGamesDecoder()
    {
        var root = RequireRoot();
        using var library = ArenaLevelLibrary.Open(ArchiveReader.Opener, root);

        Assert.Equal("036f3ebfd5592ea671cb797f24da1750db50eccd486d1f2ad3eee2bbcb3593eb", FramesSha256(library, "MOON01.DFA"));
        Assert.Equal("2d125661be9a07129045dbceefe72102d8e6cfc37aaa1a4b2bd5aec4f1d221dc", FramesSha256(library, "MOON02.DFA"));
        Assert.Equal("1f4eca866225904f8a879e78700ee5e803b433a266cf45577c64a6ea45503448",
            FramesSha256(library, "VOLCANO2.DFA"));
    }

    private static string RequireRoot()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.Classics.Arena();
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("The Elder Scrolls: Arena"));
        Assert.SkipWhen(!File.Exists(Path.Combine(root, ArenaLevelLibrary.GlobalArchiveName)),
            RealAssetPaths.SkipMessage("GLOBAL.BSA"));
        return root;
    }

    private static ArenaSkyTables? ReadTables(string root, string executable)
    {
        var path = Path.Combine(root, executable);
        if (!File.Exists(path))
        {
            return null;
        }

        return ArenaSkyTables.Read(ArenaExeUnpacker.UnpackExecutable(File.ReadAllBytes(path), executable));
    }

    private static string SineSha256(ArenaSkyTables tables)
    {
        return Convert.ToHexStringLower(SHA256.HashData(tables.Sine.SelectMany(static word => BitConverter.GetBytes(word))
            .ToArray()));
    }

    private static string FramesSha256(ArenaLevelLibrary library, string name)
    {
        var bytes = library.ReadFile(name, out _);
        Assert.NotNull(bytes);
        return Convert.ToHexStringLower(SHA256.HashData(ArenaDfaDecoder.Decode(bytes)
            .SelectMany(static frame => frame.Indices).ToArray()));
    }
}
