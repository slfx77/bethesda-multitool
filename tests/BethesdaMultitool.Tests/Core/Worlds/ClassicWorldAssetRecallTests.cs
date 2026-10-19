using BethesdaMultitool.Core.Worlds;
using Slfx77.Multitool.Core.Worlds;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds;

/// <summary>
///     The recall and precision checker the corpus measurement uses (assets preview rework, design 11.2), on one synthetic
///     catalog per family: a top-level entry that stands for a file and that no leaf names fails; the child forms no file
///     stands for are counted and never fail; an entry whose file sits in an opaque nested archive is expected, not failed.
///     Each case has its control: the same catalog with the entry named passes.
/// </summary>
public sealed class ClassicWorldAssetRecallTests
{
    /// <summary>A recall predicate that expects no miss: a directory install.</summary>
    private static readonly Func<WorldEntry, bool> NothingExpected = static _ => false;

    /// <summary>
    ///     Every family's file-backed form fails recall when no leaf names it and passes when one does. ⛔ Control: the same
    ///     entry, named, is recalled.
    /// </summary>
    /// <param name="entryId">A top-level file-backed entry.</param>
    [Theory]
    [InlineData("arena/mif/IMPERIAL.MIF")]
    [InlineData("arena/rmd/WILD010.RMD")]
    [InlineData("battlespire/level/L1")]
    [InlineData("bos/level/data/c1/bar")]
    [InlineData("daggerfall/world")]
    [InlineData("daggerfall/region/17")]
    [InlineData("fallout/map/artemple")]
    [InlineData("oblivion-mobile/level/l01_1")]
    [InlineData("oblivion-psp/zone/rhalta_2")]
    [InlineData("redguard/map/ISLAND")]
    [InlineData("shadowkey/zone/azra")]
    [InlineData("tactics/mission/campaigns/missions/core/mission01.mis")]
    [InlineData("travels/dungeons")]
    public void ATopLevelFileBackedEntry_FailsWithoutALeafAndPassesWithOne(string entryId)
    {
        var catalog = Catalog(Entry(entryId));

        var missed = ClassicWorldAssetRecall.Check(catalog, [], NothingExpected);
        var recalled = ClassicWorldAssetRecall.Check(catalog, [entryId], NothingExpected);

        Assert.True(ClassicWorldAssetRecall.IsFileBackedForm(entryId));
        Assert.False(missed.Passed);
        Assert.Equal([entryId], missed.Failures);
        Assert.True(recalled.Passed);
        Assert.Equal(1, recalled.Recalled);
        Assert.Equal(1, recalled.TopLevelEntries);
    }

