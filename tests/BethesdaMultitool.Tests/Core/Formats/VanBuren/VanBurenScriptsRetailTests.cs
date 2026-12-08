using System.Globalization;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using BethesdaMultitool.Core.Formats.VanBuren;
using BethesdaMultitool.Core.Localization;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.VanBuren;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of the staged Van Buren prototype's compiled scripts (VB-SCRIPTS) against
///     the read of 2026-12-02 and its independent verification (TestOutput/format-census-20261202/reads/
///     vb-compiled-scripts: READ.md, verify/VERIFY.md and their outputs summary.tsv, trees.txt, coverage.txt,
///     v_amx.txt, v_dialogue.txt), every number taken from there or from the package's own read-only census
///     (tools/run5.py, run7.py), none from the code under test.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class VanBurenScriptsRetailTests
{
    private static readonly string[] StartLink = ["RL1_N1"];

    private static string RequireRoot()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.Classics.VanBuren();
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("Van Buren"));
        return root;
    }

    /// <summary>Every type-300 and type-1200 entry of Scripts.grp that resource.rht names, parsed.</summary>
    private static List<(string Name, uint Type, int Size, VanBurenSmallScript Script)> Scripts(string root)
    {
        var index = VanBurenRecordSource.ReadResourceIndex(root);
        var bytes = VanBurenRecordSource.ReadInstallFile(root, VanBurenRecordSource.ScriptArchivePath);
        Assert.NotNull(index);
        Assert.NotNull(bytes);
        var archive = VanBurenGrpArchive.Parse(bytes, "Scripts.grp");
        var scripts = new List<(string, uint, int, VanBurenSmallScript)>();
        foreach (var entry in archive.Entries)
        {
            if (index.Lookup("Scripts", entry.Index) is not
                { TypeId: VanBurenRecordSource.DialogueScriptType or VanBurenRecordSource.EntityScriptType } named)
            {
                continue;
            }

            var script = VanBurenSmallScript.Parse(bytes.AsSpan((int)entry.Offset, entry.Size), named.Name);
            scripts.Add((named.Name, named.TypeId, entry.Size, script));
        }

        return scripts;
    }

    /// <summary>
    ///     All 119 scripts parse (83 entity and map scripts, 36 conversations), the 119 entries of Scripts.grp's 121
    ///     that carry the magic (the other two are globals and locals, INI text); each image is its entry, flags 2,
    ///     stp = hea + 16,384; 54,626 targets, none off an instruction; 13,037 publics; 16,133 functions. F3.exe
    ///     refuses 15 calls: 14 three-argument FloatingSpeechText (13 in 04 Marie) and one two-argument GetGlobal
    ///     (07 Nemonik). Near misses: 24-byte records (the publics would not land on PROCs), image-relative targets
    ///     (17,714 of 54,626), a BOUNDS of no operand (the operand table test pins it).
    /// </summary>
    [Fact]
    public void EveryScriptParses_ItsTargetsLandOnInstructions()
    {
        var root = RequireRoot();
        var scripts = Scripts(root);
        var bytes = VanBurenRecordSource.ReadInstallFile(root, VanBurenRecordSource.ScriptArchivePath)!;
        var archive = VanBurenGrpArchive.Parse(bytes, "Scripts.grp");

        Assert.Equal(119, scripts.Count);
        Assert.Equal(36, scripts.Count(static script => script.Type == 300));
        Assert.Equal(121, archive.Entries.Count);
        Assert.Equal(119, archive.Entries.Count(entry =>
            VanBurenSmallScript.IsSmallScript(bytes.AsSpan((int)entry.Offset, entry.Size))));
        Assert.All(scripts, static script =>
        {
            Assert.Equal(script.Size, script.Script.Size);
            Assert.Equal(VanBurenSmallScript.DebugFlag, script.Script.Flags);
            Assert.Equal(16_384, script.Script.StackTop - script.Script.HeapOffset);
        });
        Assert.Equal(54_626, scripts.Sum(static script => script.Script.TargetCount));
        Assert.Equal(0, scripts.Sum(static script => script.Script.StrayTargetCount));
        Assert.Equal(13_037, scripts.Sum(static script => script.Script.Publics.Count));
        Assert.Equal(16_133, scripts.Sum(static script => script.Script.Functions.Count));

        var refused = scripts.SelectMany(static script => script.Script.Calls.Where(VanBurenSmallNatives.IsRefused)
            .Select(call => (script.Name, call.Name))).ToList();
        Assert.Equal(15, refused.Count);
        Assert.Equal(14, refused.Count(static call => call.Item2 == "FloatingSpeechText"));
        Assert.Equal(13, refused.Count(static call => call.Item1 == "04 Marie"));
        Assert.Equal(("07 Nemonik", "GetGlobal"), Assert.Single(refused, static call => call.Item2 == "GetGlobal"));
    }

    /// <summary>
    ///     The 36 conversations rebuilt from their code: 504 nodes, 642 lines, 1,676 replies, every one linked (608
    ///     name EndDialogue, 602 only it); each enters at RL1_N1 and none calls N1 (VERIFY 46). Near miss: N1 as the
    ///     entry.
    /// </summary>
    [Fact]
    public void TheConversationsAreRebuiltFromTheirCode()
    {
        var conversations = Scripts(RequireRoot()).Where(static script => script.Type == 300)
            .Select(static script => VanBurenDialogueScript.Read(script.Script)).ToList();
        var replies = conversations.SelectMany(static dialogue => dialogue.Nodes)
            .SelectMany(static node => node.Replies).ToList();

        Assert.Equal(36, conversations.Count);
        Assert.Equal(504, conversations.Sum(static dialogue => dialogue.Nodes.Count));
        Assert.Equal(642, conversations.Sum(static dialogue => dialogue.LineCount));
        Assert.Equal(1_676, replies.Count);
        Assert.All(replies, static reply => Assert.NotEmpty(reply.Link.Alternatives));
        Assert.Equal(608, replies.Count(static reply =>
            reply.Link.Alternatives.Any(static way => way.Kind == VanBurenDialogueEventKind.End)));
        Assert.Equal(602, replies.Count(static reply =>
            reply.Link.Alternatives.All(static way => way.Kind == VanBurenDialogueEventKind.End)));
        Assert.All(conversations, static dialogue =>
        {
            Assert.Equal(StartLink, dialogue.StartCalls);
            Assert.False(dialogue.IsCalled(1));
        });
    }

    /// <summary>
    ///     ⚑ The ids are ONE-BASED, as GENT's: a node line's id names a {c255} (NPC) string on 583 of 642 (zero-based
    ///     223) and a reply's a {c16711680} (player) string on 1,474 of 1,676 (zero-based 853).
    /// </summary>
    [Fact]
    public void TheIdsAreOneBased_TheColorCodesSaySo()
    {
        var root = RequireRoot();
        var table = VanBurenRecordSource.ReadStringTable(root)!;
        var conversations = Scripts(root).Where(static script => script.Type == 300)
            .Select(static script => VanBurenDialogueScript.Read(script.Script)).ToList();
        var lines = conversations.SelectMany(static dialogue => dialogue.Nodes)
            .SelectMany(static node => node.Lines).Select(static line => line.StringId).ToList();
        var replies = conversations.SelectMany(static dialogue => dialogue.Nodes)
            .SelectMany(static node => node.Replies).Select(static reply => reply.Registration.StringId).ToList();

        Assert.Equal(583, Colored(table, lines, "{c255}", 0));
        Assert.Equal(223, Colored(table, lines, "{c255}", 1));
        Assert.Equal(1_474, Colored(table, replies, "{c16711680}", 0));
        Assert.Equal(853, Colored(table, replies, "{c16711680}", 1));
    }

    /// <summary>
    ///     The Dialogue tab's view over the install as it loads: 36 conversations, 468 nodes (each N1 left out), 642
    ///     lines, 1,640 replies (N1's 36 are the Starts), 1,509 rows. The speakers: GMC Soldier (Corporal Armstrong's
    ///     template), "Bobby, Testocles" (two templates name 00_Testocles), Frank; 33 conversations no template names.
    ///     Armstrong's Start: N2 behind LC1_R1_N1's GetGlobal("00_Vault_Door_Seen"), else N8. 04 Marie's Start: N2,
    ///     else 13 ends whose bark F3.exe refuses. 00 Frank's N2 offers one reply, the one direct reply of 992 whose
    ///     link does something: its Details show the link's action, LA1_R1_N2's SetGlobal("00_Talked_Frank", 1).
    /// </summary>
    [Fact]
    public async Task TheDialogueTabShowsEveryConversation()
    {
        var root = RequireRoot();
        using var result = await ClassicGameAnalyzer.LoadAsync(root, TestContext.Current.CancellationToken);
        var strings = ApplicationStrings.Create(CultureInfo.GetCultureInfo("en-US"));

        var view = VanBurenDialogueView.Read(root, result.Records, strings, TestContext.Current.CancellationToken);

        Assert.Equal(new VanBurenDialogueCounts(36, 468, 642, 1_640, 1_509), view.Counts);
        Assert.Equal("GMC Soldier", Speaker(view, "00 Corporal Armstrong"));
        Assert.Equal("Bobby, Testocles", Speaker(view, "00_Testocles"));
        Assert.Equal("Frank", Speaker(view, "00 Frank"));
        Assert.Equal(33, view.Conversations.Count(conversation => conversation.Templates.Count == 0));

        // Speakers show without resource.rht's stored number (review update 141): 04 Marie reads Marie, and no shown
        // speaker starts with a digit, so none of the 34 numbered names collides once the number is dropped.
        Assert.Equal("Marie", Speaker(view, "04 Marie"));
        Assert.DoesNotContain(view.Conversations,
            conversation => view.Names.GetDisplayName(conversation.SpeakerFormId) is { Length: > 0 } shown &&
                            char.IsAsciiDigit(shown[0]));

        var armstrong = Start(view, "00 Corporal Armstrong");
        Assert.Equal(2, armstrong.Count);
        Assert.StartsWith("Leads to N2: ", armstrong[0].Info.Classic!.Note(strings), StringComparison.Ordinal);
        Assert.StartsWith("Leads to N8: ", armstrong[1].Info.Classic!.Note(strings), StringComparison.Ordinal);
        Assert.Equal("LC1_R1_N1: GetGlobal(\"00_Vault_Door_Seen\")",
            armstrong[0].Info.Classic!.Conditions().Lines[0].Text);
        Assert.Equal("Otherwise: only when the rows before it did not run",
            armstrong[1].Info.Classic!.Conditions().Lines[0].Text);

        var marie = Start(view, "04 Marie");
        Assert.Equal(14, marie.Count);
        const string refusedEnd = "Ends the conversation. F3.exe refuses a call its actions make: see Details.";
        Assert.Equal(13, marie.Count(row => row.Info.Classic!.Note(strings) == refusedEnd));

        var frank = Assert.Single(view.ExtraTopics, static topic =>
            topic.Topic?.Classic is VanBurenDialogueTopic { Conversation.Name: "00 Frank", Node.Function: "N2" });
        Assert.Contains("LA1_R1_N2: SetGlobal(\"00_Talked_Frank\", 1)",
            frank.Topic!.Classic!.StepDetails().Select(static row => row.Value));
    }

    /// <summary>
    ///     The records: 119 VSCR; 4 templates name a conversation and 58 an entity script; Corporal Armstrong's
    ///     conversation is 00 Corporal Armstrong.dlg (FormID 0x65DB1FA2: 8 nodes, 7 lines, 30 replies); 04 Marie's
    ///     (0x659A195E) holds 13 refused calls; both 10 Caravaner scripts are kept (0x655DF743 .dlg, 0x659B21AA .amx).
    /// </summary>
    [Fact]
    public async Task TheRecordsHoldEveryScript()
    {
        var root = RequireRoot();
        using var result = await ClassicGameAnalyzer.LoadAsync(root, TestContext.Current.CancellationToken);
        var records = result.Records.GenericRecords;
        var scripts = records.Where(static record => record.RecordType == VanBurenRecordSource.ScriptRecordType)
            .ToList();

        Assert.Equal(119, scripts.Count);
        Assert.Equal(4, records.Count(static record =>
            record.Fields.ContainsKey(VanBurenRecordSource.DialogueScriptField)));
        Assert.Equal(58, records.Count(static record =>
            record.Fields.ContainsKey(VanBurenRecordSource.EntityScriptField)));

        var armstrong = Assert.Single(scripts, static record => record.EditorId == "00_Corporal_Armstrong_dlg");
        Assert.Equal(0x65DB1FA2u, armstrong.FormId);
        Assert.Equal(8, armstrong.Fields["Nodes"]);
        Assert.Equal(7, armstrong.Fields["NodeLines"]);
        Assert.Equal(30, armstrong.Fields["Replies"]);
        Assert.Equal("RL1_N1", armstrong.Fields["StartLink"]);

        var marie = Assert.Single(scripts, static record => record.FormId == 0x659A195Eu);
        Assert.Equal("04 Marie.dlg", marie.Fields["Script"]);
        Assert.True(marie.Fields.ContainsKey("Refused13"));
        Assert.False(marie.Fields.ContainsKey("Refused14"));
        Assert.Contains(scripts, static record => record.FormId == 0x655DF743u);
        Assert.Contains(scripts, static record => record.FormId == 0x659B21AAu);
        Assert.Equal(15, scripts.Sum(static record => record.Fields.Keys.Count(static key =>
            key.StartsWith("Refused", StringComparison.Ordinal))));
    }

    private static int Colored(VanBurenStringTable table, List<int?> ids, string code, int shift)
    {
        return ids.Count(id => id is { } value &&
                               VanBurenRecordSource.Resolve(table, (uint)(value + shift)) is { } text &&
                               text.StartsWith(code, StringComparison.Ordinal));
    }

    private static string? Speaker(VanBurenDialogueView view, string name)
    {
        var conversation = Assert.Single(view.Conversations, conversation => conversation.Name == name);
        return view.Names.GetDisplayName(conversation.SpeakerFormId);
    }

    private static List<InfoDialogueNode> Start(VanBurenDialogueView view, string name)
    {
        var conversation = Assert.Single(view.Conversations, conversation => conversation.Name == name);
        return view.Tree.QuestTrees[conversation.QuestFormId].Topics[0].InfoChain;
    }
}
