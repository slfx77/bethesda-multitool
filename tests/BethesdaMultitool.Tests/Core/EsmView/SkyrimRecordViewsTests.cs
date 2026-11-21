using System.Buffers.Binary;
using System.Text;
using BethesdaMultitool.Core.EsmView;
using BethesdaMultitool.Core.Formats.Esm.Export.Support;
using BethesdaMultitool.Core.Formats.Esm.Localization;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Esm.Parsing;
using BethesdaMultitool.Core.Formats.Esm.Presentation;
using BethesdaMultitool.Core.Formats.Esm.Presentation.Profiles;
using BethesdaMultitool.Core.Formats.Esm.RecordModel;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Decoding;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Schema;
using BethesdaMultitool.Core.Formats.Esm.Records;
using BethesdaMultitool.Core.Formats.Esm.Runtime;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Semantic;
using BethesdaMultitool.Tests.Core.Formats.Esm.Presentation;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.EsmView;

/// <summary>
///     SKYRIM-RECORD-VIEWS: the two faults the look of November 20 found in the original Skyrim's record views, taken
///     through the window's route (EsmBrowserTreeBuilder.BuildProperties and the record node's PropertyFactory, App
///     code no test compiles, replayed step for step in <see cref="WindowRows" />).
///     <list type="number">
///         <item>
///             A typed record (World Objects > Activators lists the typed ACTI a Skyrim load keeps for the world
///             viewer) shows the Papyrus rows of the schema record of its FormID, as the record opened under its
///             signature does, once.
///         </item>
///         <item>
///             A Skyrim quest reads its stages through the INDX struct and its objective text from NNAM "Display
///             Text", so the Stages section exists for the Papyrus annotation and an objective shows its text.
///         </item>
///     </list>
///     Fallout 3, New Vegas and Oblivion keep their own reads.
/// </summary>
public sealed class SkyrimRecordViewsTests
{
    private const uint ActivatorFormId = 0x000F8C9B;
    private const uint QuestFormId = 0x0010FF8F;

    // JailQuest's objective 10 in Skyrim_English.STRINGS (the id and text measured on the installed master).
    private const uint ObjectiveTextId = 73222;
    private const string ObjectiveText = "Retrieve your posessions";

    private static readonly string[] ExpectedStages =
    [
        "[0]|Flags 0x00; Papyrus Fragment_6",
        "[10]|Flags 0x00; Papyrus Fragment_5",
        "[200]|Flags 0x01; Papyrus Fragment_3"
    ];

    private static readonly string[] ExpectedObjectives = ["[10]|" + ObjectiveText];

    private static readonly string[] FlatObjectives = ["[10]|(no text)"];

    private static readonly string[] FalloutStages = ["[10]|Flags 0x01"];

    private static readonly string[] FalloutObjectives = ["[10]|Go to Goodsprings"];

    private static readonly string[] OblivionStages = ["[10]|1 log entry"];

    [Fact]
    public void A_typed_activator_shows_the_Papyrus_rows_of_its_schema_record()
    {
        var (_, typed, records) = BladeTrap();
        List<EsmPropertyEntry> rows = [TypedRow()];

        var result = PapyrusScriptPropertyRows.AppendTo(rows, typed, typed.FormId, records, null,
            PapyrusScriptSectionsTests.Strings);

        // Near miss, build 40R's early return (the record is not a schema record): the one typed row and nothing else.
        Assert.Same(rows, result);
        Assert.Equal("Model Path", result[0].Name);
        var script = Assert.Single(result, row => row.Category == "Papyrus Scripts" && row.Name == "BladeTrap");
        Assert.True(script.IsExpandable);
        var property = Assert.Single(script.SubItems!, item => item.Name == "LvlDamage3");
        Assert.Equal("Int32 = 50", property.Value);
        Assert.Contains(result, row => row.Category == "Papyrus Scripts" && row.Name == "Script Data" &&
                                       row.Value == "VMAD version 5, object format 2");
    }

