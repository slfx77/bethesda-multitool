using BethesdaMultitool.Core.Worlds.Battlespire;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Battlespire;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of GAME.EXE's start drop on the retail Steam install: the seven levels LoadMap
///     starts a single-player game in (LEVELS.TXT l1 l3 l2 l4 l5 l6 l8), through the world source's own path (the LoadMap
///     marker, the scene reader's composition read for inspection, <see cref="BattlespireStartDrop" />).
/// </summary>
/// <remarks>
///     <para>
///         Two oracles, neither BMT's C#. GAME.EXE's own feet: the verifier ran the shipped LoadMap world under unicorn with
///         the game's control word 0x0C7F (<c>TestOutput/game-exe-walk-re-20261010-verify/receipts/v03_start_drop.json</c>,
///         <c>game_sp</c>): drops 61, 55, 33, 108, 63, 42 and 80 for L1, L2, L3, L4, L5, L6 and L8, L5 from its user marker
///         IDNB 635 (its first start marker, IDNB 518, would drop 78). And the exact rule, computed in rational arithmetic by
///         this package's <c>scripts/bs_drop_oracle.py</c> with the verifier's own BS6 and .3D readers
///         (<c>receipts/bs_drop_oracle.json</c>): 61, 56, 33, 108, 63, 42 and 79.
///     </para>
///     <para>
///         BMT truncates the exact height, so its drops are the exact rule's; GAME.EXE truncates a float32 value that its
///         chop arithmetic lands just short of a whole-unit floor on L2 (52) and L8 (-256), one unit toward zero. The exact
///         pins therefore check BMT, and the game's figures within one unit check the rule; the near misses (the feet at the
///         marker, drop 0; the eye at the marker, BMT before; L5's first start marker) fail both.
///     </para>
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class BattlespireStartDropRetailTests
{
    /// <summary>
    ///     A level opens at its LoadMap marker (IDNB, rule) with the feet dropped by the exact rule's figure onto a placed
    ///     surface (a hit, never the marker's own y), within one unit of GAME.EXE's drop, and the eye 72 above the feet; L5's
    ///     marker is the user marker its STRU record names (value 0), not its first start marker IDNB 518, and L6's first
    ///     start marker carries a record holding 0 too.
    /// </summary>
    /// <param name="level">The level's stem.</param>
    /// <param name="idnb">The LoadMap marker's IDNB.</param>
    /// <param name="kind">The rule that chose it.</param>
    /// <param name="drop">The exact rule's drop below the marker, in world units.</param>
    /// <param name="gameDrop">GAME.EXE's drop (the verifier's emulation).</param>
    /// <param name="recordValue">The STRU record's value that names the marker, or -1 for none.</param>
    [Theory]
    [InlineData("L1", 561, BattlespireWorldStartKind.Start, 61, 61, -1)]
    [InlineData("L2", 470, BattlespireWorldStartKind.Start, 56, 55, -1)]
    [InlineData("L3", 607, BattlespireWorldStartKind.Start, 33, 33, -1)]
    [InlineData("L4", 640, BattlespireWorldStartKind.Start, 108, 108, -1)]
    [InlineData("L5", 635, BattlespireWorldStartKind.Record, 63, 63, 0)]
    [InlineData("L6", 1007, BattlespireWorldStartKind.Start, 42, 42, 0)]
    [InlineData("L8", 267, BattlespireWorldStartKind.Start, 79, 80, -1)]
    internal async Task SinglePlayerStart_DropsAsGameExe(string level, int idnb, BattlespireWorldStartKind kind,
        int drop, int gameDrop, int recordValue)
    {
        await using var source = OpenRetail();
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);
        Assert.True(catalog.TryGetEntry("battlespire/level/" + level, out var entry));

        var scene = await source.LoadSceneAsync(entry, token);

        Assert.NotNull(scene);
        var start = scene.Start;
        var flats = scene.Level.File.Flats;
        var dropped = start.Height - start.FeetHeight;
        Assert.Equal(kind, start.Kind);
        Assert.Equal(idnb, flats[start.FlatOrdinal].Id);
        Assert.True(start.Drop is { Hit: true });
        Assert.Equal(drop, dropped);
        Assert.InRange(dropped - gameDrop, -1, 1);
        Assert.Equal(recordValue < 0 ? (int?)null : recordValue, start.RecordValue);
        var pose = scene.Document.StartPose;
        Assert.NotNull(pose);
        Assert.Equal((float)((start.FeetHeight + 72) * 256), pose.Position.Y);
        Assert.NotEqual((float)(start.Height * 256), pose.Position.Y);
        if (kind == BattlespireWorldStartKind.Record)
        {
            Assert.Equal(518, flats[scene.Level.FirstMarker("start")].Id);
        }
    }

    private static BattlespireWorldSource OpenRetail()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var gameData = RealAssetPaths.Classics.Battlespire();
        Assert.SkipWhen(gameData is null, RealAssetPaths.SkipMessage("An Elder Scrolls Legend: Battlespire"));
        Assert.SkipWhen(!File.Exists(Path.Combine(gameData, "BS6.BSA")), RealAssetPaths.SkipMessage("BS6.BSA"));
        return BattlespireWorldSource.Open(gameData);
    }
}
