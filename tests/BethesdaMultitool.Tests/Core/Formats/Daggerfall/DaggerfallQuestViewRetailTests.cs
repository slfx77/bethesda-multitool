using BethesdaMultitool.Core.Formats.Bsa.Index;
using System.Globalization;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Documents;
using Slfx77.Multitool.Core.Inspection;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Daggerfall;

/// <summary>
///     Opt-in (<c>RUN_BUCKET_B=1</c>) checks of the quest view over every retail quest, Steam 1.07 and the 1.0 CD: its
///     census against the figures the 2026-10-14 investigator measured and the independent verifier reproduced to the
///     unit (restored in <c>TestOutput/daggerfall-quest-q1q2-20261015/receipts</c>), over COUNT.DAT's operand counts as
///     the game resolves them; and a document for every quest, inside the row budget, every link opening what the install
///     holds.
/// </summary>
/// <remarks>
///     Recorded (Steam / CD): tasks 2,019 / 2,050, with 2+ actions 1,242 / 1,258, scattered 572 / 556, state references
///     outside slot 0 2,090 / 2,120, foe operands 882 / 897, action messages 746 / 754, NPC FACTION.TXT links 146 / 145,
///     permanent places 30 / 29, quest starts 30 / 30, HUD faces 23 / 22, videos 10 / 9, sounds 2 / 2; Steam scattered
///     in exactly two runs 443, runs per scattered task 2:443 3:113 4:12 5:2 7:1 8:1. Not recorded, and measured for this
///     slice by a read-only Python mirror of the view's definitions over the same files (the package's
///     <c>scratch/view_metrics_mirror.py</c>, which reproduces every recorded figure above): the CD's runs (2:433 3:108
///     4:10 5:3 7:1 8:1), the always-group and other-group actions (1,136 and 0 Steam, 1,155 and 2 CD) and the quest
///     counts (234 and 233 names).
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class DaggerfallQuestViewRetailTests
{
    private static string RequireSteam()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.Classics.Daggerfall();
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("Daggerfall (ARENA2)"));
        return root;
    }

    private static string RequireCd()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.Classics.DaggerfallCdArena2();
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("the Daggerfall 1.0 CD (ARENA2)"));
        return root;
    }

    private static List<DaggerfallQuestFile> LoadAll(string arena2, DaggerfallQbnBuild build)
    {
        // The install's own COUNT.DAT: the effective operand counts the game resolves.
        var opcodes = DaggerfallQbnOpcodes.ForDataRoot(arena2, build);
        Assert.EndsWith("COUNT.DAT", opcodes.Source, StringComparison.OrdinalIgnoreCase);
        return
        [
            .. DaggerfallQuestFile.EnumerateNames(arena2).Select(name => DaggerfallQuestFile.Load(arena2, name, opcodes))
        ];
    }

    private static string Text(int value)
    {
        return value.ToString(CultureInfo.InvariantCulture);
    }

    private static SortedDictionary<string, string> Census(List<DaggerfallQuestView> views)
    {
        var programs = views.Where(view => view.Program is not null).ToList();
        var steps = programs.SelectMany(view => view.Steps).ToList();
        var tasks = programs.SelectMany(view => view.Tasks).ToList();
        var multi = tasks.Where(task => task.Steps.Count >= 2).ToList();
        var scattered = multi.Where(task => task.IsScattered).ToList();
        var terms = steps.SelectMany(step => step.AllTerms).ToList();
        var references = programs.SelectMany(view => view.References).ToList();
        var media = programs.SelectMany(view => view.Media).ToList();
        return new SortedDictionary<string, string>(StringComparer.Ordinal)
        {
            ["quests"] = Text(views.Count),
            ["programs"] = Text(programs.Count),
            ["actions"] = Text(steps.Count),
            ["tasks"] = Text(tasks.Count),
            ["tasks with 2+ actions"] = Text(multi.Count),
            ["scattered"] = Text(scattered.Count),
            ["scattered in exactly 2 runs"] = Text(scattered.Count(task => task.Runs.Count == 2)),
            ["runs per scattered task"] = string.Join(" ", scattered.GroupBy(task => task.Runs.Count)
                .OrderBy(group => group.Key).Select(group => Text(group.Key) + ":" + Text(group.Count()))),
            ["state references outside slot 0"] = Text(terms.Count(term => term.Slot >= 1 && term.IsStateReference)),
            ["foe operands"] = Text(terms.Count(term => term.IsFoeReference)),
            ["action messages"] =
                Text(steps.Count(step => step.Action.MessageKind != DaggerfallQbnMessageKind.None)),
            ["NPC FACTION.TXT links"] = Text(references.Count(reference =>
                reference.Kind is DaggerfallQuestReferenceKind.Faction or DaggerfallQuestReferenceKind.Individual)),
            ["permanent places"] = Text(references.Count(reference => reference.Kind == DaggerfallQuestReferenceKind.Place)),
            ["quest starts"] = Text(programs.Sum(view => view.Starts.Count)),
            ["HUD faces"] = Text(media.Count(use => use.Kind == DaggerfallQuestMediaKind.Face)),
            ["videos"] = Text(media.Count(use => use.Kind == DaggerfallQuestMediaKind.Movie)),
            ["sounds"] = Text(media.Count(use => use.Kind == DaggerfallQuestMediaKind.Sound)),
            ["always-group actions"] = Text(programs.Sum(view => view.Always?.Steps.Count ?? 0)),
            ["other-group actions"] = Text(programs.Sum(view => view.Other?.Steps.Count ?? 0))
        };
    }

    private static List<DaggerfallQuestView> Views(string arena2, DaggerfallQbnBuild build)
    {
        var index = DaggerfallQuestReferenceIndex.ForDataRoot(ArchiveReader.Opener, arena2);
        return [.. LoadAll(arena2, build).Select(quest => DaggerfallQuestView.Build(quest, index))];
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A0C00Y10FirstPromptQuotesMessage1025(bool steam)
    {
        var dataRoot = steam ? RequireSteam() : RequireCd();
        var build = steam ? DaggerfallQbnBuild.Release107 : DaggerfallQbnBuild.Release10;
        var opcodes = DaggerfallQbnOpcodes.ForDataRoot(dataRoot, build);
        var view = DaggerfallQuestView.Build(DaggerfallQuestFile.Load(dataRoot, "A0C00Y10", opcodes));
        var step = view.Steps[0];
        Assert.Equal(29, step.Opcode);
        Assert.Equal(-1, step.Action.MessageWord);
        Assert.StartsWith("  message 1025 \"This could get ugly, not as ugly as you", step.MessageText,
            StringComparison.Ordinal);
        var question = Assert.Single(view.Messages, m => m.Id == 1025);
        Assert.Contains(question.Uses, use => use.RecordIndex == 0 && use.Source == DaggerfallQbnMessageSource.Prompt);
    }

    [Fact]
    public void Steam_TheViewsCensus_ReproducesTheRecordedFigures()
    {
        var census = Census(Views(RequireSteam(), DaggerfallQbnBuild.Release107));

        Assert.Equal(new SortedDictionary<string, string>(StringComparer.Ordinal)
        {
            ["quests"] = "234",
            ["programs"] = "232",
            ["actions"] = "5655",
            ["tasks"] = "2019",
            ["tasks with 2+ actions"] = "1242",
            ["scattered"] = "572",
            ["scattered in exactly 2 runs"] = "443",
            ["runs per scattered task"] = "2:443 3:113 4:12 5:2 7:1 8:1",
            ["state references outside slot 0"] = "2090",
            ["foe operands"] = "882",
            ["action messages"] = "746",
            ["NPC FACTION.TXT links"] = "146",
            ["permanent places"] = "30",
            ["quest starts"] = "30",
            ["HUD faces"] = "23",
            ["videos"] = "10",
            ["sounds"] = "2",
            ["always-group actions"] = "1136",
            ["other-group actions"] = "0"
        }, census);
    }

    [Fact]
    public void Cd_TheViewsCensus_ReproducesTheRecordedFigures()
    {
        var views = Views(RequireCd(), DaggerfallQbnBuild.Release10);
        var census = Census(views);

        Assert.Equal(new SortedDictionary<string, string>(StringComparer.Ordinal)
        {
            ["quests"] = "233",
            ["programs"] = "231",
            ["actions"] = "5737",
            ["tasks"] = "2050",
            ["tasks with 2+ actions"] = "1258",
            ["scattered"] = "556",
            ["scattered in exactly 2 runs"] = "433",
            ["runs per scattered task"] = "2:433 3:108 4:10 5:3 7:1 8:1",
            ["state references outside slot 0"] = "2120",
            ["foe operands"] = "897",
            ["action messages"] = "754",
            ["NPC FACTION.TXT links"] = "145",
            ["permanent places"] = "29",
            ["quest starts"] = "30",
            ["HUD faces"] = "22",
            ["videos"] = "9",
            ["sounds"] = "2",
            ["always-group actions"] = "1155",
            ["other-group actions"] = "2"
        }, census);

        // The CD's two actions whose slot 0 is an absent list entry (-2): both op 6.
        var other = views.Where(view => view.Other is not null)
            .SelectMany(view => view.Other!.Steps.Select(step => (view.Quest.Name, Step: step))).ToList();
        Assert.Equal("R0C11Y28#52 S0000999#58",
            string.Join(" ", other.Select(pair => pair.Name + "#" + Text(pair.Step.Index))));
        Assert.All(other, pair => Assert.Equal(6, pair.Step.Opcode));
    }

    [Fact]
    public void Steam_TheViewsCensus_UsesCountDatsOperandCount_TheFilesIsTheNearMiss()
    {
        // The near miss the design names: the file's operand count drops the 8 op-7 records' residue slots, which the
        // game resolves: 24 slots, 6 of them state references (slot 2 of each but O0B00Y00 #12 and O0B10Y00 #12;
        // measured by the package's scratch/residue_census.py), so the file's count reads 2,084 where the game has
        // 2,090.
        var terms = Views(RequireSteam(), DaggerfallQbnBuild.Release107).SelectMany(view => view.Steps)
            .SelectMany(step => step.Terms).ToList();

        Assert.Equal(24, terms.Count(term => term.IsResidue));
        Assert.Equal(6, terms.Count(term => term.IsResidue && term.IsStateReference));
        Assert.Equal(2084, terms.Count(term => !term.IsResidue && term.IsStateReference));
    }

    [Fact]
    public void Steam_EveryQuestBuildsADocument_InsideTheRowBudget_AndEveryLinkOpensWhatTheInstallHolds()
    {
        AssertEveryQuestBuildsADocument(RequireSteam(), DaggerfallQbnBuild.Release107, 234);
    }

    [Fact]
    public void Cd_EveryQuestBuildsADocument_InsideTheRowBudget_AndEveryLinkOpensWhatTheInstallHolds()
    {
        AssertEveryQuestBuildsADocument(RequireCd(), DaggerfallQbnBuild.Release10, 233);
    }

    private static void AssertEveryQuestBuildsADocument(string arena2, DaggerfallQbnBuild build, int expected)
    {
        var quests = LoadAll(arena2, build);
        var index = DaggerfallQuestReferenceIndex.ForDataRoot(ArchiveReader.Opener, arena2);
        var views = quests.Select(quest => DaggerfallQuestView.Build(quest, index)).ToList();
        var pairing = DaggerfallQuestPairing.Analyze(quests).ToDictionary(note => note.QuestName, StringComparer.Ordinal);
        var startedBy = DaggerfallQuestView.StartedBy(views);
        var files = new DirectoryInfo(arena2).EnumerateFiles().Select(file => file.Name)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var questIds = views.Select(view => DaggerfallRecordSource.QuestFormId(view.Quest.Name)).ToHashSet();
        // The route the index takes: the loose DAGGER.SND, else the 1.0 CD's, read out of PACKED.DAT.
        var sounds = DaggerfallSoundFile.OpenInDirectory(arena2)?.Count ?? 0;

        var pages = views.Select(view => DaggerfallQuestDocument.Build(view, arena2, 0,
            pairing.GetValueOrDefault(view.Quest.Name), startedBy.GetValueOrDefault(view.Quest.Name))).ToList();

        Assert.Equal(expected, pages.Count);
        Assert.All(pages, page => AssertLinksOpenWhatTheInstallHolds(page, files, questIds, sounds));
        var largest = pages.MaxBy(page => Rows(page.Document))!;
        TestContext.Current.TestOutputHelper?.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"largest document: {largest.Document.Domain.CatalogIdentity}, {Rows(largest.Document)} rows; {pages.Sum(page => page.Targets.Count)} link targets"));
        Assert.InRange(Rows(largest.Document), 100, 4_096);
    }

    private static void AssertLinksOpenWhatTheInstallHolds(DaggerfallQuestDocument page, HashSet<string> files,
        HashSet<uint> quests, int sounds)
    {
        var document = page.Document;
        var navigable = document.Links.Concat(document.Incoming).Select(reference => reference.Target)
            .OfType<InspectionTarget>().ToList();
        Assert.Equal(page.Targets.Count, document.Domain.TargetCount);
        Assert.Equal(Enumerable.Range(0, page.Targets.Count), navigable.Select(target => target.OccurrenceIndex));
        Assert.All(navigable, target => Assert.Same(document.Domain, target.Domain));
        Assert.All(page.Targets.Where(target => target.Kind == DaggerfallQuestLinkKind.Asset),
            target => Assert.Contains(target.FileName!, files));
        Assert.All(page.Targets.Where(target => target is
                { Kind: DaggerfallQuestLinkKind.Record, RecordType: DaggerfallRecordSource.QuestRecordType }),
            target => Assert.Contains(target.FormId, quests));
        Assert.All(page.Targets.Where(target => target.Kind == DaggerfallQuestLinkKind.Sound),
            target => Assert.InRange(target.SoundIndex, 0, sounds - 1));
    }

    /// <summary>Every row the document charges against Shared's budget, counted as StructuredDocument counts them.</summary>
    private static int Rows(StructuredDocument document)
    {
        return document.Facts.Count + document.Links.Count + document.Incoming.Count + document.Properties.Count +
               document.Sections.Sum(section => 1 + section.Properties.Count + section.Lines.Count);
    }
}
