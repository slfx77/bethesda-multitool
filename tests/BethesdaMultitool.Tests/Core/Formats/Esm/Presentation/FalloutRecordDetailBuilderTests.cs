using System.Globalization;
using BethesdaMultitool.CLI.Shared;
using BethesdaMultitool.CLI.Show;
using BethesdaMultitool.Core.EsmView;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.Presentation;
using BethesdaMultitool.Core.Formats.Fallout.Scripts;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Localization;
using Xunit;
using F = BethesdaMultitool.Tests.Core.Formats.Classic.FalloutRecordFixtures;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.Presentation;

/// <summary>
///     The Records panel's and <c>show</c>'s view of a Fallout install's scripts, message files and prototypes
///     (F12-SCRIPT-RECORDS, FalloutRecordDetailBuilder) over the fixture install: the listing a script record gives is
///     the one <c>export scripts</c> writes from the install; the conversation link only where the Dialogue tab shows
///     the script; the lines, files and carriers as links; a prototype's script word as a link to the record its line
///     names.
/// </summary>
public sealed class FalloutRecordDetailBuilderTests
{
    private const string Script = FalloutScriptRecordSource.RecordType;

    [Theory]
    [InlineData("Test", "TEST")]
    [InlineData("Quiet", "QUIET")]
    [InlineData("Twin", "TWIN")]
    [InlineData("STRAY", "STRAY")]
    [InlineData("U5383", "U5383")]
    public void AScriptsListingIsTheOneTheInstallGives(string editorId, string stem)
    {
        // The record view reads the list and the message files back from the records; export scripts reads them from
        // the install. Control: without them (no install) TEST's listing quotes no text, so the two differ there.
        ArgumentNullException.ThrowIfNull(stem);
        var records = F.Records();
        var name = stem + ".INT";
        using var files = F.Files();
        using var install = new FalloutScriptInstall(BethesdaGame.Fallout2, files);
        var file = FalloutScriptFile.Parse(install.Read(@"SCRIPTS\" + name)!, name, BethesdaGame.Fallout2);

        var model = Build(records, F.Record(records, Script, editorId));

        Assert.Equal(FalloutScriptListing.Write(file, install.ListingContext), Listing(model));
        if (stem == "TEST")
        {
            Assert.NotEqual(FalloutScriptListing.Write(file, FalloutScriptListingContext.None), Listing(model));
        }
    }

    [Fact]
    public void AScriptWithAReachedConversationOpensInTheDialogueTab()
    {
        // TEST reaches a reply: its Conversation section opens the Dialogue tab at its link and counts its steps and
        // lines. QUIET holds a reply only in a procedure nothing reaches: the Dialogue tab does not show it, so no
        // link. Near miss: the view's cost rule (any reply or option instruction) would give QUIET a dead link.
        var records = F.Records();
        var test = Build(records, F.Record(records, Script, "Test"));
        var quiet = Build(records, F.Record(records, Script, "Quiet"));

        var open = Assert.Single(Section(test, "Conversation").Entries, entry => entry.OpensInDialogue);
        Assert.Equal(0xFE000001u, open.LinkedFormId);
        Assert.Equal("Open in the Dialogue tab", open.Label);
        Assert.StartsWith("2: each Start", Value(test, "Conversation", "Steps"), StringComparison.Ordinal);
        Assert.Equal("3, 2 of them reached", Value(test, "Conversation", "Procedures with a line"));
        Assert.Equal("Orphan", Value(test, "Conversation", "Not reached"));

        Assert.DoesNotContain(Section(quiet, "Conversation").Entries, entry => entry.OpensInDialogue);
        Assert.StartsWith("None reached", Value(quiet, "Conversation", "Conversation"), StringComparison.Ordinal);
        Assert.Equal("Helper", Value(quiet, "Conversation", "Not reached"));
    }

    [Fact]
    public void AScriptsProceduresSayWhatTheyAre()
    {
        // Near miss: a procedure with a line counted as reached by being a handler's neighbour (Orphan follows Alpha).
        var records = F.Records();
        var items = Section(Build(records, F.Record(records, Script, "Test")), "Procedures").Entries.Single().Items!;

        Assert.Equal("handler, a line, reached", Assert.Single(items, item => item.Label == "talk_p_proc").Value);
        Assert.Equal("a line, reached", Assert.Single(items, item => item.Label == "Zulu").Value);
        Assert.Equal("", Assert.Single(items, item => item.Label == "Alpha").Value);
        Assert.Equal("a line nothing reaches", Assert.Single(items, item => item.Label == "Orphan").Value);
    }

    [Fact]
    public void AScriptsMessagesAreItsConstantPairsOnceInCodeOrder()
    {
        // TEST names list 1's 101 (reply), 103, 106, 104 (giq_option: the gate first), 105 (float_msg's message_str),
        // then Zulu's 102; 105 and 103 again are not listed twice. STRAY (not in SCRIPTS.LST) names 102 with no text.
        // Near misses: giq_option read from its first argument (the gate, 4, as the list); a text for an unlisted
        // script (TWIN's bytes, listed, say "Hello.").
        var records = F.Records();
        var test = Section(Build(records, F.Record(records, Script, "Test")), "Messages").Entries.Single().Items!;
        var stray = Section(Build(records, F.Record(records, Script, "STRAY")), "Messages").Entries.Single().Items!;

        Assert.Equal(
        [
            "list 1, message 101", "list 1, message 103", "list 1, message 106", "list 1, message 104",
            "list 1, message 105", "list 1, message 102"
        ], test.Select(item => item.Label));
        Assert.Equal(["Who are you?", "Goodbye.", "Sixth.", "Again.", "Floating.", "Hello."],
            test.Select(item => item.Value));
        var only = Assert.Single(stray);
        Assert.Equal("list 1, message 102", only.Label);
        Assert.StartsWith("No text", only.Value, StringComparison.Ordinal);
    }

    [Fact]
    public void AScriptsLinesFilesAndCarriersAreLinks()
    {
        // TEST's list 1 is DIALOG\Test.MSG's record; Quiet Guy's word names line 1 and is QUIET's carrier, Twin Guy's
        // names line 3, TWIN's SECOND line. Near misses: a 1-based word (line 1 read as line 0) makes Quiet Guy TEST's
        // carrier; a carrier rule on the first line alone loses Twin Guy.
        var records = F.Records();
        var test = Build(records, F.Record(records, Script, "Test"));
        var quiet = Build(records, F.Record(records, Script, "Quiet"));
        var twin = Build(records, F.Record(records, Script, "Twin"));

        var line = Assert.Single(Entry(test, "Identity", "SCRIPTS.LST lines").Items!);
        Assert.Equal(("Line 0, list 1", "Test.int ; a tester # local_vars=0"), (line.Label, line.Value));
        var file = Assert.Single(Entry(test, "Identity", "Message files").Items!);
        Assert.Equal(("List 1", "Test.MSG", (uint?)0x5711E313u), (file.Label, file.Value, file.LinkedFormId));
        Assert.Equal("None: no prototype's script word names its lines", Value(test, "Carried by", "Prototypes"));
        Assert.Equal(F.QuietGuy, Assert.Single(Entry(quiet, "Carried by", "Prototypes").Items!).LinkedFormId);
        Assert.Equal(F.TwinGuy, Assert.Single(Entry(twin, "Carried by", "Prototypes").Items!).LinkedFormId);
        Assert.Equal(2, Entry(twin, "Identity", "SCRIPTS.LST lines").Items!.Count);
        Assert.Equal(["Twin.MSG", "Twin.MSG"], Entry(twin, "Identity", "Message files").Items!.Select(i => i.Value));
    }

    [Fact]
    public void AnUnlistedScriptAndAnUnshippedNameSayWhatTheyLack()
    {
        // STRAY: no line, no message file, no carrier; its conversation still opens (the Dialogue tab shows unlisted
        // scripts). Gone: no bytes, so no conversation, procedures or listing.
        var records = F.Records();
        var stray = Build(records, F.Record(records, Script, "STRAY"));
        var gone = Build(records, F.Record(records, Script, "Gone"));

        Assert.StartsWith("No line names this script", Value(stray, "Identity", "SCRIPTS.LST lines"),
            StringComparison.Ordinal);
        Assert.DoesNotContain(stray.Sections, section => section.Title == "Carried by");
        Assert.Equal(0xFEF1B83Fu,
            Assert.Single(Section(stray, "Conversation").Entries, entry => entry.OpensInDialogue).LinkedFormId);

        Assert.Equal(@"Not shipped: SCRIPTS.LST names it, and no layer holds SCRIPTS\Gone.INT",
            Value(gone, "Identity", "File"));
        Assert.Equal(["Identity", "Carried by"], gone.Sections.Select(section => section.Title));
    }

    [Fact]
    public void APrototypesScriptIsALinkToTheRecordItsLineNames()
    {
        // Quiet Guy's word 0x04000001 is type 4, line 1: QUIET (0x56000002). Twin Guy's names Twin's second line,
        // whose record is Twin's (its first line's list number). A word past the list names nothing; "none" stays;
        // a tile has no script field and no Script section. Near miss: a 1-based word links TEST (0x56000001).
        var records = F.Records();
        records.GenericRecords.Add(new GenericEsmRecord
        {
            FormId = 0x51000009,
            RecordType = FalloutRecordSource.PrototypeRecordType,
            EditorId = "CRITTERS_00009",
            Fields = new Dictionary<string, object?> { ["Script"] = 0x04000009u }
        });

        var quietGuy = Build(records, Prototype(records, F.QuietGuy));
        var link = Section(quietGuy, "Script").Entries[0];

        Assert.Equal((RecordDetailEntryKind.Link, "Script", (uint?)0x56000002u),
            (link.Kind, link.Label, link.LinkedFormId));
        Assert.Equal("0x04000001: type 4, SCRIPTS.LST line 1", Value(quietGuy, "Script", "Script word"));
        Assert.Equal(0x56000003u,
            Section(Build(records, Prototype(records, F.TwinGuy)), "Script").Entries[0].LinkedFormId);
        Assert.Equal("SCRIPTS.LST line 9 names no script",
            Value(Build(records, Prototype(records, 0x51000009)), "Script", "Script"));
        Assert.Equal("none", Value(Build(records, Prototype(records, F.Nobody)), "Script", "Script"));
        Assert.DoesNotContain(Build(records, Prototype(records, F.Tile)).Sections,
            section => section.Title == "Script");
        Assert.Equal("Critter", Value(quietGuy, "Identity", "Family"));
    }

    [Fact]
    public void AMessageFileListsEveryEntryAndTheScriptsItServes()
    {
        // Twin.MSG holds 100 twice, a speech field on 101 and a text beginning with a bracket; it is the message list
        // of both of TWIN's lines. Near misses: a lookup by number shows "One again" alone; the speech field put in
        // brackets before the text ("[tw_101] Two") reads like 102's own "[laughs] Hi", which holds no speech field.
        var records = F.Records();
        var twin = Build(records, F.Record(records, FalloutMessageRecordSource.RecordType, "DIALOG_Twin"));
        var stuff = Build(records, F.Record(records, FalloutMessageRecordSource.RecordType, "GAME_Stuff"));

        var lines = Section(twin, "Lines").Entries.Single().Items!;
        Assert.Equal(["100", "101, speech tw_101", "100 (2nd)", "102"], lines.Select(item => item.Label));
        Assert.Equal(["One", "Two", "One again", "[laughs] Hi"], lines.Select(item => item.Value));
        var served = Entry(twin, "Identity", "Message list of").Items!;
        Assert.Equal(["list 3", "list 4"], served.Select(item => item.Value));
        Assert.All(served, item => Assert.Equal(0x56000003u, item.LinkedFormId));
        Assert.StartsWith("100: every copy is listed", Value(twin, "Identity", "Repeated numbers"),
            StringComparison.Ordinal);
        Assert.DoesNotContain(Section(stuff, "Identity").Entries, entry => entry.Label == "Message list of");
    }

    [Fact]
    public void AListingPastTheBoundIsCutWithItsCount()
    {
        // Near miss: a cut one line late or early, or a listing at the bound cut at all.
        var cut = FalloutRecordDetailBuilder.Cut("a\nb\nc\nd\ne\n", 3, F.Strings);

        Assert.Equal("a\nb\nc\n; 2 more lines: export scripts writes the whole listing\n", cut);
        Assert.Equal("a\nb\nc\n", FalloutRecordDetailBuilder.Cut("a\nb\nc\n", 3, F.Strings));
    }

    [Fact]
    public void ThePanelsPresenterBuildsTheScriptView()
    {
        // The Records panel reaches the view through RecordDetailPresenter.TryBuildForRecord (its GenericEsmRecord
        // arm), not only `show` through TryBuildForLookup. Near misses: the arm deleted (false, the reflection route's
        // raw fields); a general classic arm asked first (CLASSIC-RECORD-VIEWS' fields list: one "Fields" section, no
        // Conversation and no link row).
        var records = F.Records();
        var test = F.Record(records, Script, "Test");

        Assert.True(RecordDetailPresenter.TryBuildForRecord(test, records, records.CreateResolver(), out var model));
        Assert.NotNull(model);

        Assert.Equal(Build(records, test).Sections.Select(section => section.Title),
            model.Sections.Select(section => section.Title));
        Assert.Equal(["Identity", "Conversation", "Carried by", "Procedures", "Messages", "Listing"],
            model.Sections.Select(section => section.Title));
        Assert.Equal(0xFE000001u,
            Assert.Single(RecordDetailPropertyAdapter.Convert(model), row => row.OpensInDialogue).LinkedFormId);
    }

    [Fact]
    public void ShowAndThePanelReadTheSameModel()
    {
        // `show Test` finds the script by its EditorID through the presenter; it prints the counts and leaves the
        // Records panel's link row out; the panel's rows keep that row as the link to the Dialogue tab. Near miss: the
        // adapter dropping the mark draws "Open in the Dialogue tab" as a plain row.
        var records = F.Records();
        Assert.True(RecordDetailPresenter.TryBuildForLookup(records, records.CreateResolver(), null, "Test",
            out var model));

        var shown = CliHelpers.CaptureSpectreOutput(console =>
        {
            console.Profile.Width = 200;
            SharedRecordDetailShowRenderer.Render(console, model!);
        });
        var rows = RecordDetailPropertyAdapter.Convert(model!);

        Assert.Contains("Procedures with a line", shown, StringComparison.Ordinal);
        Assert.DoesNotContain("Open in the Dialogue tab", shown, StringComparison.Ordinal);
        var open = Assert.Single(rows, row => row.OpensInDialogue);
        Assert.Equal(0xFE000001u, open.LinkedFormId);
    }

    [Fact]
    public void TheWordsComeFromTheCatalogAndOnlyFalloutIsBuilt()
    {
        // Every section title of a pseudo-localized build differs from the English one (no literal word); the same
        // record in another game's collection is not built. Near miss: a builder keyed on the signature alone. The
        // presenter is asked with New Vegas, a game no classic view takes: a Daggerfall collection's generic record
        // takes CLASSIC-RECORD-VIEWS' fields list once that package is in (build 70), which is not this builder.
        var records = F.Records();
        var test = F.Record(records, Script, "Test");
        var pseudo = ApplicationStrings.Create(CultureInfo.GetCultureInfo("en-US"), pseudoLocalize: true);

        Assert.True(FalloutRecordDetailBuilder.TryBuild(test, records, records.CreateResolver(), pseudo,
            out var localized));
        var english = Build(records, test);
        Assert.All(localized!.Sections.Zip(english.Sections),
            pair => Assert.NotEqual(pair.Second.Title, pair.First.Title));

        var daggerfall = new RecordCollection { Game = BethesdaGame.Daggerfall };
        daggerfall.GenericRecords.Add(test);
        var newVegas = new RecordCollection { Game = BethesdaGame.FalloutNewVegas };
        newVegas.GenericRecords.Add(test);
        Assert.False(FalloutRecordDetailBuilder.TryBuild(test, daggerfall, daggerfall.CreateResolver(), out _));
        Assert.False(FalloutRecordDetailBuilder.TryBuild(test, newVegas, newVegas.CreateResolver(), out _));
        Assert.False(RecordDetailPresenter.TryBuildForRecord(test, newVegas, newVegas.CreateResolver(), out _));
        Assert.False(RecordDetailPresenter.TryBuildForLookup(newVegas, newVegas.CreateResolver(), null, "Test",
            out _));
    }

    private static RecordDetailModel Build(RecordCollection records, GenericEsmRecord record)
    {
        Assert.True(FalloutRecordDetailBuilder.TryBuild(record, records, records.CreateResolver(), F.Strings,
            out var model));
        return model!;
    }

    private static GenericEsmRecord Prototype(RecordCollection records, uint formId)
    {
        return records.GenericRecords.Single(record => record.FormId == formId);
    }

    private static RecordDetailSection Section(RecordDetailModel model, string title)
    {
        return Assert.Single(model.Sections, section => section.Title == title);
    }

    private static RecordDetailEntry Entry(RecordDetailModel model, string section, string label)
    {
        return Assert.Single(Section(model, section).Entries, entry => entry.Label == label);
    }

    private static string? Value(RecordDetailModel model, string section, string label)
    {
        return Entry(model, section, label).Value;
    }

    private static string? Listing(RecordDetailModel model)
    {
        return Assert.Single(Section(model, "Listing").Entries).Value;
    }
}
