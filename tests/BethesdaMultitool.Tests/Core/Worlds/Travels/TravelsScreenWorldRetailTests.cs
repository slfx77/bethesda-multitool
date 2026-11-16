using System.Globalization;
using System.Numerics;
using System.Security.Cryptography;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Worlds.Travels;
using BethesdaMultitool.Tests.Core.Formats.Travels.View;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Travels;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of the game's screen computed in Core (<see cref="TravelsScreenWorld" />)
///     on the retail JARs, which <c>RealAssetPaths.Travels</c> resolves under <c>Sample/Builds</c>.
/// </summary>
/// <remarks>
///     <para>
///         <b>Consistency checks.</b> <see cref="RetailScreens_WithoutObjects_EqualTheCapturedFrames" /> holds the
///         moved path to the compositor's own retail digests (<c>TravelsViewRetailTests</c>' tables, never copied): it
///         shows that the move kept the picture, not anything new about the games, whose frames those digests were
///         compared with (TRAVELS-3D emulator/COMPARE-VIEW.md).
///     </para>
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class TravelsScreenWorldRetailTests
{
    /// <summary>
    ///     A consistency check: at every captured position (Dawnstar 20, Stormhold 21), the picture without objects has
    ///     the SHA-256 of the whole view area that <c>TravelsViewRetailTests.RetailViews_EqualTheCapturedFrames</c>
    ///     pins for the compositor. The player's cell is still checked on the object grid, which the export with
    ///     objects passed at every one of these positions (<c>TravelsViewObjectRetailTests</c>). Control: a Compose
    ///     that ignored the facing fails at the start cells facing east. A Compose bound to the object sampler would
    ///     not fail here (no object stands in these views).
    /// </summary>
    /// <param name="dawnstar">The game.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RetailScreens_WithoutObjects_EqualTheCapturedFrames(bool dawnstar)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var jar = Jar(dawnstar);
        Assert.SkipWhen(jar is null, RealAssetPaths.SkipMessage(What(dawnstar)));
        var token = TestContext.Current.CancellationToken;
        var world = TravelsScreenWorld.Open(Game(dawnstar), jar, token);
        var positions = TravelsViewRetailTests.StormholdViews;
        if (dawnstar)
        {
            positions = TravelsViewRetailTests.DawnstarViews;
        }

        var failures = new List<string>();
        foreach (var captured in positions)
        {
            var frame = world.Compose(captured.Map, captured.X, captured.Y, captured.Facing, false, token);
            var full = Convert.ToHexStringLower(SHA256.HashData(frame.Rgba.Span));
            if (!string.Equals(captured.Full, full, StringComparison.Ordinal))
            {
                failures.Add(string.Create(CultureInfo.InvariantCulture,
                    $"map {captured.Map}, cell ({captured.X}, {captured.Y}), facing {captured.Facing}: the picture's " +
                    $"SHA-256 is {full}, the compositor's {captured.Full}."));
            }
        }

        if (failures.Count > 0)
        {
            Assert.Fail(string.Join(Environment.NewLine, failures));
        }
    }

    /// <summary>
    ///     An eye at the middle of the hub's start cell, the cell the scene starts in
    ///     (<c>TravelsWorldSceneRetailTests</c>: Stormhold's camp (9, 10) facing north, its middle (2520, 112, 2664);
    ///     Dawnstar's town (9, 9), its middle (2520, 107.333, 2520); the hub at layout (8, 8)), is in that cell and
    ///     facing: u = floor(2520 / 144) = 17, the hub's column 9; v = floor(2664 / 144) = 18, row 10, or
    ///     floor(2520 / 144) = 17, row 9. Control: a rule that swapped X and Z would give (10, 9) for Stormhold.
    /// </summary>
    /// <param name="dawnstar">The game.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RetailHubStart_IsLocatedWhereTheSceneStarts(bool dawnstar)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var jar = Jar(dawnstar);
        Assert.SkipWhen(jar is null, RealAssetPaths.SkipMessage(What(dawnstar)));
        var world = TravelsScreenWorld.Open(Game(dawnstar), jar, TestContext.Current.CancellationToken);
        var eye = new Vector3(2520, 112, 2664);
        var expected = new TravelsScreenPlace(1, 9, 10, 1);
        if (dawnstar)
        {
            eye = new Vector3(2520, 107.333f, 2520);
            expected = new TravelsScreenPlace(1, 9, 9, 1);
        }

        Assert.Equal<TravelsScreenPlace?>(expected, world.Locate(1, eye, -Vector3.UnitZ));
    }

    /// <summary>The retail JAR of a game, or null.</summary>
    private static string? Jar(bool dawnstar)
    {
        if (dawnstar)
        {
            return RealAssetPaths.Travels.DawnstarJar();
        }

        return RealAssetPaths.Travels.StormholdJar();
    }

    /// <summary>The fixture's name for the skip message.</summary>
    private static string What(bool dawnstar)
    {
        if (dawnstar)
        {
            return "TES Travels: Dawnstar";
        }

        return "TES Travels: Stormhold";
    }

    /// <summary>The game.</summary>
    private static BethesdaGame Game(bool dawnstar)
    {
        if (dawnstar)
        {
            return BethesdaGame.Dawnstar;
        }

        return BethesdaGame.Stormhold;
    }
}
