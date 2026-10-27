using BethesdaMultitool.Core.Worlds.OblivionPsp;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.OblivionPsp;

/// <summary>
///     The retail persistent stream table and ZoneTXD's transition names, each against its near miss: the six lists read
///     from the boot executables (TestOutput/psp-persistent-lists-20261026, binding verifier claims re-1 to re-5, and the
///     2006-11-21 package's C11; directory hashes measured by both designs and the review), and the '%s-%s.txd' rule the
///     2006-6-9 ZoneTXD builds its file name with (re-13; V-3 for a same-zone change).
/// </summary>
public sealed class OblivionPspZoneTxdTests
{
    private static readonly string[] Builds = ["2006-6-9", "2006-11-21", "2007-1-11", "2007-1-31", "2007-2-1", "2007-4-27"];

    private static readonly string[] JuneList = ["GlobalStream"];

    private static readonly string[] JanuaryList =
    [
        "GlobalStream", "CharacterCreationStream", "Journal", "JournalDependant", "Heads", "Weapons", "Effects2", "Body",
        "Body2", "Armour", "BipedArmour", "Quests"
    ];

    private static readonly string[] AprilList =
    [
        "GlobalStream", "PlayerAnimations", "JournalDependant", "Heads", "Weapons", "Effects", "Biped", "ThirdPerson",
        "Quests"
    ];

    private static readonly string[] Names =
        ["Prison.txd", "Crypt.txd", "Prison-Crypt.txd", "-Crypt.txd", "XPrison-Crypt.txd", "Crypt-Crypt.txd"];

    private static readonly string[] Zones = ["Prison", "Crypt"];

    /// <summary>
    ///     The retail table holds the six builds in date order with six distinct directory hashes, and the four new rows
    ///     carry the lists their loaders run as game code (re-2 to re-5): 2006-6-9 GlobalStream alone, 2007-1-31 and
    ///     2007-2-1 the twelve of 2007-1-11, 2007-4-27 its own nine. Near miss: 2007-4-27's list is not 2007-1-11's (it holds
    ///     neither Journal nor BipedArmour, re-4's control), and every new row boots from EBOOT.BIN, not 2007-1-11's
    ///     BOOT.BIN.
    /// </summary>
    [Fact]
    public void Retail_HoldsTheSixReadLists()
    {
        var lists = OblivionPspPersistentStreamTable.Retail.Lists;

        Assert.Equal(Builds, lists.Select(static list => list.Build));
        Assert.Equal(6, lists.Select(static list => list.DirectorySha256).Distinct(StringComparer.Ordinal).Count());
        Assert.Equal(JuneList, Row("2006-6-9").LoadOrder);
        Assert.Equal(JanuaryList, Row("2007-1-11").LoadOrder);
        Assert.Equal(JanuaryList, Row("2007-1-31").LoadOrder);
        Assert.Equal(JanuaryList, Row("2007-2-1").LoadOrder);
        Assert.Equal(AprilList, Row("2007-4-27").LoadOrder);
        Assert.NotEqual(Row("2007-1-11").LoadOrder, Row("2007-4-27").LoadOrder);
        Assert.DoesNotContain("Journal", Row("2007-4-27").LoadOrder);
        Assert.DoesNotContain("BipedArmour", Row("2007-4-27").LoadOrder);
        Assert.Equal("PSP_GAME/SYSDIR/BOOT.BIN", Row("2007-1-11").BootImage);
        Assert.All(lists.Where(static list => list.Build != "2007-1-11"),
            static list => Assert.Equal("PSP_GAME/SYSDIR/EBOOT.BIN", list.BootImage));
    }

    /// <summary>
    ///     Each new row's pack directory SHA-256 (the 2006-11-21 package's D1, re-measured by the investigators, the
    ///     verifier's v05 and this design's review r01) and boot executable SHA-256 (re-1, the review's sha256sum): the
    ///     values a pack and its UMD are recognized and documented by.
    /// </summary>
    /// <param name="build">The build's date.</param>
    /// <param name="directory">Its pack directory SHA-256.</param>
    /// <param name="boot">Its boot executable's SHA-256.</param>
    [Theory]
    [InlineData("2006-6-9", "77c7b95552209fc179c9de1b3b8bcba5ff7e603f7e6a698da62e5013eab4fb46",
        "54ff0f44c709362d8ee8d45f08785619a6e6fa1da148124bef9c08f48f74b219")]
    [InlineData("2007-1-31", "fe13b98a0bb987b07ff4c3aa2d278acba6d2056ed84aba86c4d428a5a13bd8b3",
        "ca5c94a9289ff310d7a8f9bcfdd05b9cb01f715ad50bc6d6b86822a24e67b843")]
    [InlineData("2007-2-1", "81bc910a2313d05e482e048a031076d12938f73eb216fb0781fbe5107aa87ad2",
        "8cbe17a1d5038e5849a3bb744ad748e04e312dc8adb8dcb56e2361719e427541")]
    [InlineData("2007-4-27", "c3eee00f1b2eda9f2a7481d3eb67dbe74af67e7f867da1c59dcc0ef96ad4db89",
        "240fdcea895f544a4a52a4ab32b8a1924de24aaf02fbf34a459a173bbc88e30d")]
    public void Retail_NewRows_CarryTheMeasuredHashes(string build, string directory, string boot)
    {
        var row = Row(build);

        Assert.Equal(directory, row.DirectorySha256);
        Assert.Equal(boot, row.BootImageSha256);
    }

    /// <summary>
    ///     ZoneTXD names a zone-to-zone file '%s-%s.txd' (old, new; 0x9B29C), so a transition into a zone is an entry
    ///     ending, ignoring case, with "-" + the zone + ".txd" whose prefix is empty or a zone entry name (the zone itself
    ///     included: a same-zone change tries it, V-3), in entry order. Near misses: <c>XPrison-Crypt.txd</c> (a suffix-only
    ///     match would list it) and <c>Crypt.txd</c> (the fresh-entry file) are absent; Prison has no transition.
    /// </summary>
    [Fact]
    public void Transitions_FollowZoneTxdsName()
    {
        var crypt = OblivionPspWorldCatalogBuilder.ZoneTxdTransitions(Names, "crypt", Zones);

        Assert.Equal(
            new[]
            {
                new OblivionPspZoneTxdTransition("Prison", "Prison-Crypt.txd"),
                new OblivionPspZoneTxdTransition(string.Empty, "-Crypt.txd"),
                new OblivionPspZoneTxdTransition("Crypt", "Crypt-Crypt.txd")
            }, crypt);
        Assert.DoesNotContain(crypt, static transition => transition.EntryName == "XPrison-Crypt.txd");
        Assert.DoesNotContain(crypt, static transition => transition.EntryName == "Crypt.txd");
        Assert.Empty(OblivionPspWorldCatalogBuilder.ZoneTxdTransitions(Names, "Prison", Zones));
    }

    private static OblivionPspPersistentStreamList Row(string build)
    {
        return Assert.Single(OblivionPspPersistentStreamTable.Retail.Lists, list => list.Build == build);
    }
}
