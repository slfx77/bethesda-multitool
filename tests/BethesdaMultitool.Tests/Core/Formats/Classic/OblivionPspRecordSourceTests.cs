using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Classic;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) that a staged Oblivion PSP beta becomes browsable
///     records. The point of this title is the cross-build diff — seven dated betas survive — so
///     the test that matters most is that a resource present in two builds carries the SAME record
///     id in both, which is what makes <c>diff</c> report a changed entry rather than a deletion
///     and an unrelated insertion.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", BucketBTestGuard.Category)]
public sealed class OblivionPspRecordSourceTests
{
    /// <param name="build">The build's date, <c>yyyy-M-d</c>, as its corpus directory carries it.</param>
    private static string BuildRoot(string build)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var buildRoot = RealAssetPaths.Travels.OblivionPspBuild(build);
        Assert.SkipWhen(
            buildRoot is null || !File.Exists(Path.Combine(buildRoot, @"PSP_GAME\USRDIR\GR.ARC")),
            RealAssetPaths.SkipMessage($"Oblivion PSP build '{build}'"));
        return buildRoot;
    }

    // Entry count, RenderWare payloads, and per-language .sdb string databases. The June 2006 demo
    // has none of the latter — the localisation set arrives with the November build, and it ships a
    // single "String.db" instead — so the count has to be per build rather than a constant.
    // From the same packs, one OPST string record per key of the read string database: 1,059 in the June 2006
    // String.db (TestOutput/mobile-20261111/PSP-SDB/measure/j1-j3.txt, J1|2006-6-9|String.db), 1,167 and 1,894 in the
    // English__United_States_.sdb of 2006-11-21 and 2007-4-27 (the same folder, NOTES.md lines 21 and 25).
    // Then one OPTM record per template member and one OPAC record per placed spawner: 3 and 7, 43 and 246, 29 and 36
    // (TestOutput/mobile-20261111/PSP-ACTORS/measure/out-<build>/spawner-commands.txt, the IDENT lines 337, 7243 and
    // 2060; r3-<build>.txt line 6, INDEXSET). Then one OPIT, OPRU and OPIC record per item, rule and icon: none in
    // June 2006, 298 items, 179 rules and no icons in 2006-11-21, 300, 179 and 139 in 2007-4-27
    // (TestOutput/mobile-20261111/PSP-ITEMS/checks/checks2-<build>.txt, the R lines: 2006-11-21 lines 4 and 5,
    // 2007-4-27 lines 4 to 6; June 2006 has no item, rule or icon resource).
    // Then one OPCV record per distinct conversation and one OPQU record per distinct quest: none in June 2006, 60 and
    // 6 in 2006-11-21, 87 and 22 in 2007-4-27 (TestOutput/mobile-20261111/PSP-CONV/measure/p4-entries.txt lines 5 and
    // 49, the entries controls; index.txt lines 3, 4, 15 and 16, the identities; June 2006 holds no conversation or
    // quest resource, OblivionPspBlockResourceScan's remarks).
    // Then one OPJE record per entry of journaldata.xml: 95 in 2007-4-27, none in June 2006 and 2006-11-21, whose packs
    // hold no member of that name (TestOutput/mobile-20261111/PSP-ITEMS/measure/out-i4/i4-all.txt lines 14, 23 and 25).
    [Theory]
    [InlineData("2006-6-9", 64, 14, 0, 1059, 3, 7, 0, 0, 0, 0, 0, 0)]
    [InlineData("2006-11-21", 126, 115, 6, 1167, 43, 246, 298, 179, 0, 60, 6, 0)]
    [InlineData("2007-4-27", 87, 74, 6, 1894, 29, 36, 300, 179, 139, 87, 22, 95)]
    public async Task AStagedBuildSynthesizesOneRecordPerPackEntryWithUniqueIds(
        string build, int expected, int renderWareEntries, int stringDatabases, int strings, int templates,
        int actors, int items, int rules, int icons, int conversations, int quests, int journalEntries)
    {
        var root = BuildRoot(build);

        var result = await ClassicGameAnalyzer.LoadAsync(root, TestContext.Current.CancellationToken);

        Assert.Equal(BethesdaGame.OblivionPsp, result.Records.Game);
        var all = result.Records.GenericRecords;
        var records = all.Where(r => r.RecordType == OblivionPspRecordSource.PackEntryRecordType).ToList();
        var texts = all.Where(r => r.RecordType == OblivionPspRecordSource.StringRecordType).ToList();
        Assert.Equal(expected, records.Count);
        Assert.Equal(strings, texts.Count);
        var templateRecords = all.Where(r => r.RecordType == OblivionPspRecordSource.TemplateRecordType).ToList();
        var actorRecords = all.Where(r => r.RecordType == OblivionPspRecordSource.ActorRecordType).ToList();
        Assert.Equal(templates, templateRecords.Count);
        Assert.Equal(actors, actorRecords.Count);

        var itemRecords = all.Where(r => r.RecordType == OblivionPspRecordSource.ItemRecordType).ToList();
        var ruleRecords = all.Where(r => r.RecordType == OblivionPspRecordSource.RuleRecordType).ToList();
        var iconRecords = all.Where(r => r.RecordType == OblivionPspRecordSource.IconRecordType).ToList();
        Assert.Equal((items, rules, icons), (itemRecords.Count, ruleRecords.Count, iconRecords.Count));

        var conversationRecords = all.Where(r => r.RecordType == OblivionPspRecordSource.ConversationRecordType).ToList();
        var questRecords = all.Where(r => r.RecordType == OblivionPspRecordSource.QuestRecordType).ToList();
        Assert.Equal((conversations, quests), (conversationRecords.Count, questRecords.Count));

        var journalRecords = all.Where(r => r.RecordType == OblivionPspRecordSource.JournalRecordType).ToList();
        Assert.Equal(journalEntries, journalRecords.Count);
        Assert.All(journalRecords, r => Assert.Equal(OblivionPspRecordSource.JournalDomain, ClassicFormIdScheme.DomainOf(r.FormId)));

        // No eleventh record type: every record is a pack entry, a string, a template member, a placed spawner, an
        // item, a rule, an icon, a journal entry, a conversation or a quest.
        Assert.Equal(all.Count, records.Count + texts.Count + templateRecords.Count + actorRecords.Count +
            itemRecords.Count + ruleRecords.Count + iconRecords.Count + journalRecords.Count +
            conversationRecords.Count + questRecords.Count);
        Assert.All(conversationRecords, r => Assert.Equal(OblivionPspRecordSource.ConversationDomain, ClassicFormIdScheme.DomainOf(r.FormId)));
        Assert.All(questRecords, r => Assert.Equal(OblivionPspRecordSource.QuestDomain, ClassicFormIdScheme.DomainOf(r.FormId)));
        Assert.All(itemRecords, r => Assert.Equal(OblivionPspRecordSource.ItemDomain, ClassicFormIdScheme.DomainOf(r.FormId)));
        Assert.All(ruleRecords, r => Assert.Equal(OblivionPspRecordSource.RuleDomain, ClassicFormIdScheme.DomainOf(r.FormId)));
        Assert.All(iconRecords, r => Assert.Equal(OblivionPspRecordSource.IconDomain, ClassicFormIdScheme.DomainOf(r.FormId)));

        // A hash keyed on the name can collide; the source is required to fail loudly rather than
        // renumber, so uniqueness over everything it produced is the guard that proves it did not.
        Assert.Equal(all.Count, all.Select(r => r.FormId).Distinct().Count());
        Assert.All(records, r => Assert.Equal(OblivionPspRecordSource.Domain, ClassicFormIdScheme.DomainOf(r.FormId)));
        Assert.All(texts, r => Assert.Equal(OblivionPspRecordSource.StringDomain, ClassicFormIdScheme.DomainOf(r.FormId)));
        Assert.All(templateRecords, r => Assert.Equal(OblivionPspRecordSource.TemplateDomain, ClassicFormIdScheme.DomainOf(r.FormId)));
        Assert.All(actorRecords, r => Assert.Equal(OblivionPspRecordSource.ActorDomain, ClassicFormIdScheme.DomainOf(r.FormId)));

        // The payload-kind census, measured per build. The June 2006 demo is deliberately in this
        // set: it is 43 JPEG against 14 RenderWare, the reverse of every later build, so a test
        // asserting "mostly geometry" would pass on the 2007 discs and lie about the earliest one.
        var renderware = records.Count(r => (string?)r.Fields["Kind"] == "renderware");
        Assert.Equal(renderWareEntries, renderware);

        // The per-language string databases carry no magic — they are the reason the classifier
        // falls back to the name's extension at all.
        Assert.Equal(stringDatabases, records.Count(r => (string?)r.Fields["Kind"] == "sdb"));
        Assert.DoesNotContain(records, r => (string?)r.Fields["Kind"] == "unknown" && (long)r.Fields["Size"]! > 0
            && Path.HasExtension(r.FullName));
    }

    [Fact]
    public async Task TheJune2006DemoIsJpegDominatedRatherThanGeometry()
    {
        // A prison/crypt slideshow build: 43 of its 64 entries are JPEG stills and only 14 are
        // RenderWare. Worth pinning, because it is the single clearest sign that this pack predates
        // the game proper rather than being a subset of it.
        var all = (await ClassicGameAnalyzer.LoadAsync(BuildRoot("2006-6-9"), TestContext.Current.CancellationToken)).Records.GenericRecords;
        var records = all.Where(r => r.RecordType == OblivionPspRecordSource.PackEntryRecordType).ToList();

        // Its String.db is read too: one OPST string record per key (TestOutput/mobile-20261111/PSP-SDB/measure/
        // j1-j3.txt, J1|2006-6-9|String.db: keys=1059).
        Assert.Equal(1059, all.Count(r => r.RecordType == OblivionPspRecordSource.StringRecordType));

        Assert.Equal(43, records.Count(r => (string?)r.Fields["Kind"] == "jpeg"));
        Assert.Equal(14, records.Count(r => (string?)r.Fields["Kind"] == "renderware"));

        // And it is the only build whose entries are named with real file extensions, including the
        // single "String.db" that predates the six-language .sdb set of every later build.
        Assert.Contains(records, r => r.FullName!.EndsWith(".log", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(records, r => string.Equals(r.FullName, "String.db", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(records, r => (string?)r.Fields["Kind"] == "sdb");
    }

    [Fact]
    public async Task ARecordIdFollowsTheResourceAcrossBuilds()
    {
        // GlobalStream is one of only two names present in every dated beta, and it moves position
        // between them (the packs are rebuilt), so it is the exact case a position-derived id would
        // get wrong.
        var first = await ClassicGameAnalyzer.LoadAsync(BuildRoot("2006-11-21"), TestContext.Current.CancellationToken);
        var later = await ClassicGameAnalyzer.LoadAsync(BuildRoot("2007-4-27"), TestContext.Current.CancellationToken);

        var a = first.Records.GenericRecords.Single(r => r.FullName == "GlobalStream");
        var b = later.Records.GenericRecords.Single(r => r.FullName == "GlobalStream");

        Assert.Equal(a.FormId, b.FormId);

        // Same identity, different position in the two packs — which is the whole point.
        Assert.NotEqual((int)a.Fields["Index"]!, (int)b.Fields["Index"]!);
    }

    [Fact]
    public async Task ATreeWithNoPackYieldsNoRecordsRatherThanThrowing()
    {
        // A staged build that is missing its pack must not take the whole analyzer down; the
        // collection is simply short. Build a marker-complete tree with an empty pack file.
        var temp = Directory.CreateTempSubdirectory("psp-nopack-");
        try
        {
            var usrdir = Path.Combine(temp.FullName, @"PSP_GAME\USRDIR");
            Directory.CreateDirectory(usrdir);
            Directory.CreateDirectory(Path.Combine(temp.FullName, @"PSP_GAME\SYSDIR"));
            await File.WriteAllBytesAsync(Path.Combine(temp.FullName, @"PSP_GAME\PARAM.SFO"), [0], TestContext.Current.CancellationToken);
            await File.WriteAllBytesAsync(Path.Combine(temp.FullName, @"PSP_GAME\SYSDIR\EBOOT.BIN"), [0], TestContext.Current.CancellationToken);

            var records = new RecordCollection();
            OblivionPspRecordSource.Populate(temp.FullName, records, TestContext.Current.CancellationToken);
            Assert.Empty(records.GenericRecords);
        }
        finally
        {
            try
            {
                temp.Delete(true);
            }
            catch (IOException)
            {
                // Temp cleanup only.
            }
        }
    }
}