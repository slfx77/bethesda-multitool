using BethesdaMultitool.Core.EsmView;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.Presentation.Tes3;
using BethesdaMultitool.Core.Formats.Tes3;
using BethesdaMultitool.Core.Semantic;
using BethesdaMultitool.Core.Ui;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Tes3;

/// <summary>
///     The Morrowind record views and dialogue over the retail masters. Every expected value was measured by the
///     design's own scripts over the stored bytes (TestOutput/matrix-plan-20261116/MORROWIND-RECORDS/design/scripts:
///     expected.txt for the records, names.txt for the names, merge_counts.txt for the merged load order,
///     goty_info_data.txt for the GOTY Xbox DATA); the Choice condition count (1,748, all operator '0') was
///     re-counted by the stager's own read of Morrowind.esm, since conditions.json keeps only its 12 most common
///     values.
/// </summary>
[Trait("Category", TestCategories.BucketB)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class Tes3RecordsRetailTests
{
    private static readonly int[] MudcrabSkills = [30, 90, 20];
    private static readonly int[] BootParts = [16, 18, 15, 17];
    private static readonly string[] SteamOrder = ["Morrowind.esm", "Tribunal.esm", "Bloodmoon.esm"];

    [Fact]
    public async Task ActorsAndItemsReadAsStored()
    {
        var records = await MasterAsync();
        var ids = Tes3IdIndex.For(records);

        var caius = Actor(records, "NPC_", "caius cosades");
        Assert.Equal(25, caius.Level);
        Assert.Equal(201, caius.Health);
        Assert.Equal(118, caius.Magicka);
        Assert.Equal(310, caius.Fatigue);
        Assert.Equal(20, caius.Reputation);
        Assert.Equal(9, caius.Rank);
        var monk = ids.Resolve(caius.Class, Tes3ReferenceFields.Classes);
        Assert.Equal("CLAS", monk.RecordType);
        Assert.Equal("Monk (Monk Service)", ids.Display(monk));
        Assert.Equal("Blades", caius.Faction);
        Assert.Equal(4, caius.Inventory.Count);
        Assert.Equal(15, caius.Spells.Count);

        var fargoth = Actor(records, "NPC_", "fargoth");
        Assert.True(fargoth.IsAutoCalculated);
        Assert.Equal(2, fargoth.Level);
        Assert.Equal(50, fargoth.Disposition);
        Assert.Equal(0x18u, fargoth.Flags);

        var mudcrab = Actor(records, "CREA", "mudcrab");
        Assert.Equal(5, mudcrab.Soul);
        Assert.Equal(MudcrabSkills, mudcrab.Skills);

        var dagger = Record(records, "WEAP", "iron dagger").Tes3?.Weapon;
        Assert.NotNull(dagger);
        Assert.Equal(3f, dagger.Weight);
        Assert.Equal(400, dagger.Health);
        Assert.Equal(4, dagger.ChopMinimum);
        Assert.Equal(5, dagger.ChopMaximum);

        var boots = Record(records, "ARMO", "netch_leather_boots").Tes3?.Armor;
        Assert.NotNull(boots);
        Assert.Equal(BootParts, boots.Parts.Select(part => part.BodyPart));
        Assert.Equal(5u, boots.ArmorRating);
    }

    [Fact]
    public async Task DialogueReadsConditionsChoicesJournalAndSpeakers()
    {
        var records = await MasterAsync();
        var view = Tes3DialogueTreeBuilder.For(records);
        var ids = Tes3IdIndex.For(records);

        var choiceConditions = records.Dialogues
            .SelectMany(info => info.Tes3?.Conditions ?? Array.Empty<Tes3InfoCondition>())
            .Where(condition => condition.TypeCode == "1" && condition.FunctionCode == "50")
            .ToList();
        Assert.Equal(1_748, choiceConditions.Count);
        Assert.All(choiceConditions, condition => Assert.Equal("0", condition.OperatorCode));

        var murder = view.FindTopic("murder of Processus Vitellius");
        Assert.NotNull(murder);
        Assert.Contains(murder.InfoChain, node => node.Info.Tes3 is
        {
            Choices:
            [
            { Number: 1, Text: "Yes, I found 200 septims on his body." },
            { Number: 2, Text: "No, he didn't have anything on him." }
            ]
        });
        Assert.NotNull(view.FindJournalEntry("MV_DeadTaxman", 20));

        var speaker = murder.InfoChain[0].Info.SpeakerFormId;
        var chargen = Record(records, "NPC_", "chargen class");
        Assert.Equal(chargen.FormId, speaker);
        Assert.Equal("Socucius Ergalla", ids.NameOf(chargen.FormId));
    }

    /// <summary>
    ///     The record panel's rows of the topic "latest rumors" (design P3 4.3 and 4.7), built as the Records tab
    ///     builds
    ///     them (Tes3RecordPropertyAdapter.Convert, then PanelRowRules.Apply in EsmBrowserTreeBuilder.BuildProperties):
    ///     one Responses heading that counts all 266 responses (the review's mw_counts.py over Morrowind.esm: 266 INFOs
    ///     under the DIAL), its 200 listed, no "Responses" count row beside it, and the row that opens all 266 in the
    ///     Dialogue tab, linked to the topic's own form ID. Near miss: "Responses 266" and "Responses 200" both shown
    ///     (the owner's observation 4), or the "Not listed" sentence left where a link does.
    /// </summary>
    [Fact]
    public async Task LatestRumorsShowsOneHeadingOfAllItsResponsesAndTheLink()
    {
        var records = await MasterAsync();
        var dial = Record(records, "DIAL", "latest rumors");

        var rows = PanelRowRules.Apply(Tes3RecordPropertyAdapter.Convert(dial, records, null));

        Assert.DoesNotContain(rows, row => row.Name == "Responses" && !row.IsExpandable);
        var section = Assert.Single(PropertySectionLayout.Build(rows), candidate => candidate.Title == "Responses");
        var list = Assert.IsType<EsmPropertyEntry>(section.HeadingList);
        Assert.Equal(Tes3DialogueRecordViews.MaxListedResponses, list.SubItems!.Count);
        Assert.Equal(266, PropertySectionLayout.ListCount(list));
        var open = Assert.Single(section.Rows);
        Assert.True(open.OpensInDialogue);
        Assert.Equal(266, open.TotalCount);
        Assert.Equal(dial.FormId, open.LinkedFormId);

        // The kind line's route on the real load (IsTes3 set by the loader): Morrowind's words, not a plugin game's.
        Assert.True(records.IsTes3);
        Assert.Equal("Topic", RecordNamesGame.KindOf(dial.RecordType, records));
        Assert.Equal("Potion", RecordNamesGame.KindOf("ALCH", records));
        Assert.Equal("Magic Effect", RecordNamesGame.KindOf("MGEF", records));
    }

    /// <summary>
    ///     The three masters merged as a Data Files folder, in our order Morrowind, Tribunal, Bloodmoon (dependency,
    ///     then release order: on this install the three files' times are within one second of each other, measured
    ///     November 16, 2026, so time decides nothing). The GOTY Xbox master's counts (merge_counts.txt), and of an
    ///     INFO id both expansions define (2,400 do, tb_overlap.py) and Morrowind.esm does not, Bloodmoon's version
    ///     wins, the last loaded. Near misses: sub-second times (Bloodmoon, Morrowind, Tribunal) and the MAST order's
    ///     name sort (Morrowind, Bloodmoon, Tribunal), each of which lets Tribunal win.
    /// </summary>
    [Fact]
    public async Task TheMergedDataFilesLoadMorrowindTribunalBloodmoon()
    {
        var esm = RealAssetPaths.Masters.Morrowind();
        BucketBTestGuard.SkipUnlessEnabled();
        Assert.SkipWhen(esm is null, RealAssetPaths.SkipMessage("Morrowind.esm"));
        var folder = Path.GetDirectoryName(esm)!;
        var cancellationToken = TestContext.Current.CancellationToken;

        var order = await EsmLoadOrderResolver.ResolveDirectoryAsync(folder, cancellationToken);
        var merged = await SemanticSourceSetBuilder.LoadMergedBaseDirectoryAsync(folder,
            cancellationToken: cancellationToken);

        Assert.Equal(SteamOrder, order.Select(file => file.FileName));
        Assert.NotNull(merged);
        var tree = merged.Records.DialogueTree;
        Assert.NotNull(tree);
        Assert.Equal(2_884, tree.OrphanTopics.Count);
        Assert.Equal(31_822, tree.OrphanTopics.Sum(topic => topic.InfoChain.Count));

        // Source i is stamped i: the stamp of each master is its place in the order.
        var stamp = order.ToDictionary(file => file.FileName, file => (uint)file.LoadIndex,
            StringComparer.OrdinalIgnoreCase);
        var tribunal = stamp["Tribunal.esm"];
        var bloodmoon = stamp["Bloodmoon.esm"];
        var morrowind = stamp["Morrowind.esm"];
        var later = bloodmoon;
        var earlier = tribunal;
        var shared = merged.Records.Dialogues
            .Where(info => info.Tes3 is not null)
            .GroupBy(info => info.Tes3!.Id, StringComparer.Ordinal)
            .First(group => group.Any(info => info.FormId >> 24 == later) &&
                            group.Any(info => info.FormId >> 24 == earlier) &&
                            group.All(info => info.FormId >> 24 != morrowind));
        var view = Tes3DialogueTreeBuilder.For(merged.Records);
        Assert.NotNull(view.FindInfo(shared.First(info => info.FormId >> 24 == later).FormId));
        Assert.Null(view.FindInfo(shared.First(info => info.FormId >> 24 == earlier).FormId));
    }

    /// <summary>
    ///     The GOTY Xbox master stores every INFO DATA in 8 bytes, and its index reads as the PC master's
    ///     (goty_info_data.txt: type, index and ranks agree in 31,602 of 31,602 INFOs paired by INAM against the
    ///     three PC masters).
    /// </summary>
    /// <remarks>
    ///     The pair is INFO 643611158101795644 of A1_1_FindSpymaster, which Morrowind.esm itself defines (one INFO
    ///     of that INAM; DATA 04000000 14000000 ffffff00, index 20); the GOTY master stores 04001400 ffffff00
    ///     (mr_goty_topic.py, mr_pc_info.py, November 16). Not the chain's first INFO: 7438123173912264 is
    ///     Tribunal's and Bloodmoon's, absent from Morrowind.esm. Near misses: the 12-byte layout on the GOTY
    ///     master reads ffffff00 (16,777,215), and byte 1 reads 0.
    /// </remarks>
    [Fact]
    public async Task TheGotyXboxInfoDataIsEightBytes()
    {
        var pc = await MasterAsync();
        var root = RealAssetPaths.Consoles.MorrowindXboxGotyBuild();
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("The Morrowind GOTY Xbox build"));

        var xbox = await RealAssetEsmCache.LoadAsync(Path.Combine(root, "Data Files", "Morrowind.esm"),
            TestContext.Current.CancellationToken);

        var details = xbox.Records.Dialogues.Where(info => info.Tes3 is not null).Select(info => info.Tes3!).ToList();
        Assert.NotEmpty(details);
        Assert.All(details, detail => Assert.Equal(8, detail.DataLength));
        const string pairedId = "643611158101795644";
        var xboxTopic = Tes3DialogueTreeBuilder.For(xbox.Records).FindTopic("A1_1_FindSpymaster");
        Assert.NotNull(xboxTopic);
        var xboxDetail = Assert.Single(xboxTopic.InfoChain, entry => entry.Info.Tes3?.Id == pairedId).Info.Tes3!;
        var pcSame = Assert.Single(pc.Dialogues, info => info.Tes3?.Id == pairedId).Tes3!;
        Assert.Equal(20, pcSame.DispositionOrIndex);
        Assert.Equal(20, xboxDetail.DispositionOrIndex);
    }

    private static async Task<RecordCollection> MasterAsync()
    {
        var esm = RealAssetPaths.Masters.Morrowind();
        BucketBTestGuard.SkipUnlessEnabled();
        Assert.SkipWhen(esm is null, RealAssetPaths.SkipMessage("Morrowind.esm"));

        var result = await RealAssetEsmCache.LoadAsync(esm, TestContext.Current.CancellationToken);
        return result.Records;
    }

    private static GenericEsmRecord Record(RecordCollection records, string type, string editorId)
    {
        return records.GenericRecords.Single(record => record.RecordType == type &&
                                                       string.Equals(record.EditorId, editorId,
                                                           StringComparison.OrdinalIgnoreCase));
    }

    private static Tes3ActorData Actor(RecordCollection records, string type, string editorId)
    {
        var actor = Record(records, type, editorId).Tes3?.Actor;
        Assert.NotNull(actor);
        return actor;
    }
}
