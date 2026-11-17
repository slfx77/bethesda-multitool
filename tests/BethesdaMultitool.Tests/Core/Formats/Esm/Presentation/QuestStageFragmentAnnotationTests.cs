using BethesdaMultitool.Core.Formats.Esm.Export.Support;
using BethesdaMultitool.Core.Formats.Esm.Presentation;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Schema;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.Presentation;

/// <summary>
///     VMAD-DECODE: a Skyrim, Fallout 4, Fallout 76 or Starfield quest's Stages rows name the Papyrus fragment each
///     stage runs, read from the record's stored VMAD through <see cref="QuestStageEntrySection.AppendFor" />.
/// </summary>
public sealed class QuestStageFragmentAnnotationTests
{
    private static readonly string[] ExpectedAnnotated =
    [
        "[0]|Flags 0x00; Papyrus Fragment_6",
        "[10]|Flags 0x00; Papyrus Fragment_5",
        "[200]|Flags 0x00; Papyrus Fragment_3"
    ];

    private static readonly Dictionary<string, RecordDef> NoDefinitions = new(StringComparer.Ordinal);

    [Fact]
    public void Each_stage_row_names_its_fragment()
    {
        var model = StagesModel();
        var (record, _) = VmadTestBytes.Record("QUST", 0x0010FF8F, false, NoDefinitions, "DA15Return",
            ("VMAD", PapyrusScriptSectionsTests.Da15ReturnPayload(new VmadTestBytes()).ToArray()));

        var annotated = QuestStageEntrySection.AppendFor(model, record, BethesdaGame.Skyrim, FormIdResolver.Empty);

        // Near miss: annotating by stored position (0, 200, 10) puts Fragment_3 on [10].
        Assert.Equal(ExpectedAnnotated, Items(annotated));
    }

    [Fact]
    public void The_same_record_under_Oblivion_or_without_VMAD_keeps_the_model()
    {
        var model = StagesModel();
        var (withScripts, _) = VmadTestBytes.Record("QUST", 0x0010FF8F, false, NoDefinitions, "DA15Return",
            ("VMAD", PapyrusScriptSectionsTests.Da15ReturnPayload(new VmadTestBytes()).ToArray()));
        var (withoutScripts, _) = VmadTestBytes.Record("QUST", 0x00000801, false, NoDefinitions, "Plain",
            ("EDID", "Plain\0"u8.ToArray()));

        // Near misses: a VMAD read for a game without Papyrus, and a model rebuilt when nothing was annotated.
        Assert.Same(model, QuestStageEntrySection.AppendFor(model, withScripts, BethesdaGame.Oblivion,
            FormIdResolver.Empty));
        Assert.Same(model, QuestStageEntrySection.AppendFor(model, withoutScripts, BethesdaGame.Skyrim,
            FormIdResolver.Empty));
    }

    private static RecordDetailModel StagesModel()
    {
        return RecordDetailHelpers.Model("QUST", 0x0010FF8F, "DA15Return", null,
        [
            RecordDetailHelpers.ListSection("Stages",
            [
                new RecordDetailListItem { Label = "[0]", Value = "Flags 0x00" },
                new RecordDetailListItem { Label = "[10]", Value = "Flags 0x00" },
                new RecordDetailListItem { Label = "[200]", Value = "Flags 0x00" }
            ])
        ]);
    }

    private static string[] Items(RecordDetailModel model)
    {
        var stages = Assert.Single(model.Sections, section => section.Title == QuestStageEntrySection.Title);
        return Assert.Single(stages.Entries).Items!.Select(item => $"{item.Label}|{item.Value}").ToArray();
    }
}
