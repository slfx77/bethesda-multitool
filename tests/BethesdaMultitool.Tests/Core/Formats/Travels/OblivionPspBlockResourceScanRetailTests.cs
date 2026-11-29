using System.Globalization;
using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Formats.Travels.OblivionPsp;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Travels;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of the block resource scan and the block container on the six Oblivion PSP
///     prototype builds, against the outputs of the layout studies' scripts, which share no code with the reader:
///     <c>TestOutput/mobile-20261111/PSP-CONV/checks/checks3-&lt;build&gt;.txt</c> (K3, <c>psp_con_checks.py</c>) and
///     <c>TestOutput/mobile-20261111/PSP-ITEMS/checks/checks2-&lt;build&gt;.txt</c> (IK, <c>psp_items_checks.py</c>).
///     Every pin names its file and line. The scripts count a member's wrappers from 0 in stored order, as
///     <see cref="OblivionPspBlockPayload.ResourceOrdinal" /> does (<c>PSP-CONV/layout/CHECKS-HOWTO.md</c> line 28).
/// </summary>
/// <remarks>Cost: each build's scan reads every entry-shaped member of its pack once (39 to 216 MB); one scan per build is kept.</remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class OblivionPspBlockResourceScanRetailTests
{
    private const uint ConversationWord = 0x1100;
    private const uint QuestsWord = 0x1108;

    private static readonly Dictionary<string, OblivionPspBlockResourceSet> Scanned = new(StringComparer.Ordinal);
    private static readonly Lock ScannedLock = new();

    /// <summary>
    ///     Per build: the conversation and quest resources by exact type name, no member note, and every one of them a
    ///     container whose L equals the payload handed over, with no container note and its type's word. Counts: K3 line 1
    ///     of each build (PACK, rwID_CONVERSATION and rwID_QUESTS: 18 / 5, 35 / 17 three times, 30 / 20); June 2006 holds
    ///     neither: none of the five type names occurs among the 13 type names of its pack (Measured by the strict
    ///     wrapper reader: <c>TestOutput/mobile-20261111/PSP-ACTORS/measure/out-2006-6-9/entity-classes.txt</c> lines 14
    ///     to 26). The member counts and every note are written to the test output before the note count is asserted.
    ///     Container: the study's C1 and C2 pass on every resource (K3 2006-11-21 lines 26 and 27; 2007-1-11, 2007-1-31
    ///     and 2007-2-1 lines 55 and 56; 2007-4-27 lines 53 and 54), and its C1 checks the type word, the three words and
    ///     the end mark, its C2 the stored word of every pair (<c>psp_con_checks.py</c> line 40 for the type words 0x1100
    ///     and 0x1108, lines 512 to 582 for the checks); the wrapper
    ///     word equals L on all 229 (the R lines' <c>wrapperWord=</c> and <c>L=</c> of K3). No member note: Inferred
    ///     (the member catalog's census remark: the strict reader refuses only members that are not entry-shaped, which
    ///     the scan skips). Catches: a substring or case-insensitive match, a payload handed over with its pad (L would
    ///     differ on every resource whose L is not a multiple of 4), a scan that swallows refusals.
    /// </summary>
    /// <param name="build">The build's date.</param>
    /// <param name="conversations">The rwID_CONVERSATION resources.</param>
    /// <param name="quests">The rwID_QUESTS resources.</param>
    [Theory]
    [InlineData("2006-6-9", 0, 0)]
    [InlineData("2006-11-21", 18, 5)]
    [InlineData("2007-1-11", 35, 17)]
    [InlineData("2007-1-31", 35, 17)]
    [InlineData("2007-2-1", 35, 17)]
    [InlineData("2007-4-27", 30, 20)]
    public void EveryBuild_FindsItsConversationsAndQuests_AsContainers(string build, int conversations, int quests)
    {
        var set = Scan(build);
        var output = TestContext.Current.TestOutputHelper;
        output?.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"{build}: members read {set.MembersRead}, not read {set.MembersNotRead}, skipped {set.MembersSkipped}, notes {set.MemberNotes.Count}"));
        foreach (var note in set.MemberNotes)
        {
            output?.WriteLine(note.MemberName + ": " + note.Reason);
        }

        Assert.Empty(set.MemberNotes);
        Assert.Equal(conversations, set.Of(OblivionPspBlockResourceScan.ConversationType).Count);
        Assert.Equal(quests, set.Of(OblivionPspBlockResourceScan.QuestsType).Count);
        AssertContainers(set.Of(OblivionPspBlockResourceScan.ConversationType), ConversationWord);
        AssertContainers(set.Of(OblivionPspBlockResourceScan.QuestsType), QuestsWord);
    }

    /// <summary>
    ///     Places: member, ordinal, type, L, B and N of six resources, from their R lines: K3 2007-4-27 lines 15 (Quests
    ///     R13, DyingMan's resource), 12 (Quests R10, a quest) and 52 (Quests R50, the largest 2007-4-27 conversation
    ///     resource); K3 2006-11-21 lines 3 (GlobalStream R4, a quest), 7 (Hub_4 R2, the largest conversation resource)
    ///     and 18 (RhaltaOb_4 R1). Catches an ordinal that counts the registry (R12 for R13), a member or type mixed up,
    ///     a B or N read from the wrong word.
    /// </summary>
    /// <param name="build">The build's date.</param>
    /// <param name="member">The member's name.</param>
    /// <param name="ordinal">The resource ordinal.</param>
    /// <param name="type">The wrapper's type name.</param>
    /// <param name="length">L.</param>
    /// <param name="block">B.</param>
    /// <param name="fixups">N.</param>
    [Theory]
    [InlineData("2007-4-27", "Quests", 13, "rwID_CONVERSATION", 1049, 733, 35)]
    [InlineData("2007-4-27", "Quests", 10, "rwID_QUESTS", 924, 656, 29)]
    [InlineData("2007-4-27", "Quests", 50, "rwID_CONVERSATION", 13805, 11017, 344)]
    [InlineData("2006-11-21", "GlobalStream", 4, "rwID_QUESTS", 1031, 739, 32)]
    [InlineData("2006-11-21", "Hub_4", 2, "rwID_CONVERSATION", 13828, 12952, 105)]
    [InlineData("2006-11-21", "RhaltaOb_4", 1, "rwID_CONVERSATION", 1496, 1332, 16)]
    public void Places_HaveTheMeasuredLengths(string build, string member, int ordinal, string type, int length,
        int block, int fixups)
    {
        var set = Scan(build);

        var found = Assert.Single(set.Of(type), payload =>
            string.Equals(payload.MemberName, member, StringComparison.Ordinal) && payload.ResourceOrdinal == ordinal);
        Assert.Equal(length, found.Payload.Length);
        Assert.Equal(length, found.Wrapper.PayloadLength);
        var container = OblivionPspBlockResource.TryRead(found.Payload.Span, out var error);
        Assert.Null(error);
        Assert.NotNull(container);
        Assert.Equal((length, block, fixups), (container.DeclaredLength, container.BlockLength, container.Fixups.Count));
    }

    /// <summary>
    ///     The item, rule and icon resources of the five later builds by exact name, with their places: IK lines 1 (PACK)
    ///     and 4 to 6 of each build, 4 and 5 in 2006-11-21 (2006-11-21: items GlobalStream R3, rules R2, no icons; 2007-1-11, 2007-1-31,
    ///     2007-2-1: items R2, rules R3, icons R4; 2007-4-27: items R4, icons R7, rules R8). Their wrapper word equals L
    ///     (Measured since this test's first run: <c>TestOutput/mobile-20261111/BUILDS/test-041-retail-stxt-block.log</c>
    ///     lines 5 to 20); the container's outcome is written to the test output, and
    ///     <see cref="OblivionPspItemTablesRetailTests" /> pins payload, B, N and type word per resource. June 2006:
    ///     <see cref="June2006_HoldsNoItemsRulesOrIcons" />.
    /// </summary>
    /// <param name="build">The build's date.</param>
    /// <param name="items">The rwID_ITEMS ordinal in GlobalStream.</param>
    /// <param name="rules">The rwID_RULES ordinal in GlobalStream.</param>
    /// <param name="icons">The rwID_ICONS ordinal in GlobalStream, or -1 for none.</param>
    [Theory]
    [InlineData("2006-11-21", 3, 2, -1)]
    [InlineData("2007-1-11", 2, 3, 4)]
    [InlineData("2007-1-31", 2, 3, 4)]
    [InlineData("2007-2-1", 2, 3, 4)]
    [InlineData("2007-4-27", 4, 8, 7)]
    public void ItemsRulesAndIcons_AreFoundInGlobalStream(string build, int items, int rules, int icons)
    {
        var set = Scan(build);

        AssertPlace(set, OblivionPspBlockResourceScan.ItemsType, items);
        AssertPlace(set, OblivionPspBlockResourceScan.RulesType, rules);
        if (icons < 0)
        {
            Assert.Empty(set.Of(OblivionPspBlockResourceScan.IconsType));
        }
        else
        {
            AssertPlace(set, OblivionPspBlockResourceScan.IconsType, icons);
        }

        WriteContainerOutcomes(build, set);
    }

    /// <summary>
    ///     June 2006: none of the five type names occurs among the 13 of its pack (Measured:
    ///     <c>PSP-ACTORS/measure/out-2006-6-9/entity-classes.txt</c> lines 14 to 26), so no item, rule or icon resource is
    ///     found; anything found would be written to the output.
    /// </summary>
    [Fact]
    public void June2006_HoldsNoItemsRulesOrIcons()
    {
        var set = Scan("2006-6-9");

        WriteContainerOutcomes("2006-6-9", set);
        Assert.Empty(set.Of(OblivionPspBlockResourceScan.ItemsType));
        Assert.Empty(set.Of(OblivionPspBlockResourceScan.RulesType));
        Assert.Empty(set.Of(OblivionPspBlockResourceScan.IconsType));
    }

    private static void AssertContainers(IReadOnlyList<OblivionPspBlockPayload> payloads, uint typeWord)
    {
        foreach (var payload in payloads)
        {
            var container = OblivionPspBlockResource.TryRead(payload.Payload.Span, out var error);
            Assert.True(error is null, payload.MemberName + " R" + payload.ResourceOrdinal.ToString(CultureInfo.InvariantCulture) + ": " + error);
            Assert.NotNull(container);
            Assert.Equal(payload.Payload.Length, container.DeclaredLength);
            Assert.Equal(payload.Wrapper.PayloadLength, payload.Payload.Length);
            Assert.Equal(typeWord, container.TypeWord);
            Assert.Empty(container.Notes);
        }
    }

    private static void AssertPlace(OblivionPspBlockResourceSet set, string type, int ordinal)
    {
        var found = Assert.Single(set.Of(type));
        Assert.Equal(("GlobalStream", ordinal), (found.MemberName, found.ResourceOrdinal));
    }

    private static void WriteContainerOutcomes(string build, OblivionPspBlockResourceSet set)
    {
        string[] types = [OblivionPspBlockResourceScan.ItemsType, OblivionPspBlockResourceScan.RulesType, OblivionPspBlockResourceScan.IconsType];
        foreach (var type in types)
        {
            foreach (var payload in set.Of(type))
            {
                var container = OblivionPspBlockResource.TryRead(payload.Payload.Span, out var error);
                var outcome = container is null
                    ? "refused: " + error
                    : string.Create(CultureInfo.InvariantCulture,
                        $"read: type word 0x{container.TypeWord:X}, B {container.BlockLength}, N {container.Fixups.Count}, notes {container.Notes.Count}");
                TestContext.Current.TestOutputHelper?.WriteLine(string.Create(CultureInfo.InvariantCulture,
                    $"{build} {payload.MemberName} R{payload.ResourceOrdinal} {type}: payload {payload.Payload.Length} bytes; {outcome}"));
            }
        }
    }

    /// <summary>The build's scan, kept for the class's other cases, or a skip naming the build that is not staged.</summary>
    private static OblivionPspBlockResourceSet Scan(string build)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.Travels.OblivionPspBuild(build);
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("TES Travels: Oblivion PSP " + build));
        lock (ScannedLock)
        {
            if (!Scanned.TryGetValue(build, out var set))
            {
                using var pack = OblivionPspPackSource.OpenInstall(ArchiveReader.Opener, root);
                Assert.NotNull(pack);
                set = OblivionPspBlockResourceScan.Scan(pack, TestContext.Current.CancellationToken);
                Scanned[build] = set;
            }

            return set;
        }
    }
}
