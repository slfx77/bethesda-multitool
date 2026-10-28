using BethesdaMultitool.Core.Formats.Battlespire;
using BethesdaMultitool.Core.Worlds.Battlespire;
using Xunit;
using static BethesdaMultitool.Tests.Core.Worlds.Battlespire.BattlespireEnvironmentTestData;

namespace BethesdaMultitool.Tests.Core.Worlds.Battlespire;

/// <summary>
///     The environment loader (<see cref="BattlespireWorldEnvironment" />) over files a test serves by name, the findfirst
///     patterns answered by the first entry in order as BSI.BSA answers them: every input present draws everything; a
///     missing, unreadable or malformed input declines its element only (review finding R-5), and with no element left the
///     loader gives no background and the reason, so the scene keeps its solid clear.
/// </summary>
public sealed class BattlespireWorldEnvironmentTests
{
    /// <summary>
    ///     ⚑ With every file present the line draws its sky, its water and the under-water state; the sky is the FIRST entry
    ///     GAME.EXE's findfirst SKY1*.BSI matches, SKY1X.BSI, listed before SKY1.BSI. ⛔ Near miss: the exact-name rule, which
    ///     would take SKY1.BSI.
    /// </summary>
    [Fact]
    public async Task EveryInput_DrawsEverything_FromTheFirstPrefixEntry()
    {
        var (background, reason) = await new BattlespireWorldEnvironment().LoadAsync(Settings(3, LakeWater),
            Files(All()), TestContext.Current.CancellationToken);

        Assert.Null(reason);
        Assert.NotNull(background);
        var renderer = background.Renderer;
        Assert.True(renderer.DrawsSky);
        Assert.True(renderer.DrawsWater);
        Assert.True(renderer.ModelsUnderWater);
        Assert.Empty(renderer.Reasons);
        var sky = renderer.Sky;
        var water = renderer.Water;
        Assert.NotNull(sky);
        Assert.NotNull(water);
        Assert.Equal("SKY1X.BSI", sky.EntryName);
        Assert.NotEqual("SKY1.BSI", sky.EntryName);
        Assert.Equal(SkyFrame(), sky.Frames[0]);
        Assert.Equal((142, 8, 1), (water.Period, water.Frames.Count, water.TintIndex));
        Assert.NotNull(renderer.Tint);
        Assert.NotNull(renderer.UnderWaterHaze);
    }

    /// <summary>⚑ Without HAZE.666 the sky and the water still draw; only the under-water state is declined, with its reason.</summary>
    [Fact]
    public async Task MissingHaze666_DeclinesOnlyTheUnderWaterState()
    {
        var (background, reason) = await new BattlespireWorldEnvironment().LoadAsync(Settings(3, LakeWater),
            Files(All().Where(static file => file.Name != "HAZE.666").ToArray()), TestContext.Current.CancellationToken);

        Assert.Null(reason);
        Assert.NotNull(background);
        Assert.True(background.Renderer.DrawsSky);
        Assert.True(background.Renderer.DrawsWater);
        Assert.False(background.Renderer.ModelsUnderWater);
        Assert.Contains("under water: the install holds no HAZE.666", background.Renderer.Reasons);
    }

    /// <summary>⚑ Without WATER2 the sky still draws; the water is declined with its reason.</summary>
    [Fact]
    public async Task MissingWater2_DeclinesOnlyTheWater()
    {
        var (background, _) = await new BattlespireWorldEnvironment().LoadAsync(Settings(3, LakeWater),
            Files(All().Where(static file => file.Name != "WATER2.BSI").ToArray()), TestContext.Current.CancellationToken);

        Assert.NotNull(background);
        Assert.True(background.Renderer.DrawsSky);
        Assert.False(background.Renderer.DrawsWater);
        Assert.Contains("the water plane: the install holds no WATER2*.BSI", background.Renderer.Reasons);
        Assert.Contains("Not drawn: ", background.Renderer.Summary(), StringComparison.Ordinal);
    }

