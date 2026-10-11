using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.BrotherhoodOfSteel;

/// <summary>
///     Synthetic vectors for <see cref="BosLevelLocator" /> and <see cref="BosLevelLongName" /> (implementation plan S1):
///     a level found by its directory ignoring case, its long name accepted only by both hashes, its pack found by the
///     long name or else by the world's own cell table, a level without a world refused with the console named from
///     content, and a master table told apart from a level.
/// </summary>
public sealed class BosLevelLocatorTests
{
    [Theory]
    [InlineData(BosPlatform.Ps2, "DATA", "C1")]
    [InlineData(BosPlatform.Xbox, "resx", "c1")]
    internal void Levels_AreFoundByDirectoryAndCodeIgnoringCase(BosPlatform platform, string root, string chapter)
    {
        var tree = BosLevelFixture.Build(platform);
        tree.Files[$"{root}/ALL.DDF"] = BosLevelFixture.DataFile();
        tree.Files[$"{root}/{chapter}/{BosLevelFixture.Code}/NOTSAME.DDF"] = [];

        var locator = new BosLevelLocator(tree);

        var level = Assert.Single(locator.Levels);
        Assert.Equal((root, chapter, BosLevelFixture.Code), (level.DataRoot, level.Chapter, level.Code));
        Assert.Equal($"{root}/{chapter}/{BosLevelFixture.Code}", level.DirectoryPath);
        Assert.NotNull(locator.Resolve($"{root}/{chapter}/{BosLevelFixture.Code}/syn_1a_t.clp"));
    }

    [Theory]
    [InlineData(BosPlatform.Ps2)]
    [InlineData(BosPlatform.Xbox)]
    internal void TryLoad_VerifiesTheLongNameByBothHashesAndFindsThePackByIt(BosPlatform platform)
    {
        var locator = new BosLevelLocator(BosLevelFixture.Build(platform));

        Assert.True(locator.TryLoad(Assert.Single(locator.Levels), out var level, out var reason), reason);

        Assert.Equal(platform, level.Platform);
        Assert.Equal(BosLevelFixture.LongName, level.LongName);
        Assert.Equal(BosLevelPackSource.LongName, level.PackSource);
        Assert.Equal(BosAssetHash.Compute("synth_1a.tex"), level.TexturePack?.Tag);
        Assert.Equal(BosLevelFixture.LevelKey, level.Record.Key);
        Assert.Equal([BosLevelFixture.WeaponKey, BosLevelFixture.ItemKey], level.Record.Tail);
        Assert.EndsWith($"{BosLevelFixture.Code}{(platform == BosPlatform.Xbox ? ".clp" : ".CLP")}",
            level.WorldClumpPath, StringComparison.Ordinal);
        foreach (var slot in new[]
                 {
                     BosLevelRecord.WorldSlot, BosLevelRecord.PlacementSlot, BosLevelRecord.ScriptSlot,
                     BosLevelRecord.VoiceDirectorySlot, BosLevelRecord.WaterTextureSlot
                 })
        {
            Assert.Equal(level.WorldClumpPath, level.Slots[slot].ClumpPath);
        }

        Assert.Equal(3, level.World.Elements.Count);
        Assert.True(level.World.Census.IsClean);
        Assert.Empty(level.Diagnostics);
    }

    [Fact]
    public void IsLongName_NeedsBothHashes()
    {
        var tree = BosLevelFixture.Build(BosPlatform.Ps2);
        var texture = BosClumpFile.Parse(tree.Files[$"DATA/C1/{BosLevelFixture.Code}/{BosLevelFixture.Code}_T.CLP"],
            "SYN_1A_T.CLP");
        var key = BosLevelFixture.LevelKey;

        Assert.True(BosLevelLongName.IsLongName(BosLevelFixture.LongName, key, texture));

        // ⛔ The directory code is not the long name: neither hash matches it.
        Assert.False(BosLevelLongName.IsLongName(BosLevelFixture.Code, key, texture));

        // The asset hash lower-cases, the name hash does not: "synth_1a" names the pack but not the record.
        Assert.True(texture.TryFind(BosLevelLongName.PackKey("synth_1a"), out _));
        Assert.False(BosLevelLongName.IsLongName("synth_1a", key, texture));

        // And the right name without its pack fails the second hash.
        var noPack = BosClumpFile.Parse(
            BosClumpFixture.Build(4096, [new BosClumpFixture.Entry(BosAssetHash.Compute("synth_1a.hsh"), [1])]),
            "SYN_1A_T.CLP");
        Assert.False(BosLevelLongName.IsLongName(BosLevelFixture.LongName, key, noPack));
    }

