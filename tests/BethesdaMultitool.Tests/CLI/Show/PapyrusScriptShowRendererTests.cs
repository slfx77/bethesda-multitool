using BethesdaMultitool.CLI.Commands.Analysis;
using BethesdaMultitool.CLI.Shared;
using BethesdaMultitool.CLI.Show;
using BethesdaMultitool.Core.Formats.Esm.Export.Support;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Schema;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Core.Formats.Esm.Presentation;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.CLI.Show;

/// <summary>
///     VMAD-DECODE: <c>show</c> prints a second panel, "Papyrus script data", after the renderer that claimed the
///     record, for a game with VMAD and a record that carries one, and nothing new for any other game. Each render goes
///     through <see cref="ShowCommand.TryRender" /> into a private capture console, as ShowFullTextTests does.
/// </summary>
public sealed class PapyrusScriptShowRendererTests
{
    private const uint QuestFormId = 0x0010FF8F;
    private const int WideConsole = 400;

    private static readonly Dictionary<string, RecordDef> NoDefinitions = new(StringComparer.Ordinal);

    [Fact]
    public void A_skyrim_record_with_VMAD_gets_the_papyrus_panel()
    {
        var output = Render(BethesdaGame.Skyrim, QuestFormId, null);

        Assert.Contains("Papyrus script data", output, StringComparison.Ordinal);
        Assert.Contains("Papyrus Fragments:", output, StringComparison.Ordinal);
        Assert.Contains("Stage 10, entry 0: Fragment_5", output, StringComparison.Ordinal);
        Assert.Contains("DA15Container: Object = DA15ContainerREF (0x0002AC73)", output, StringComparison.Ordinal);
    }

    [Fact]
    public void An_editor_id_lookup_finds_the_same_panel()
    {
        var output = Render(BethesdaGame.Skyrim, null, "da15return");

        // Near miss: a case-sensitive EditorID match, which `show` never applies.
        Assert.Contains("Stage 200, entry 0: Fragment_3", output, StringComparison.Ordinal);
    }

    [Fact]
    public void Another_game_prints_no_papyrus_panel()
    {
        // The same bytes under New Vegas, which has no VMAD layout. Near miss: rendering for every game.
        var output = Render(BethesdaGame.FalloutNewVegas, QuestFormId, null);

        Assert.DoesNotContain("Papyrus", output, StringComparison.Ordinal);
        Assert.Contains("DA15Return", output, StringComparison.Ordinal);
    }

    [Fact]
    public void A_record_whose_bytes_cannot_be_read_gets_one_stated_line()
    {
        // As `show --load-order` finds its records: their plugin loads are closed before it renders. Near miss: the
        // panel left out without a word, which reads as a record without script data.
        var detached = new GenericEsmRecord { FormId = QuestFormId, RecordType = "QUST", EditorId = "DA15Return" };

        var output = Render(new RecordCollection { Game = BethesdaGame.Skyrim, GenericRecords = [detached] },
            QuestFormId, null);

        Assert.Contains("Papyrus script data: not read here:", output, StringComparison.Ordinal);
        Assert.DoesNotContain("Papyrus Fragments:", output, StringComparison.Ordinal);
    }

    private static string Render(BethesdaGame game, uint? formId, string? editorId)
    {
        var (record, _) = VmadTestBytes.Record("QUST", QuestFormId, false, NoDefinitions, "DA15Return",
            ("EDID", "DA15Return\0"u8.ToArray()),
            ("VMAD", PapyrusScriptSectionsTests.Da15ReturnPayload(new VmadTestBytes()).ToArray()));
        return Render(new RecordCollection { Game = game, GenericRecords = [record] }, formId, editorId);
    }

    private static string Render(RecordCollection records, uint? formId, string? editorId)
    {
        FormIdResolver resolver = PapyrusScriptSectionsTests.Da15ReturnResolver();
        var rendered = false;
        var output = CliHelpers.CaptureSpectreOutput(console =>
        {
            console.Profile.Width = WideConsole;
            rendered = ShowCommand.TryRender(records, resolver, formId, editorId,
                new ShowRenderContext(console));
        });

        Assert.True(rendered, "No show renderer claimed the record.");
        return output;
    }
}
