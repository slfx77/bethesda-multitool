using System.Globalization;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.VanBuren;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Localization;
using BethesdaMultitool.Tests.Core.Formats.VanBuren;
using Xunit;
using F = BethesdaMultitool.Tests.Core.Formats.VanBuren.VanBurenScriptFixtures;

namespace BethesdaMultitool.Tests.Core.Formats.Classic;

/// <summary>
///     <see cref="VanBurenRecordSource" />'s VSCR records and the templates' EEOV script names (VB-SCRIPTS) over the
///     synthetic install of <see cref="VanBurenScriptFixtures.WriteInstall" />, and the Dialogue view read from that
///     install. The FormIDs are literals worked outside the code (FNV-1a of the upper-cased key, folded by its high
///     half, low 24 bits; the package's tools/fnv.py), never the production hash called again.
/// </summary>
public sealed class VanBurenScriptRecordsTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("bmt-vanburen-scripts-").FullName;

    /// <inheritdoc />
    public void Dispose()
    {
        Directory.Delete(_root, true);
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private RecordCollection Populate()
    {
        F.WriteInstall(_root);
        var records = new RecordCollection { Game = BethesdaGame.VanBuren };
        VanBurenRecordSource.Populate(_root, records, Token);
        return records;
    }

    private static GenericEsmRecord Named(RecordCollection records, string editorId)
    {
        return Assert.Single(records.GenericRecords, record => record.EditorId == editorId);
    }

    /// <summary>
    ///     One VSCR per entry whose magic says it is a script: the conversation, the entity and the entry resource.rht
    ///     does not name; not the INI text, and not the conversation whose header is big-endian (no magic at +4). Near
    ///     misses: detecting by the tag (the INI's "[Glo" and the scripts' size bytes), dropping the unnamed script.
    /// </summary>
    [Fact]
    public void EveryCompiledScriptBecomesARecord()
    {
        var byType = Populate().GenericRecords
            .GroupBy(static record => record.RecordType)
            .ToDictionary(static group => group.Key, static group => group.Count(), StringComparer.Ordinal);

        Assert.Equal(
            new Dictionary<string, int>(StringComparer.Ordinal)
            {
                ["VCRT"] = 1,
                ["VSCR"] = 3,
                ["VSTF"] = 7
            },
            byType);
    }

    /// <summary>
    ///     ⚑ The conversation's record: key Talk.dlg (the name the game loads; FormID 0x65434417), its resource type
    ///     300 labeled "Dialogue script", its source and include, its header's blocks (code 2,204 bytes, data 468,
    ///     16,384 of stack and heap), its 25 functions, 7 publics and 8 natives, the refused bark
    ///     ("LA2_R1_N1: FloatingSpeechText 3/6") and its conversation's counts. Near miss: the type-1200 twin of the
    ///     same name keyed alike (one FormID for two records).
    /// </summary>
    [Fact]
    public void AConversationScriptsRecordHoldsWhatWasRead()
    {
        var records = Populate();
        var talk = Named(records, "Talk_dlg");

        Assert.Equal(0x65434417u, talk.FormId);
        Assert.Equal("VSCR", talk.RecordType);
        Assert.Null(talk.FullName);
        Assert.Equal("Talk.dlg", talk.Fields["Script"]);
        Assert.Equal("Scripts", talk.Fields["Group"]);
        Assert.Equal(1, talk.Fields["Entry"]);
        Assert.Equal(300u, talk.Fields["ResourceType"]);
        Assert.Equal(F.SourcePath, talk.Fields["Source"]);
        Assert.Equal(F.IncludePath, talk.Fields["Include1"]);
        Assert.Equal(6, talk.Fields["FileVersion"]);
        Assert.Equal(6, talk.Fields["AmxVersion"]);
        Assert.Equal(2, talk.Fields["Flags"]);
        Assert.Equal(2_204, talk.Fields["CodeBytes"]);
        Assert.Equal(468, talk.Fields["DataBytes"]);
        Assert.Equal(16_384, talk.Fields["StackHeapBytes"]);
        Assert.Equal(25, talk.Fields["Functions"]);
        Assert.Equal("OnStartDialogue", talk.Fields["Public1"]);
        Assert.Equal("NU3_N3", talk.Fields["Public7"]);
        Assert.False(talk.Fields.ContainsKey("Public8"));
        Assert.Equal("SetGlobal", talk.Fields["Native8"]);
        Assert.Equal(0, talk.Fields["PublicVariables"]);
        Assert.Equal("LA2_R1_N1: FloatingSpeechText 3/6", talk.Fields["Refused1"]);
        Assert.False(talk.Fields.ContainsKey("Refused2"));
        Assert.Equal(3, talk.Fields["Nodes"]);
        Assert.Equal(3, talk.Fields["NodeLines"]);
        Assert.Equal(3, talk.Fields["Replies"]);
        Assert.Equal("RL1_N1", talk.Fields["StartLink"]);
        ClassicRecordFieldLabelsTests.CheckField(BethesdaGame.VanBuren, talk, "Resource Type", "Dialogue script",
            "0x0000012C");
    }

    /// <summary>
    ///     The entity script of the same name is Talk.amx (FormID 0x65C420BF), labeled "Entity script"; it holds no
    ///     conversation fields and no refused call (its bark passes the six arguments F3.exe checks). The script
    ///     resource.rht does not name keys on its archive entry (Scripts\00003.BIN, FormID 0x6526898B) with no Script
    ///     or ResourceType field.
    /// </summary>
    [Fact]
    public void AnEntityScriptAndAnUnnamedOneAreKeptApart()
    {
        var records = Populate();
        var entity = Named(records, "Talk_amx");

        Assert.Equal(0x65C420BFu, entity.FormId);
        Assert.Equal(1_200u, entity.Fields["ResourceType"]);
        Assert.Equal("OnCreate", entity.Fields["Public1"]);
        Assert.Equal(1, entity.Fields["PublicVariables"]);
        Assert.False(entity.Fields.ContainsKey("Nodes"));
        Assert.False(entity.Fields.ContainsKey("Refused1"));
        ClassicRecordFieldLabelsTests.CheckField(BethesdaGame.VanBuren, entity, "Resource Type", "Entity script",
            "0x000004B0");

        var unnamed = Named(records, "Scripts_00003_BIN");
        Assert.Equal(0x6526898Bu, unnamed.FormId);
        Assert.Equal("00003.BIN", unnamed.Fields["EntryName"]);
        Assert.False(unnamed.Fields.ContainsKey("Script"));
        Assert.False(unnamed.Fields.ContainsKey("ResourceType"));
    }

    /// <summary>
    ///     A template's EEOV names its conversation and its entity script at body + 13 (Critters_TMTalker: Talk and
    ///     Talk.amx). Near miss: the same names written at body + 12 read as none, not as a garbled pair.
    /// </summary>
    [Fact]
    public void ATemplateNamesItsScriptsFromEeov()
    {
        var template = Named(Populate(), "Critters_TMTalker");

        Assert.Equal(0x6394D385u, template.FormId);
        Assert.Equal("Talker", template.FullName);
        Assert.Equal(F.ConversationName, template.Fields["DialogueScript"]);
        Assert.Equal("Talk.amx", template.Fields["EntityScript"]);

        var shifted = F.TemplateNaming(F.ConversationName, "Talk.amx", 8, 12);
        Assert.Equal((string.Empty, string.Empty),
            VanBurenRecordSource.ReadEeovScripts(shifted, VanBurenEntityTemplate.Parse(shifted, "shifted")));
    }

    /// <summary>
    ///     The Dialogue view read from the install: its root from F3.exe (and from a folder inside it), one
    ///     conversation (the big-endian "Broken" type-300 entry does not parse and shows nothing), its speaker the
    ///     template's name and its record linked. A folder in no Van Buren install has no root and an empty view.
    /// </summary>
    [Fact]
    public void TheDialogueViewReadsTheInstall()
    {
        var records = Populate();
        var strings = ApplicationStrings.Create(CultureInfo.GetCultureInfo("en-US"));

        Assert.Equal(Path.GetFullPath(_root), VanBurenDialogueView.InstallRootOf(Path.Combine(_root, "F3.exe")));
        var view = VanBurenDialogueView.Read(Path.Combine(_root, "F3.exe"), records, strings, Token);

        Assert.Equal(1, view.Counts.Conversations);
        var conversation = Assert.Single(view.Conversations);
        Assert.Equal("Talk.dlg", conversation.Key);
        Assert.Equal(0x65434417u, conversation.RecordFormId);
        Assert.Equal("Talker", view.Names.GetDisplayName(conversation.SpeakerFormId));

        // A folder inside the install resolves to it (the locator walks up); a folder in no install has no root.
        Assert.Equal(Path.GetFullPath(_root),
            VanBurenDialogueView.InstallRootOf(Directory.CreateDirectory(Path.Combine(_root, "data", "x")).FullName));
        var elsewhere = Directory.CreateTempSubdirectory("bmt-vanburen-none-").FullName;
        try
        {
            Assert.Null(VanBurenDialogueView.InstallRootOf(elsewhere));
            Assert.Equal(0, VanBurenDialogueView.Read(elsewhere, records, strings, Token).Counts.Conversations);
        }
        finally
        {
            Directory.Delete(elsewhere, true);
        }
    }
}