    /// <summary>
    ///     The child forms no file stands for by itself are counted under their form and never fail, nested or not.
    ///     ⛔ Control: their file-backed parent, unnamed, still fails.
    /// </summary>
    /// <param name="parentId">The file-backed entry the form belongs to, or null for a top-level form.</param>
    /// <param name="childId">The child form's identity.</param>
    /// <param name="form">The form it is counted under.</param>
    [Theory]
    [InlineData("arena/mif/IMPERIAL.MIF", "arena/mif/IMPERIAL.MIF/L00", ClassicWorldAssetRecall.ArenaMifLevel)]
    [InlineData("fallout/map/artemple", "fallout/map/artemple/elevation/1", ClassicWorldAssetRecall.FalloutElevation)]
    [InlineData("battlespire/level/L1", "battlespire/levels-txt/3", ClassicWorldAssetRecall.BattlespireLevelsTxtRow)]
    [InlineData("daggerfall/region/17", "daggerfall/location/17/4", ClassicWorldAssetRecall.DaggerfallLocation)]
    [InlineData("travels/dungeons", "travels/dungeon/12", ClassicWorldAssetRecall.TravelsDungeon)]
    [InlineData("shadowkey/zone/azra", "shadowkey/zone/azra#detail", ClassicWorldAssetRecall.OtherChild)]
    [InlineData(null, "tactics/mission/campaigns/missions/core/mission01.mis@mis-main_0.bos",
        ClassicWorldAssetRecall.TacticsShadowedCopy)]
    [InlineData(null, "battlespire/level/L1~1", ClassicWorldAssetRecall.BattlespireLaterLevel)]
    [InlineData(null, "redguard/world/2", ClassicWorldAssetRecall.RedguardWorld)]
    public void ChildForms_AreCountedAndNeverFail(string? parentId, string childId, string form)
    {
        var entries = parentId is null
            ? new[] { Entry(childId) }
            : [Entry(parentId), Entry(childId, parentId)];
        var catalog = Catalog(entries);
        var named = parentId is null ? Array.Empty<string>() : [parentId];

        var result = ClassicWorldAssetRecall.Check(catalog, named, NothingExpected);

        Assert.True(result.Passed);
        Assert.Equal(form, ClassicWorldAssetRecall.ChildForm(catalog.Entries[^1]));
        Assert.Equal(1, result.ExcludedChildForms[form]);
        if (parentId is not null)
        {
            Assert.Equal(1, result.Recalled);
            Assert.Equal(1, result.ChildEntries);
            Assert.Equal([parentId], ClassicWorldAssetRecall.Check(catalog, [], NothingExpected).Failures);
        }
    }

    /// <summary>
    ///     An entry no file stands for (a generated Arena city, an archive Tactics cannot open, a Battlespire level-shaped
    ///     entry that does not read) is only counted. ⛔ Control: an Arena map beside them, unnamed, fails.
    /// </summary>
    [Fact]
    public void EntriesOfNoFileBackedForm_AreOnlyCounted()
    {
        var catalog = Catalog(Entry("arena/city/0:3"), Entry("tactics/archive/mis-core_e.bos"),
            Entry("battlespire/bs6-entry/4"), Entry("arena/mif/START.MIF"));

        var result = ClassicWorldAssetRecall.Check(catalog, [], NothingExpected);

        Assert.Equal(3, result.OtherEntries);
        Assert.Equal(["arena/mif/START.MIF"], result.Failures);
        Assert.False(ClassicWorldAssetRecall.IsFileBackedForm("arena/city/0:3"));
        Assert.False(ClassicWorldAssetRecall.IsFileBackedForm("arena/mif/"));
    }

    /// <summary>
    ///     On an image or JAR install an entry whose only file is inside an opaque nested archive (a UMD's GR.ARC, the Arena
    ///     CD's GLOBAL.BSA) lands in the expected list, not the failures. ⛔ Control: the same miss on an install that does
    ///     not expect it fails.
    /// </summary>
    [Fact]
    public void AnEntryInsideANestedArchive_IsExpectedNotFailed()
    {
        var catalog = Catalog(Entry("oblivion-psp/zone/alpha"), Entry("oblivion-psp/zone/beta"));

        var image = ClassicWorldAssetRecall.Check(catalog, [], static entry =>
            entry.Id.StartsWith("oblivion-psp/zone/", StringComparison.Ordinal));
        var tree = ClassicWorldAssetRecall.Check(catalog, [], NothingExpected);

        Assert.True(image.Passed);
        Assert.Equal(["oblivion-psp/zone/alpha", "oblivion-psp/zone/beta"], image.ExpectedMisses);
        Assert.False(tree.Passed);
        Assert.Equal(2, tree.Failures.Count);
    }