    [Fact]
    public void The_typed_and_schema_routes_show_the_same_Papyrus_rows_once()
    {
        var (generic, typed, records) = BladeTrap();
        var tree = generic.DecodedTree;
        Assert.NotNull(tree);

        var schemaRoute = PapyrusScriptPropertyRows.AppendTo(DecodedTreePropertyAdapter.Convert(generic, tree, null),
            generic, generic.FormId, records, null, PapyrusScriptSectionsTests.Strings);
        var typedRoute = PapyrusScriptPropertyRows.AppendTo([TypedRow()], typed, typed.FormId, records, null,
            PapyrusScriptSectionsTests.Strings);

        // Near misses: a second BladeTrap row on either route, the raw VMAD row kept beside the decoded rows, or the
        // typed route's rows differing from the schema route's.
        Assert.Single(schemaRoute, row => row.Name == "BladeTrap");
        Assert.Single(typedRoute, row => row.Name == "BladeTrap");
        Assert.DoesNotContain(schemaRoute, row => row.Name == PapyrusScriptPropertyRows.RawVmadRowName);
        Assert.Equal(Papyrus(schemaRoute), Papyrus(typedRoute));
    }

    [Fact]
    public void A_rebased_typed_activator_reads_through_its_schema_records_clone()
    {
        var (_, _, records) = BladeTrap();
        var rebased = RecordCollectionFormIdRebaser.Rebase(records, ToSlotOne);
        var typed = Assert.Single(rebased.Activators);
        Assert.Equal(0x010F8C9Bu, typed.FormId);

        var rows = PapyrusScriptPropertyRows.AppendTo([], typed, typed.FormId, rebased, null,
            PapyrusScriptSectionsTests.Strings);
        var stored = PapyrusScriptPropertyRows.AppendTo([], typed, ActivatorFormId, rebased, null,
            PapyrusScriptSectionsTests.Strings);

        Assert.Single(rows, row => row.Category == "Papyrus Scripts" && row.Name == "BladeTrap");
        // Near miss: the stored, file-local FormID names no record of the selection view.
        Assert.Empty(stored);
    }