    [Fact]
    public void Candidates_TryTheTextureClumpStemsBeforeTheKnownNamesAndTheCode()
    {
        var texture = BosClumpFile.Parse(
            BosClumpFixture.Build(4096, [new BosClumpFixture.Entry(1, [1])], "carb_1a.vat\0ets/levels/CARB_1a/CARB_1a.vat"),
            "CRB_1A_T.CLP");

        var candidates = BosLevelLongName.Candidates(texture, "CRB_1A");

        Assert.Equal(["carb_1a", "CARB_1a", "CARB_1A"], candidates.Take(3));
        Assert.Contains("CRATER_1", candidates);
        Assert.Equal("crb_1a", candidates[^1]);
        Assert.Equal("CARB_1a", BosLevelLongName.Stem("ets/levels/CARB_1a/CARB_1a.vat"));
    }

    [Fact]
    public void TryLoad_LocatesThePackByTheCellTableWhenNoNameVerifies()
    {
        // The _T strings name nothing, so no candidate verifies; the pack is then the one section whose length is
        // the furthest chunk end of the world's own cell table (2,048 + 4,096 bytes).
        var tree = BosLevelFixture.Build(BosPlatform.Ps2, new BosLevelFixture.Options { TextureStrings = "nothing.vat" });
        var locator = new BosLevelLocator(tree);

        Assert.True(locator.TryLoad(Assert.Single(locator.Levels), out var level, out var reason), reason);

        Assert.Null(level.LongName);
        Assert.Equal(BosLevelPackSource.CellTable, level.PackSource);
        Assert.Equal(BosAssetHash.Compute("synth_1a.tex"), level.TexturePack?.Tag);
        Assert.Contains(level.Diagnostics, d => d.Contains("cell table", StringComparison.Ordinal));
    }

    [Fact]
    public void TryLoad_LeavesThePackUnlocatedWhenTheCellTableMatchesTwoSections()
    {
        // ⛔ Control for the fallback: a second section of the pack's length makes the rule ambiguous, and an
        // ambiguous match is reported, never guessed.
        var tree = BosLevelFixture.Build(BosPlatform.Ps2,
            new BosLevelFixture.Options { TextureStrings = "nothing.vat", SecondPackSizedSection = true });
        var locator = new BosLevelLocator(tree);

        Assert.True(locator.TryLoad(Assert.Single(locator.Levels), out var level, out var reason), reason);

        Assert.Equal(BosLevelPackSource.None, level.PackSource);
        Assert.Null(level.TexturePack);
        Assert.Contains(level.Diagnostics, d => d.Contains("2 sections", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(BosPlatform.Ps2, "the PS2 disc ships no world for SYN_1A")]
    [InlineData(BosPlatform.Xbox, "the Xbox disc ships no world for SYN_1A")]
    internal void TryLoad_RefusesALevelWhoseDiscShipsNoWorld(BosPlatform platform, string expected)
    {
        // As the Xbox disc does for LAB_2b. With no world to read, the console comes from the water texture's format.
        var tree = BosLevelFixture.Build(platform, new BosLevelFixture.Options { WithWorld = false });
        var locator = new BosLevelLocator(tree);

        Assert.False(locator.TryLoad(Assert.Single(locator.Levels), out _, out var reason));
        Assert.Contains(expected, reason, StringComparison.Ordinal);
    }

    [Fact]
    public void TryReadLevelRecord_TellsAMasterTableAndAFileWithoutALevelFromALevel()
    {
        var master = BosLevelFixture.DataFile(
            BosLevelFixture.Record(BosLevelFixture.LevelRecord(1, [])),
            BosLevelFixture.Record(BosLevelFixture.LevelRecord(2, [])));
        Assert.False(BosLevelLocator.TryReadLevelRecord(master, "ALL.DDF", out _, out var masterReason));
        Assert.Contains("master table, not a level (2 level records", masterReason, StringComparison.Ordinal);

        var none = BosLevelFixture.DataFile(BosLevelFixture.Record(BosLevelFixture.Plain(2, 7, 24)));
        Assert.False(BosLevelLocator.TryReadLevelRecord(none, "ITEMS.DDF", out _, out var noneReason));
        Assert.Contains("no level record", noneReason, StringComparison.Ordinal);

        var one = BosLevelFixture.DataFile(BosLevelFixture.Record(BosLevelFixture.LevelRecord(3, [])));
        Assert.True(BosLevelLocator.TryReadLevelRecord(one, "LEVEL.DDF", out var record, out var reason), reason);
        Assert.Equal(3u, record.Key);
    }
}
