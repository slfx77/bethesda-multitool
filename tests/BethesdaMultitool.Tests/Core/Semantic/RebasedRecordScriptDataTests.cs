using System.IO.MemoryMappedFiles;
using BethesdaMultitool.Core.EsmView;
using BethesdaMultitool.Core.Formats.Esm.Export.Support;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.Parsing;
using BethesdaMultitool.Core.Formats.Esm.Presentation;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Generated;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Schema;
using BethesdaMultitool.Core.Formats.Esm.Records;
using BethesdaMultitool.Core.Formats.Esm.Subrecords.Vmad;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Semantic;
using BethesdaMultitool.Tests.Core.Formats.Esm.Presentation;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Semantic;

/// <summary>
///     VMAD-DECODE fix pass (F1): the records the app shows for a Skyrim session and for every load-order entry are
///     clones the FormID rebaser made (LoadOrderSelectionView.Append, Tes4LoadOrderFormIdMapper.Namespaced). A clone
///     keeps the original's stored-byte source with the rebase's mapping, so its Papyrus data is read, every object
///     FormID read from it is mapped exactly as the rebase mapped the record, and a clone whose file was closed is
///     stated, never silently empty.
/// </summary>
public sealed class RebasedRecordScriptDataTests
{
    private const uint QuestFormId = 0x0010FF8F;

    private static readonly Dictionary<string, RecordDef> NoDefinitions = new(StringComparer.Ordinal);

    [Fact]
    public void A_clone_reads_its_script_data_with_the_rebases_mapping()
    {
        var (original, _) = Quest();
        var rebased = RecordCollectionFormIdRebaser.Rebase(Skyrim(original), ToSlotOne);
        var clone = Assert.Single(rebased.GenericRecords);

        var data = RecordScriptData.Read(clone, BethesdaGame.Skyrim);

        // The clone's own source stays null, so its tree, ReadSubrecords and every other reader are unchanged.
        Assert.Null(clone.TreeSource);
        Assert.Null(clone.ReadSubrecords());
        Assert.NotNull(clone.RebasedOrigin);
        Assert.Equal(0x0110FF8Fu, clone.FormId);

        // Near miss: the stored, file-local FormIDs (0x0002AC73, an alias on 0x0010FF8F), which name other records in
        // the load order.
        Assert.NotNull(data);
        var properties = Assert.Single(data.Scripts).Properties;
        var alias = Assert.IsType<VmadObjectValue>(properties[0].Value);
        Assert.Equal(0x0110FF8Fu, alias.FormId);
        Assert.Equal((short)5, alias.Alias);
        Assert.Equal(0x0102AC73u, Assert.IsType<VmadObjectValue>(properties[1].Value).FormId);
    }

    [Fact]
    public void Live_schema_clone_decodes_details_on_demand_and_still_maps_script_references()
    {
        var definition = Assert.Single(SkyrimSchema.Records, record => record.Signature == "QUST");
        var (original, _) = VmadTestBytes.Record("QUST", QuestFormId, false,
            new Dictionary<string, RecordDef> { ["QUST"] = definition }, "DA15Return",
            ("EDID", "DA15Return\0"u8.ToArray()),
            ("VMAD", PapyrusScriptSectionsTests.Da15ReturnPayload(new VmadTestBytes()).ToArray()));

        var clone = Assert.Single(RecordCollectionFormIdRebaser.Rebase(Skyrim(original), ToSlotOne,
            keepSchemaTreesLazy: true).GenericRecords);

        Assert.Null(clone.MaterializedDecodedTree);
        Assert.Null(clone.TreeSource);
        Assert.Null(clone.ReadSubrecords());
        var tree = clone.DecodedTree;
        Assert.NotNull(tree);
        Assert.Contains(tree, node => node.Signature == "EDID");
        Assert.Same(original.DecodedTree, tree);
        var script = Assert.Single(RecordScriptData.Read(clone, BethesdaGame.Skyrim)!.Scripts);
        Assert.Equal(ToSlotOne(QuestFormId), Assert.IsType<VmadObjectValue>(script.Properties[0].Value).FormId);
    }

    [Fact]
    public void A_clones_rows_resolve_and_link_the_mapped_FormIDs()
    {
        var (original, _) = Quest();
        var rebased = RecordCollectionFormIdRebaser.Rebase(Skyrim(original), ToSlotOne);
        var clone = Assert.Single(rebased.GenericRecords);

        // A resolver that knows the record under its stored id only: a file-local id must not take its name.
        var resolver = new FormIdResolver(new Dictionary<uint, string>
        {
            [0x0102AC73] = "DA15ContainerREF",
            [0x0002AC6F] = "WrongRecordInTheLoadOrder"
        }, []);
        var rows = PapyrusScriptPropertyRows.AppendTo([], clone, clone.FormId, rebased, resolver,
            PapyrusScriptSectionsTests.Strings);

        var script = Assert.Single(rows, row => row.Category == "Papyrus Scripts" && row.IsExpandable);
        var container = Assert.Single(script.SubItems!, item => item.Name.StartsWith("DA15Container:",
            StringComparison.Ordinal));
        Assert.Equal("DA15Container: Object = DA15ContainerREF (0x0102AC73)", container.Name);
        Assert.Equal(0x0102AC73u, container.LinkedFormId);
        var wabbajack = Assert.Single(script.SubItems!, item => item.Name.StartsWith("RealWabbajack:",
            StringComparison.Ordinal));
        Assert.Equal("RealWabbajack: Object = 0x0102AC6F", wabbajack.Name);
    }