    /// <summary>
    ///     ⚑ A truncated sky BSI (its DATA chunk cut, which BsiFile refuses with InvalidDataException) declines the sky with
    ///     the parser's reason and leaves the water drawn; the load does not throw. ⛔ Near miss: an uncaught parse error,
    ///     which would fail the whole scene where the level used to open on its clear.
    /// </summary>
    [Fact]
    public async Task MalformedSky_DeclinesOnlyTheSky()
    {
        var sky = SkyBsi();
        var files = All().Select(file => file.Name == "SKY1X.BSI" ? (file.Name, sky[..(sky.Length / 2)]) : file)
            .ToArray();
        Assert.Throws<InvalidDataException>(() => BsiFile.Parse(sky[..(sky.Length / 2)], "SKY1X.BSI"));

        var (background, _) = await new BattlespireWorldEnvironment().LoadAsync(Settings(3, LakeWater), Files(files),
            TestContext.Current.CancellationToken);

        Assert.NotNull(background);
        Assert.False(background.Renderer.DrawsSky);
        Assert.True(background.Renderer.DrawsWater);
        Assert.Contains(background.Renderer.Reasons,
            static reason => reason.StartsWith("the sky sheet: SKY1X.BSI does not read: ", StringComparison.Ordinal));
    }

    /// <summary>
    ///     ⚑ A 12,287-byte HAZE.555 is no table: both elements need the line's haze, so no background is left and the reason
    ///     names the length; a reader that throws an I/O error is a reason too, never an exception.
    /// </summary>
    [Fact]
    public async Task ShortLineHaze_OrAnIoError_LeavesTheSolidClear()
    {
        var files = All().Select(static file => file.Name == "HAZE.555" ? (file.Name, new byte[12_287]) : file).ToArray();
        var token = TestContext.Current.CancellationToken;

        var (background, reason) = await new BattlespireWorldEnvironment().LoadAsync(Settings(3, LakeWater),
            Files(files), token);
        var (broken, brokenReason) = await new BattlespireWorldEnvironment().LoadAsync(Settings(3, LakeWater),
            static (_, _) => throw new IOException("the disk is gone"), token);

        Assert.Null(background);
        Assert.Contains("HAZE.555 is 12,287 bytes; GAME.EXE reads a 12,288-byte table", reason, StringComparison.Ordinal);
        Assert.Null(broken);
        Assert.Contains("does not read: the disk is gone", brokenReason, StringComparison.Ordinal);
    }

    /// <summary>
    ///     A line with neither element loads nothing and reads no file; each file is read once until <c>Clear</c>.
    /// </summary>
    [Fact]
    public async Task Loader_ReadsEachFileOnce_AndNothingForALineWithoutAnEnvironment()
    {
        var reads = 0;
        var files = Files(All());
        var environment = new BattlespireWorldEnvironment();
        var token = TestContext.Current.CancellationToken;
        ValueTask<(byte[]? Bytes, string? Name, string? Reason)> Counting(string name, CancellationToken cancel)
        {
            reads++;
            return files(name, cancel);
        }

        var (none, noneReason) = await environment.LoadAsync(Settings(1, null), Counting, token);
        Assert.Null(none);
        Assert.Null(noneReason);
        Assert.Equal(0, reads);
        await environment.LoadAsync(Settings(3, LakeWater), Counting, token);
        var first = reads;
        await environment.LoadAsync(Settings(3, LakeWater), Counting, token);
        Assert.Equal(5, first);
        Assert.Equal(first, reads);
        environment.Clear();
        await environment.LoadAsync(Settings(3, LakeWater), Counting, token);
        Assert.Equal(2 * first, reads);
    }

    /// <summary>Every file the line reads, in the order an install lists them (SKY1X.BSI before SKY1.BSI).</summary>
    private static (string Name, byte[] Bytes)[] All()
    {
        return
        [
            ("WALL.BSI", new byte[16]), ("SKY1X.BSI", SkyBsi()), ("SKY1.BSI", UniformSkyBsi()), ("WATER2.BSI", WaterBsi()),
            ("HAZE.555", LineHazeBytes()), ("HAZE.666", UnderHazeBytes()), ("water.001", TintBytes())
        ];
    }

    /// <summary>
    ///     Serves files by name without regard to case, and a findfirst pattern by the first file in order it matches
    ///     (<see cref="BattlespireBsiLookup.Matches" />), as the classic companions answer them.
    /// </summary>
    private static Func<string, CancellationToken, ValueTask<(byte[]? Bytes, string? Name, string? Reason)>> Files(
        (string Name, byte[] Bytes)[] files)
    {
        return (request, token) =>
        {
            token.ThrowIfCancellationRequested();
            var pattern = BattlespireBsiLookup.IsPattern(request);
            foreach (var (name, bytes) in files)
            {
                if (pattern
                        ? BattlespireBsiLookup.Matches(request, name)
                        : string.Equals(name, request, StringComparison.OrdinalIgnoreCase))
                {
                    return ValueTask.FromResult<(byte[]?, string?, string?)>((bytes, name, null));
                }
            }

            return ValueTask.FromResult<(byte[]?, string?, string?)>((null, null, "the install holds no " + request));
        };
    }
}