    /// <summary>
    ///     The image and JAR rule decides entry by entry: a miss is expected only when the entry's own file is no leaf of the
    ///     tree (it sits in the archive the tree shows as one leaf). A loose START.MIF the tree shows as a leaf, missed only by
    ///     a broken mapping, fails, and so does an entry whose file cannot hide in such an archive. Names compare without
    ///     case. ⛔ Control: a rule that expects every miss of the input lets START.MIF pass.
    /// </summary>
    [Fact]
    public void TheNestedArchiveRule_DecidesEachEntryByItsOwnFile()
    {
        var catalog = Catalog(Entry("arena/mif/START.MIF"), Entry("arena/mif/IMPERIAL.MIF"), Entry("arena/rmd/WILD010.RMD"),
            Entry("oblivion-psp/zone/rhalta_2"), Entry("travels/dungeons"), Entry("battlespire/level/L1"));
        var rule = ClassicWorldAssetRecall.MissesHiddenFrom(["GLOBAL.BSA", "start.mif", "datfiles.lmp"]);

        var result = ClassicWorldAssetRecall.Check(catalog, [], rule);

        Assert.Equal(["arena/mif/START.MIF", "battlespire/level/L1"], result.Failures);
        Assert.Equal(["arena/mif/IMPERIAL.MIF", "arena/rmd/WILD010.RMD", "oblivion-psp/zone/rhalta_2", "travels/dungeons"],
            result.ExpectedMisses);
        Assert.Contains("arena/mif/START.MIF",
            ClassicWorldAssetRecall.Check(catalog, [], static _ => true).ExpectedMisses);
    }

    /// <summary>
    ///     The names an entry's own file can carry inside an opaque archive: an Arena map's file name, a PSP zone's pack member
    ///     and its June 2006 loose dictionary, the Travels tables; none for a child form or any other family.
    /// </summary>
    /// <param name="entryId">The entry identity.</param>
    /// <param name="names">The expected names, separated by '|'; empty for none.</param>
    [Theory]
    [InlineData("arena/mif/IMPERIAL.MIF", "IMPERIAL.MIF")]
    [InlineData("arena/rmd/WILD010.RMD", "WILD010.RMD")]
    [InlineData("oblivion-psp/zone/rhalta_2", "rhalta_2|rhalta_2.txd")]
    [InlineData("travels/dungeons", "geomin.dat|dungnamesin.dat")]
    [InlineData("arena/mif/IMPERIAL.MIF/L00", "")]
    [InlineData("travels/dungeon/12", "")]
    [InlineData("battlespire/level/L1", "")]
    public void NestedFileNames_AreTheEntrysOwnFile(string entryId, string names)
    {
        Assert.Equal(names.Split('|', StringSplitOptions.RemoveEmptyEntries),
            ClassicWorldAssetRecall.NestedFileNames(entryId));
    }

    /// <summary>
    ///     Precision: an identity a leaf names that the catalog does not list is reported once, in order. ⛔ Control: listed
    ///     identities are not.
    /// </summary>
    [Fact]
    public void UnlistedIds_NamesWhatTheCatalogLacks()
    {
        var catalog = Catalog(Entry("arena/mif/IMPERIAL.MIF"));

        Assert.Equal(["arena/mif/GHOST.MIF"], ClassicWorldAssetRecall.UnlistedIds(catalog,
            ["arena/mif/IMPERIAL.MIF", "arena/mif/GHOST.MIF", "arena/mif/GHOST.MIF"]));
        Assert.Empty(ClassicWorldAssetRecall.UnlistedIds(catalog, ["arena/mif/IMPERIAL.MIF"]));
    }

    /// <summary>One entry of the test group, optionally nested.</summary>
    /// <param name="id">The identity.</param>
    /// <param name="parentId">The parent's identity, or null.</param>
    /// <returns>The entry.</returns>
    private static WorldEntry Entry(string id, string? parentId = null)
    {
        return new WorldEntry(id, id, WorldEntryKind.Level, "test", WorldCapabilities.Map2D, 1) { ParentId = parentId };
    }

    /// <summary>A one-group catalog of the entries.</summary>
    /// <param name="entries">The entries.</param>
    /// <returns>The catalog.</returns>
    private static WorldCatalog Catalog(params WorldEntry[] entries)
    {
        return new WorldCatalog(1, [new WorldCatalogGroup("test", "Test")], entries);
    }
}