    [Fact]
    public void With_the_identity_mapping_the_rows_equal_the_original_records()
    {
        var (original, _) = Quest();
        var collection = Skyrim(original);
        var rebased = RecordCollectionFormIdRebaser.Rebase(collection, id => id);
        var resolver = PapyrusScriptSectionsTests.Da15ReturnResolver();

        var expected = Flatten(PapyrusScriptPropertyRows.AppendTo([], original, original.FormId, collection,
            resolver, PapyrusScriptSectionsTests.Strings));
        var clone = Assert.Single(rebased.GenericRecords);
        var actual = Flatten(PapyrusScriptPropertyRows.AppendTo([], clone, clone.FormId, rebased, resolver,
            PapyrusScriptSectionsTests.Strings));

        // Near miss: a clone that shows nothing (it lost its source), or rows that differ for a primary plugin.
        Assert.NotEmpty(expected);
        Assert.Equal(expected, actual);
    }

    [Fact]
    public void A_clone_whose_file_was_closed_is_stated()
    {
        var file = EsmTestRecordBuilder.BuildRecordBytes(QuestFormId, "QUST", false,
            ("VMAD", PapyrusScriptSectionsTests.Da15ReturnPayload(new VmadTestBytes()).ToArray()));
        var path = Path.Combine(Path.GetTempPath(), $"bmt-vmad-{Guid.NewGuid():N}.esm");
        File.WriteAllBytes(path, file);
        try
        {
            RecordCollection rebased;
            GenericEsmRecord clone;
            using (var mapped = MemoryMappedFile.CreateFromFile(path, FileMode.Open, null, 0,
                       MemoryMappedFileAccess.Read))
            {
                using var view = mapped.CreateViewAccessor(0, 0, MemoryMappedFileAccess.Read);
                var context = new RecordParserContext(new EsmRecordScanResult(), null, view, file.Length);
                var record = new GenericEsmRecord
                {
                    FormId = QuestFormId,
                    RecordType = "QUST",
                    TreeSource = new DecodedTreeSource(context, NoDefinitions),
                    Descriptor = new DetectedMainRecord("QUST", (uint)(file.Length - 24), 0, QuestFormId, 0, false)
                    {
                        HeaderSize = 24
                    }
                };
                rebased = RecordCollectionFormIdRebaser.Rebase(Skyrim(record), ToSlotOne);
                clone = Assert.Single(rebased.GenericRecords);

                // Control: while the file is open the clone reads.
                Assert.Equal(RecordScriptStatus.Read, RecordScriptData.Inspect(clone, BethesdaGame.Skyrim).Status);
            }

            // The view and the mapping are closed, as LoadOrderSelectionView.LoadAsync closes each plugin's load.
            var rows = PapyrusScriptPropertyRows.AppendTo([], clone, clone.FormId, rebased, null,
                PapyrusScriptSectionsTests.Strings);

            // Near miss: no row at all, so the record reads as one without script data.
            Assert.Equal(RecordScriptStatus.NotReadable,
                RecordScriptData.Inspect(clone, BethesdaGame.Skyrim).Status);
            var stated = Assert.Single(rows);
            Assert.Equal("Papyrus script data", stated.Name);
            Assert.StartsWith("not read here:", stated.Value, StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>A load-order mapping of the primary's own records into slot 01, as a plugin at index 1 takes.</summary>
    private static uint ToSlotOne(uint formId) => formId == 0 ? 0 : (formId & 0x00FFFFFF) | 0x01000000;

    private static (GenericEsmRecord Record, RecordParserContext Context) Quest() =>
        VmadTestBytes.Record("QUST", QuestFormId, false, NoDefinitions, "DA15Return",
            ("VMAD", PapyrusScriptSectionsTests.Da15ReturnPayload(new VmadTestBytes()).ToArray()));

    private static RecordCollection Skyrim(GenericEsmRecord record) =>
        new() { Game = BethesdaGame.Skyrim, GenericRecords = [record] };

    private static List<string> Flatten(List<EsmPropertyEntry> rows) =>
        rows.SelectMany(row => new[] { $"{row.Category}|{row.Name}|{row.Value}|{row.LinkedFormId}" }
                .Concat((row.SubItems ?? []).Select(item =>
                    $"  {item.Name}|{item.Value}|{item.LinkedFormId}|{item.ScriptLink}")))
            .ToList();
}