    [Fact]
    public void A_typed_record_without_a_schema_script_keeps_its_rows()
    {
        var (generic, typed, _) = BladeTrap();
        var other = new ActivatorRecord { FormId = 0x00000801, EditorId = "Plain" };
        var skyrim = new RecordCollection { Game = BethesdaGame.Skyrim, GenericRecords = [generic] };
        var newVegas = new RecordCollection { Game = BethesdaGame.FalloutNewVegas, GenericRecords = [generic] };

        // Near misses: rows for a FormID no schema record holds, for FormID 0, or for a game without a VMAD layout.
        Assert.Single(PapyrusScriptPropertyRows.AppendTo([TypedRow()], other, other.FormId, skyrim, null,
            PapyrusScriptSectionsTests.Strings));
        Assert.Single(PapyrusScriptPropertyRows.AppendTo([TypedRow()], typed, 0, skyrim, null,
            PapyrusScriptSectionsTests.Strings));
        Assert.Single(PapyrusScriptPropertyRows.AppendTo([TypedRow()], typed, typed.FormId, newVegas, null,
            PapyrusScriptSectionsTests.Strings));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_Skyrim_quest_shows_its_stages_with_their_fragments_and_its_objective_text(bool bigEndian)
    {
        var (record, records) = Quest(bigEndian);

        var rows = WindowRows(record, records);

        // Stage 10's INDX holds Flags 0x02 (Start Up Stage); the row shows its log entry's QSDT, as Fallout 4's does.
        Assert.Equal(ExpectedStages, Items(rows, "Stages"));
        Assert.Equal(ExpectedObjectives, Items(rows, "Objectives"));

        // Near miss, build 40R's flat read of the same tree: no stage at all (so nothing to annotate) and no text.
        var flat = new QuestProfile().Build(record.FormId, record.EditorId, null, record.DecodedTree!,
            BethesdaGame.FalloutNewVegas, FormIdResolver.Empty, records);
        // Build 41c measured it: the flat read builds no Stages section at all, so none with entries.
        Assert.DoesNotContain(flat.Sections,
            section => section.Title == QuestStageEntrySection.Title && section.Entries.Count > 0);
        Assert.Equal(FlatObjectives, ListItems(flat, "Objectives"));
    }

    [Theory]
    [InlineData(BethesdaGame.FalloutNewVegas)]
    [InlineData(BethesdaGame.Fallout3)]
    public void Fallout_3_and_New_Vegas_keep_the_flat_reads(BethesdaGame game)
    {
        var tree = Decode(game, ("EDID", Zstring("VMS01")), ("INDX", U16(10, false)), ("QSDT", OneByte(0x01)),
            ("CNAM", Zstring("Log")), ("QOBJ", U32(10, false)), ("NNAM", Zstring("Go to Goodsprings")));

        var model = new QuestProfile().Build(0x00104C1C, "VMS01", null, tree, game, FormIdResolver.Empty, null);
        var asSkyrim = new QuestProfile().Build(0x00104C1C, "VMS01", null, tree, BethesdaGame.Skyrim,
            FormIdResolver.Empty, null);

        Assert.Equal(FalloutStages, ListItems(model, "Stages"));
        Assert.Equal(FalloutObjectives, ListItems(model, "Objectives"));
        // Near miss: Skyrim's read of this tree (NNAM "Display Text") finds no text: the gate is the game's.
        Assert.Equal(FlatObjectives, ListItems(asSkyrim, "Objectives"));
    }

    [Fact]
    public void Oblivion_keeps_its_own_stage_list()
    {
        var tree = Decode(BethesdaGame.Oblivion, ("EDID", Zstring("MQ01")), ("INDX", U16(10, false)),
            ("QSDT", OneByte(0x01)), ("CNAM", Zstring("Log")));

        var model = new QuestProfile().Build(0x00014E28, "MQ01", null, tree, BethesdaGame.Oblivion,
            FormIdResolver.Empty, null);

        // Near miss: the default branch's "Flags 0x01" row in place of Oblivion's log entry count.
        Assert.Equal(OblivionStages, ListItems(model, "Stages"));
    }

    // EsmBrowserTreeBuilder.BuildProperties's profile branch and the node's PropertyFactory, step for step: the
    // profile, QuestStageEntrySection.AppendFor, RecordDetailPropertyAdapter.Convert, PapyrusScriptPropertyRows.
    internal static List<EsmPropertyEntry> WindowRows(GenericEsmRecord record, RecordCollection records)
    {
        var tree = record.DecodedTree;
        Assert.NotNull(tree);
        var profile = RecordProfiles.Get(record.RecordType);
        Assert.NotNull(profile);
        var model = profile.Build(record.FormId, record.EditorId, record.FullName, tree, records.Game,
            FormIdResolver.Empty, records);
        model = QuestStageEntrySection.AppendFor(model, record, records.Game, FormIdResolver.Empty);
        return PapyrusScriptPropertyRows.AppendTo(RecordDetailPropertyAdapter.Convert(model), record, record.FormId,
            records, FormIdResolver.Empty, PapyrusScriptSectionsTests.Strings);
    }

    /// <summary>
    ///     A Skyrim QUST shaped as DA15Return (its VMAD, stages 0, 10 and 200) with JailQuest's objective 10, laid out
    ///     as the file holds it in the given byte order (the Xbox 360 master is big-endian), served by a
    ///     <see cref="DecodedTreeSource" /> over a Skyrim context with the objective's string table.
    /// </summary>
    private static (GenericEsmRecord Record, RecordCollection Records) Quest(bool bigEndian)
    {
        var file = EsmTestRecordBuilder.BuildRecordBytes(QuestFormId, "QUST", bigEndian,
            ("EDID", Zstring("DA15Return")),
            ("VMAD", PapyrusScriptSectionsTests.Da15ReturnPayload(new VmadTestBytes(bigEndian)).ToArray()),
            ("INDX", Indx(0, 0x00, bigEndian)),
            ("QSDT", OneByte(0x00)),
            ("INDX", Indx(10, 0x02, bigEndian)),
            ("QSDT", OneByte(0x00)),
            ("INDX", Indx(200, 0x00, bigEndian)),
            ("QSDT", OneByte(0x01)),
            ("QOBJ", U16(10, bigEndian)),
            ("FNAM", U32(0, bigEndian)),
            ("NNAM", U32(ObjectiveTextId, bigEndian)));
        var tables = LocalizedStringTables.Create(new Dictionary<uint, string> { [ObjectiveTextId] = ObjectiveText },
            new Dictionary<uint, string>(), new Dictionary<uint, string>(), bigEndian);
        var context = new RecordParserContext(new EsmRecordScanResult { Game = BethesdaGame.Skyrim }, null,
            new ByteArrayMemoryAccessor(file), file.Length, null, tables);
        var definitions = new Dictionary<string, RecordDef>(StringComparer.Ordinal)
        {
            ["QUST"] = EsmSchemas.IndexForGame(BethesdaGame.Skyrim)!["QUST"]
        };
        var record = new GenericEsmRecord
        {
            FormId = QuestFormId,
            RecordType = "QUST",
            EditorId = "DA15Return",
            TreeSource = new DecodedTreeSource(context, definitions),
            Descriptor = new DetectedMainRecord("QUST", (uint)(file.Length - 24), 0, QuestFormId, 0, bigEndian)
            {
                HeaderSize = 24
            },
            IsBigEndian = bigEndian
        };
        return (record, new RecordCollection { Game = BethesdaGame.Skyrim, GenericRecords = [record] });
    }

    /// <summary>
    ///     TrapBladeSwinging01DustFX twice, as a Skyrim load holds it: the schema record with its VMAD (BladeTrap,
    ///     LvlDamage3 = 50) and the typed record of the same FormID that World Objects > Activators lists.
    /// </summary>
    private static (GenericEsmRecord Generic, ActivatorRecord Typed, RecordCollection Records) BladeTrap()
    {
        var payload = new VmadTestBytes().Header(5, 2, 1).Script("BladeTrap", 0, 1)
            .Property("LvlDamage3", 3).Int32(50).ToArray();
        var definitions = new Dictionary<string, RecordDef>(StringComparer.Ordinal)
        {
            ["ACTI"] = EsmSchemas.IndexForGame(BethesdaGame.Skyrim)!["ACTI"]
        };
        var (generic, _) = VmadTestBytes.Record("ACTI", ActivatorFormId, false, definitions,
            "TrapBladeSwinging01DustFX", ("EDID", Zstring("TrapBladeSwinging01DustFX")), ("VMAD", payload));
        var typed = new ActivatorRecord
        {
            FormId = ActivatorFormId,
            EditorId = "TrapBladeSwinging01DustFX",
            ModelPath = @"Traps\TrapBladeSwinging01.nif"
        };
        return (generic, typed,
            new RecordCollection { Game = BethesdaGame.Skyrim, GenericRecords = [generic], Activators = [typed] });
    }

    private static EsmPropertyEntry TypedRow()
    {
        return new EsmPropertyEntry
        {
            Name = "Model Path",
            Value = @"Traps\TrapBladeSwinging01.nif",
            Category = "Presentation"
        };
    }

    private static List<string> Papyrus(List<EsmPropertyEntry> rows)
    {
        return rows.Where(row => row.Category?.StartsWith("Papyrus", StringComparison.Ordinal) == true)
            .Select(row => row.Category + "|" + row.Name + "|" + row.Value + "|" +
                           string.Join(";", (row.SubItems ?? []).Select(item => item.Name + "=" + item.Value)))
            .ToList();
    }

    internal static string[] Items(List<EsmPropertyEntry> rows, string list)
    {
        var row = Assert.Single(rows, candidate => candidate.Category == list && candidate.Name == list);
        Assert.True(row.IsExpandable);
        return [.. row.SubItems!.Select(item => item.Name + "|" + item.Value)];
    }

    private static string[] ListItems(RecordDetailModel model, string title)
    {
        var section = Assert.Single(model.Sections, candidate => candidate.Title == title);
        return [.. Assert.Single(section.Entries).Items!.Select(item => item.Label + "|" + item.Value)];
    }

    private static IReadOnlyList<DecodedNode> Decode(BethesdaGame game, params (string Signature, byte[] Data)[] subs)
    {
        return SchemaRecordDecoder.Decode(EsmSchemas.IndexForGame(game)!["QUST"],
            subs.Select(sub => new RawSubrecord(sub.Signature, sub.Data)).ToList(), game: game);
    }

    private static uint ToSlotOne(uint formId) => formId == 0 ? 0 : (formId & 0x00FFFFFF) | 0x01000000;

    // Skyrim's INDX: the stage index (u16 in the file's byte order), the Flags byte, one unused byte.
    private static byte[] Indx(ushort stage, byte flags, bool bigEndian)
    {
        var data = new byte[4];
        if (bigEndian)
        {
            BinaryPrimitives.WriteUInt16BigEndian(data, stage);
        }
        else
        {
            BinaryPrimitives.WriteUInt16LittleEndian(data, stage);
        }

        data[2] = flags;
        return data;
    }

    private static byte[] U16(ushort value, bool bigEndian)
    {
        var data = new byte[2];
        if (bigEndian)
        {
            BinaryPrimitives.WriteUInt16BigEndian(data, value);
        }
        else
        {
            BinaryPrimitives.WriteUInt16LittleEndian(data, value);
        }

        return data;
    }

    private static byte[] U32(uint value, bool bigEndian)
    {
        var data = new byte[4];
        if (bigEndian)
        {
            BinaryPrimitives.WriteUInt32BigEndian(data, value);
        }
        else
        {
            BinaryPrimitives.WriteUInt32LittleEndian(data, value);
        }

        return data;
    }

    private static byte[] OneByte(byte value) => [value];

    private static byte[] Zstring(string value) => Encoding.ASCII.GetBytes(value + "\0");
}
