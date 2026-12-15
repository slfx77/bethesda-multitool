using BethesdaMultitool.Core.Analysis;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Core.Formats.VanBuren;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Classic;

/// <summary>
///     <see cref="VanBurenRecordSource" /> over a synthetic install shaped after the Dec 9 2003 build (VB-OPEN,
///     2026-11-29). The FormIDs are literals worked outside the code under test (FNV-1a of the upper-cased key, folded
///     by its high half, low 24 bits; <c>tools/m14_test_literals.py</c>), never the production hash called again. Each
///     test names the wrong rule it catches.
/// </summary>
public sealed class VanBurenRecordSourceTests : IDisposable
{
    /// <summary>The string table: id 1 first, id 4 empty.</summary>
    private static readonly string[] Strings =
    [
        "Single Player",
        "9mm FMJ",
        "9mm FMJ ammunition.",
        "",
        "{c255}Hello, <CHARNAME>.",
        "Bobby",
        "You see a young man."
    ];

    private static readonly uint[] AmmoIds = [2, 3, 0, 0];
    private static readonly uint[] BobbyIds = [6, 7, 4, 4];
    private static readonly uint[] NoIds = [0, 0, 0, 0];
    private static readonly uint[] PastTheTableIds = [99, 0, 0, 0];

    private readonly string _root = Directory.CreateTempSubdirectory("bmt-vanburen-records-").FullName;

