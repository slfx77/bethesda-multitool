using BethesdaMultitool.Core.Formats.Redguard;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Redguard;

public sealed class RedguardAnimationGroupNamesTests
{
    private const string Definitions = """
        ; attributes: another auto block, not read strictly
        auto
        	attr_active
        	attr_free form, not one entry
        endauto
        ; animation groups
        auto
        ; idles
        	anim_panic
        	anim_idle1		; the first idle
        	first_land_group
        	anim_land = first_land_group
        	anim_draw_sword
        	anim_fight_forward = anim_draw_sword
        	number_anim_groups
        endauto
        """;

    [Fact]
    public void BareEntriesCountFromZeroAndAliasesTakeNoNumber()
    {
        var names = RedguardAnimationGroupNames.Parse(Definitions);
        Assert.Equal(4, names.Count);
        Assert.True(names.TryGetId("anim_panic", out var panic));
        Assert.True(names.TryGetId("anim_land", out var land));
        Assert.True(names.TryGetId("anim_draw_sword", out var draw));
        Assert.True(names.TryGetId("anim_fight_forward", out var forward));
        Assert.Equal((0, 2, 3, 3), ((int)panic, (int)land, (int)draw, (int)forward));
        Assert.False(names.TryGetId("attr_active", out _));
    }

    [Fact]
    public void AGroupIsShownByItsFirstAnimName()
    {
        var names = RedguardAnimationGroupNames.Parse(Definitions);
        Assert.True(names.TryGetName(2, out var land));
        Assert.Equal("anim_land", land);
        Assert.True(names.TryGetName(3, out var draw));
        Assert.Equal("anim_draw_sword", draw);
        Assert.False(names.TryGetName(4, out _));
        Assert.False(names.TryGetName(-1, out _));
    }

    [Theory]
    [InlineData("auto\n anim_a\n anim_b = anim_missing\n number_anim_groups\nendauto\n", "no earlier entry")]
    [InlineData("auto\n anim_a\n anim_a\n number_anim_groups\nendauto\n", "defined twice")]
    [InlineData("auto\n anim_a\n anim_b\nendauto\n", "no auto block")]
    [InlineData("auto\n anim_a\n number_anim_groups = anim_a\nendauto\n", "numbers 1 groups")]
    public void MalformedAnimationBlocksAreRefused(string text, string reason)
    {
        var error = Assert.Throws<InvalidDataException>(() => RedguardAnimationGroupNames.Parse(text));
        Assert.Contains(reason, error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AnAbsentFileStatesWhy()
    {
        var root = Directory.CreateTempSubdirectory("bmt-rg-groups-");
        try
        {
            Assert.Null(RedguardAnimationGroupNames.Load(root.FullName, out var reason));
            Assert.Contains(RedguardAnimationGroupNames.RelativePath, reason, StringComparison.Ordinal);
            Directory.CreateDirectory(Path.Combine(root.FullName, "soup386"));
            File.WriteAllText(Path.Combine(root.FullName, "soup386", "SOUP386.DEF"), Definitions);
            var names = RedguardAnimationGroupNames.Load(root.FullName, out reason);
            Assert.Null(reason);
            Assert.Equal(4, Assert.IsType<RedguardAnimationGroupNames>(names).Count);
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    [Fact]
    [Trait("Category", TestCategories.BucketB)]
    public void RetailNamesEveryGroupTheActorsOwnAndTheSwordGroups()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.Classics.Redguard();
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("Redguard"));
        var loaded = RedguardAnimationGroupNames.Load(root, out var reason);
        Assert.True(loaded is not null, reason);
        var names = Assert.IsType<RedguardAnimationGroupNames>(loaded);
        Assert.Equal(169, names.Count);
        Assert.True(names.TryGetId("anim_draw_sword", out var draw));
        Assert.True(names.TryGetId("anim_sheath_sword", out var sheath));
        Assert.True(names.TryGetId("anim_talk1", out var talk));
        Assert.Equal((91, 129, 153), ((int)draw, (int)sheath, (int)talk));

        var maps = Directory.GetFiles(Path.Combine(root, "maps"), "*.RGM");
        Assert.NotEmpty(maps);
        foreach (var path in maps)
        {
            var map = RedguardRgmFile.Parse(File.ReadAllBytes(path), Path.GetFileName(path));
            foreach (var actor in map.Animations.Objects)
            {
                Assert.All(actor.Groups, group => Assert.True(names.TryGetName(group.Id, out _),
                    $"{Path.GetFileName(path)} {actor.Label}: group {group.Id} has no name"));
            }
        }

        var island = RedguardRgmFile.Parse(File.ReadAllBytes(Path.Combine(root, "maps", "ISLAND.RGM")), "ISLAND.RGM");
        Assert.Contains(island.Animations.Find("CYRUS")!.Groups, group => group.Id == draw);
        Assert.Contains(island.Animations.Find("GUARD01")!.Groups, group => group.Id == sheath);
        Assert.DoesNotContain(island.Animations.Find("BULL")!.Groups, group => group.Id == draw || group.Id == talk);
    }

    [Fact]
    [Trait("Category", TestCategories.BucketB)]
    public void TheDemoShipsTheSameNamesAndArmedActors()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        const string common = @"Builds\The Elder Scrolls Adventures - Redguard (1998-11-25, PC - Demo)\Game\Common_Files";
        var map = RealAssetPaths.SampleFile(common + @"\maps\ISLAND.RGM");
        Assert.SkipWhen(map is null, RealAssetPaths.SkipMessage("Redguard demo (1998-11-25)"));
        var names = RedguardAnimationGroupNames.Load(Path.GetDirectoryName(Path.GetDirectoryName(map))!, out var reason);
        Assert.True(names is not null, reason);
        Assert.True(names.TryGetId("anim_draw_sword", out var draw));
        var island = RedguardRgmFile.Parse(File.ReadAllBytes(map), "ISLAND.RGM");
        string[] armed = ["CYRUS", "GUARD01", "BRENNAN", "THUGIS1"];
        Assert.All(armed, label => Assert.Contains(island.Animations.Find(label)!.Groups, group => group.Id == draw));
    }
}
