using BethesdaMultitool.CLI.Commands.Analysis;
using BethesdaMultitool.CLI.Shared;
using BethesdaMultitool.CLI.Show;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Tes3;
using BethesdaMultitool.Tests.Core.Formats.Tes3;
using Xunit;

namespace BethesdaMultitool.Tests.CLI.Show;

/// <summary>
///     <c>show</c> on a Morrowind id: the Morrowind renderer comes first in the chain, so an id that names an NPC and
///     a topic at once (198 in Morrowind.esm) shows both, one panel each, the NPC with its links resolved.
/// </summary>
public sealed class Tes3RecordShowRendererTests
{
    private const int WideConsole = 400;

    /// <summary>
    ///     Near miss: the renderer order of before (the topic renderer takes the id, and only the DIAL shows).
    /// </summary>
    [Fact]
    public void AnIdNamingAnNpcAndATopicShowsBoth()
    {
        var records = new RecordCollection
        {
            IsTes3 = true,
            GenericRecords =
            [
                new GenericEsmRecord
                {
                    FormId = 0x00000010,
                    RecordType = "NPC_",
                    EditorId = "caius cosades",
                    FullName = "Caius Cosades",
                    Tes3 = new Tes3RecordData
                    {
                        Actor = new Tes3ActorData { Class = "Monk Service", NpcDataLength = 52 }
                    }
                },
                new GenericEsmRecord
                {
                    FormId = 0x00000011,
                    RecordType = "CLAS",
                    EditorId = "Monk Service",
                    FullName = "Monk",
                    Tes3 = Tes3RecordData.Empty
                },
                new GenericEsmRecord
                {
                    FormId = 0x00000020,
                    RecordType = "DIAL",
                    EditorId = "Caius Cosades",
                    Tes3 = Tes3RecordData.Empty
                }
            ],
            DialogTopics = [Tes3DialogueFixtures.Topic(0x00000020, "Caius Cosades")]
        };

        var rendered = false;
        var output = CliHelpers.CaptureSpectreOutput(console =>
        {
            console.Profile.Width = WideConsole;
            rendered = ShowCommand.TryRender(records, records.CreateResolver(), null, "caius cosades",
                new ShowRenderContext(console));
        });

        Assert.True(rendered);
        Assert.Contains("2 records are named \"caius cosades\": DIAL, NPC_", output, StringComparison.Ordinal);
        Assert.Contains("Class: Monk (Monk Service)", output, StringComparison.Ordinal);
        Assert.Contains("Dialog Type: Regular Topic", output, StringComparison.Ordinal);
    }

    /// <summary>
    ///     An id naming a DIAL and a spell (19 such ids in Morrowind.esm): the DIAL panel, then the spell named. Near
    ///     miss: the DIAL panel alone, the spell silently left out.
    /// </summary>
    [Fact]
    public void ARecordWithoutAViewIsNamedNotOmitted()
    {
        var records = new RecordCollection
        {
            IsTes3 = true,
            GenericRecords =
            [
                new GenericEsmRecord
                {
                    FormId = 0x00000020,
                    RecordType = "DIAL",
                    EditorId = "fire bite",
                    Tes3 = Tes3RecordData.Empty
                },
                new GenericEsmRecord
                {
                    FormId = 0x00000041,
                    RecordType = "SPEL",
                    EditorId = "fire bite",
                    Tes3 = Tes3RecordData.Empty
                }
            ],
            DialogTopics = [Tes3DialogueFixtures.Topic(0x00000020, "fire bite")]
        };

        var output = CliHelpers.CaptureSpectreOutput(console =>
        {
            console.Profile.Width = WideConsole;
            ShowCommand.TryRender(records, records.CreateResolver(), null, "fire bite", new ShowRenderContext(console));
        });

        Assert.Contains("2 records are named \"fire bite\": DIAL, SPEL", output, StringComparison.Ordinal);
        Assert.Contains("Dialog Type: Regular Topic", output, StringComparison.Ordinal);
        Assert.Contains("Also SPEL 0x00000041 fire bite: show it by its FormID.", output, StringComparison.Ordinal);
    }
}