    /// <inheritdoc />
    public void Dispose()
    {
        Directory.Delete(_root, true);
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>
    ///     The five templates every test starts from: three the index names (ammunition, a critter, a weapon), one it
    ///     does not (a container whose name id is past the table) and one whose chunk lengths leave out their header.
    /// </summary>
    private static List<(string Group, string? Name, byte[] Payload)> Entries()
    {
        return
        [
            ("_AMO", "Ammo9mm",
                VanBurenSyntheticInstall.Template("GD_Ammo_9mm", "AM_9mm_FMJ_INV.dds", string.Empty, AmmoIds, "GIAM")),
            ("_CRT", "Critters00_TMBobby",
                VanBurenSyntheticInstall.Template("HumMNor", string.Empty, string.Empty, BobbyIds, "GCRE")),
            ("_WEA", "Weapons9mm_Autoloader",
                VanBurenSyntheticInstall.Template("GD_WP_9mmAutoloader", "WP_9mmAutoloader_INV.dds",
                    "WP_9mmAutoloader_ACT.dds", NoIds, "GIWP")),
            ("_CON", null,
                VanBurenSyntheticInstall.Template("DS_Vault_Props{1}Box_blue", string.Empty, string.Empty,
                    PastTheTableIds, "GOBJ")),
            ("_USE", "DS_PropsTechGenerator",
                VanBurenSyntheticInstall.Template("DS_Tech_Props{5}Generator", string.Empty, string.Empty, NoIds,
                    "GOBJ", lengthCountsBodyOnly: true))
        ];
    }

    private RecordCollection Populate()
    {
        var records = new RecordCollection();
        VanBurenRecordSource.Populate(_root, records, Token);
        return records;
    }

    private static GenericEsmRecord Named(RecordCollection records, string editorId)
    {
        return Assert.Single(records.GenericRecords, record => record.EditorId == editorId);
    }

    /// <summary>
    ///     One record per template that walks and one per NON-EMPTY string. Near misses: building the malformed
    ///     <c>_USE</c> template from the lenient reader (a VUSE record), dropping the template the index does not name
    ///     (no VCON), and emitting the empty string 4 (seven VSTF).
    /// </summary>
    [Fact]
    public void Populate_BuildsOneRecordPerWalkedTemplateAndPerNonEmptyString()
    {
        VanBurenSyntheticInstall.Write(_root, Strings, Entries());

        var byType = Populate().GenericRecords
            .GroupBy(record => record.RecordType)
            .ToDictionary(group => group.Key, group => group.Count(), StringComparer.Ordinal);

        Assert.Equal(
            new Dictionary<string, int>(StringComparer.Ordinal)
            {
                ["VAMO"] = 1,
                ["VCON"] = 1,
                ["VCRT"] = 1,
                ["VWEA"] = 1,
                ["VSTF"] = 6
            },
            byType);
    }

    /// <summary>
    ///     ⚑ The ammunition: its EditorID is the index's name, not the model string; its name and description are
    ///     string ids 2 and 3 read ONE-BASED ("9mm FMJ"; the zero-based reading names it "9mm FMJ ammunition." and
    ///     describes it with the empty string 4); its FormID hashes the template reference <c>Ammo9mm.AMO</c>.
    /// </summary>
    [Fact]
    public void ATemplate_TakesTheIndexNameAndItsStringsOneBased()
    {
        VanBurenSyntheticInstall.Write(_root, Strings, Entries());

        var ammo = Named(Populate(), "Ammo9mm");

        Assert.Equal(0x63AFF89Eu, ammo.FormId);
        Assert.Equal("VAMO", ammo.RecordType);
        Assert.Equal("9mm FMJ", ammo.FullName);
        Assert.Equal("Ammo9mm.AMO", ammo.Fields["Template"]);
        Assert.Equal("_AMO", ammo.Fields["Group"]);
        Assert.Equal(0, ammo.Fields["Entry"]);
        Assert.Equal("Ammo9mm.amo", ammo.Fields["EntryName"]);
        Assert.Equal(3500u, ammo.Fields["ResourceType"]);
        Assert.Equal("EEOV GENT GIAM", ammo.Fields["Chunks"]);
        Assert.Equal("GD_Ammo_9mm", ammo.Fields["Model"]);
        Assert.Equal("AM_9mm_FMJ_INV.dds", ammo.Fields["Texture"]);
        Assert.Equal(2u, ammo.Fields["NameId"]);
        Assert.Equal(3u, ammo.Fields["DescriptionId"]);
        Assert.Equal("9mm FMJ ammunition.", ammo.Fields["Description"]);
        Assert.False(ammo.Fields.ContainsKey("SecondTexture"));
        Assert.False(ammo.Fields.ContainsKey("SecondNameId"));
    }

    /// <summary>
    ///     The critter's second name is id 4, which the table holds EMPTY: the id and the empty text are both kept
    ///     (retail Bobby's second name is such a string), where a rule that treats an empty string as absent drops it.
    /// </summary>
    [Fact]
    public void ASecondNameTheTableHoldsEmpty_IsKeptEmpty()
    {
        VanBurenSyntheticInstall.Write(_root, Strings, Entries());

        var bobby = Named(Populate(), "Critters00_TMBobby");

        Assert.Equal(0x63D84D74u, bobby.FormId);
        Assert.Equal("Bobby", bobby.FullName);
        Assert.Equal("You see a young man.", bobby.Fields["Description"]);
        Assert.Equal(4u, bobby.Fields["SecondNameId"]);
        Assert.Equal(string.Empty, bobby.Fields["SecondName"]);
        Assert.Equal("HumMNor", bobby.Fields["Model"]);
    }

    /// <summary>
    ///     A template with no name id has no FullName and no name fields (178 retail templates carry none). Near miss:
    ///     a rule that reads id 0 as the first string names the weapon "Single Player".
    /// </summary>
    [Fact]
    public void ATemplateWithNoNameId_HasNoFullName()
    {
        VanBurenSyntheticInstall.Write(_root, Strings, Entries());

        var weapon = Named(Populate(), "Weapons9mm_Autoloader");

        Assert.Equal(0x63284841u, weapon.FormId);
        Assert.Null(weapon.FullName);
        Assert.False(weapon.Fields.ContainsKey("NameId"));
        Assert.Equal("WP_9mmAutoloader_ACT.dds", weapon.Fields["SecondTexture"]);
        Assert.Equal("Weapons9mm_Autoloader.WEA", weapon.Fields["Template"]);
    }

    /// <summary>
    ///     A template the index does not name keeps its archive name as its EditorID and key (<c>_CON\00000.EEN2</c>),
    ///     shows no Template and no ResourceType, and keeps a name id past the table as an id with no text and no
    ///     FullName, never an exception or a wrapped index.
    /// </summary>
    [Fact]
    public void AnUnnamedTemplateWithAnIdPastTheTable_KeepsItsArchiveNameAndTheId()
    {
        VanBurenSyntheticInstall.Write(_root, Strings, Entries());

        var container = Named(Populate(), "_CON_00000_EEN2");

        Assert.Equal(0x63F06FC6u, container.FormId);
        Assert.Equal("VCON", container.RecordType);
        Assert.Null(container.FullName);
        Assert.Equal(99u, container.Fields["NameId"]);
        Assert.False(container.Fields.ContainsKey("Name"));
        Assert.False(container.Fields.ContainsKey("Template"));
        Assert.False(container.Fields.ContainsKey("ResourceType"));
        Assert.Equal("DS_Vault_Props{1}Box_blue", container.Fields["Model"]);
    }

    /// <summary>
    ///     The strings are flat records keyed by their own one-based id, their text kept with its markup. Near misses:
    ///     a zero-based key (STF_0001 would be "9mm FMJ"), a record for the empty id 4, markup stripped from id 5.
    /// </summary>
    [Fact]
    public void TheStrings_AreFlatRecordsKeyedByTheirOwnId()
    {
        VanBurenSyntheticInstall.Write(_root, Strings, Entries());
        var records = Populate();

        var first = Named(records, "STF_0001");
        var ammoName = Named(records, "STF_0002");
        var line = Named(records, "STF_0005");

        Assert.Equal(0x64000001u, first.FormId);
        Assert.Equal("Single Player", first.FullName);
        Assert.Equal(0x64000002u, ammoName.FormId);
        Assert.Equal(VanBurenRecordSource.StringRecordType, ammoName.RecordType);
        Assert.Equal("9mm FMJ", ammoName.Fields["Text"]);
        Assert.Equal(2u, ammoName.Fields["Id"]);
        Assert.Equal(7, ammoName.Fields["Length"]);
        Assert.Equal("{c255}Hello, <CHARNAME>.", line.Fields["Text"]);
        Assert.DoesNotContain(records.GenericRecords, record => record.EditorId == "STF_0004");
    }

    /// <summary>
    ///     ⚑ Two templates whose references hash to one 24-bit index (<c>Ammo10828.AMO</c> and <c>Ammo15416.AMO</c>,
    ///     both 0xA7931E) are refused with both names, never renumbered or both kept under one FormID.
    /// </summary>
    [Fact]
    public void TwoTemplatesWhoseKeysCollide_AreRefused()
    {
        VanBurenSyntheticInstall.Write(_root, Strings,
        [
            ("_AMO", "Ammo10828",
                VanBurenSyntheticInstall.Template("GD_Ammo_A", string.Empty, string.Empty, NoIds, "GIAM")),
            ("_AMO", "Ammo15416",
                VanBurenSyntheticInstall.Template("GD_Ammo_B", string.Empty, string.Empty, NoIds, "GIAM"))
        ]);

        var error = Assert.Throws<InvalidDataException>(() => Populate());

        Assert.Contains("Ammo10828.AMO", error.Message, StringComparison.Ordinal);
        Assert.Contains("Ammo15416.AMO", error.Message, StringComparison.Ordinal);
        Assert.Contains("needs widening", error.Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     One name the index gives two templates (here in two cases, which the hash folds into one key) is the
    ///     index's fault, and the message says so. Near miss: the collision message, which would send the reader to
    ///     widen a hash that did nothing wrong.
    /// </summary>
    [Fact]
    public void ANameTheIndexGivesTwice_IsRefusedAsADuplicate()
    {
        VanBurenSyntheticInstall.Write(_root, Strings,
        [
            ("_AMO", "Ammo9mm",
                VanBurenSyntheticInstall.Template("GD_Ammo_9mm", string.Empty, string.Empty, NoIds, "GIAM")),
            ("_AMO", "AMMO9MM",
                VanBurenSyntheticInstall.Template("GD_Ammo_9mm", string.Empty, string.Empty, NoIds, "GIAM"))
        ]);

        var error = Assert.Throws<InvalidDataException>(() => Populate());

        Assert.Equal("resource.rht names two templates AMMO9MM.AMO.", error.Message);
    }

    /// <summary>
    ///     Without <c>English.stf</c> a template keeps its ids and loses only its text; no string records.
    /// </summary>
    [Fact]
    public void WithoutTheStringTable_TemplatesKeepTheirIds()
    {
        VanBurenSyntheticInstall.Write(_root, Strings, Entries());
        File.Delete(Path.Combine(_root, "English.stf"));
        var records = Populate();

        var ammo = Named(records, "Ammo9mm");

        Assert.Null(ammo.FullName);
        Assert.Equal(2u, ammo.Fields["NameId"]);
        Assert.False(ammo.Fields.ContainsKey("Name"));
        Assert.DoesNotContain(records.GenericRecords,
            record => record.RecordType == VanBurenRecordSource.StringRecordType);
    }

    /// <summary>
    ///     Without <c>resource.rht</c> every template keeps its archive name as its key, and its strings still name it.
    ///     Near miss: a source that needs the index drops all templates.
    /// </summary>
    [Fact]
    public void WithoutTheIndex_TemplatesKeepTheirArchiveNames()
    {
        VanBurenSyntheticInstall.Write(_root, Strings, Entries());
        File.Delete(Path.Combine(_root, "resource.rht"));

        var ammo = Named(Populate(), "_AMO_00000_EEN2");

        Assert.Equal(0x63045077u, ammo.FormId);
        Assert.Equal("9mm FMJ", ammo.FullName);
        Assert.False(ammo.Fields.ContainsKey("Template"));
    }

    /// <summary>
    ///     The analyzer detects the install and hands it to the source: <c>stats</c>, <c>list</c>, <c>show</c> and the
    ///     Records tab read this result. Near miss: before VB-OPEN the folder matched no profile and the analyzer
    ///     threw.
    /// </summary>
    [Fact]
    public async Task TheAnalyzer_LoadsTheFolderAsVanBuren()
    {
        VanBurenSyntheticInstall.Write(_root, Strings, Entries());

        using var result = await ClassicGameAnalyzer.LoadAsync(_root, Token);

        Assert.Equal(BethesdaGame.VanBuren, result.Records.Game);
        Assert.Equal(AnalysisFileType.ClassicGameData, result.FileType);
        Assert.Equal(10, result.Records.GenericRecords.Count);
    }
}
