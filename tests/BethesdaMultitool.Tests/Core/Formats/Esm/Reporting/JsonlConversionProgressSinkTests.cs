using System.Text.Json;
using BethesdaMultitool.Core.Formats.Esm.Reporting;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.Reporting;

public sealed class JsonlConversionProgressSinkTests
{
    [Fact]
    public void WritesStableEventIdentityAndCompletionFields()
    {
        var path = Path.Combine(Path.GetTempPath(), $"conversion-events-{Guid.NewGuid():N}.jsonl");
        try
        {
            using (var sink = new JsonlConversionProgressSink(path))
            {
                sink.OnEvent(new ConversionProgressEvent
                {
                    Timestamp = DateTimeOffset.UnixEpoch,
                    Severity = ConversionEventSeverity.Warning,
                    Phase = "References",
                    FormType = "SCPT",
                    FormId = 0x0012ABCD,
                    Code = "script.suppress-unsafe-reference-table",
                    Message = "Human wording is not the machine-readable key.",
                    Metadata = new Dictionary<string, string?>
                    {
                        ["script-editor-id"] = "SomeScript",
                        ["nullable"] = null,
                        ["script-source-form-id"] = "0x01123456"
                    }
                });
                sink.OnComplete(new ConversionPipelineStats
                {
                    RecordsEmitted = 3,
                    RecordsSkipped = 1,
                    OutputBytes = 123
                });
            }

            var lines = File.ReadAllLines(path);
            Assert.Equal(2, lines.Length);

            using var eventJson = JsonDocument.Parse(lines[0]);
            var evt = eventJson.RootElement;
            Assert.Equal(2, evt.GetProperty("SchemaVersion").GetInt32());
            Assert.Equal("Event", evt.GetProperty("Kind").GetString());
            Assert.Equal("SCPT", evt.GetProperty("FormType").GetString());
            Assert.Equal("0x0012ABCD", evt.GetProperty("FormId").GetString());
            Assert.Equal("script.suppress-unsafe-reference-table", evt.GetProperty("Code").GetString());
            var metadata = evt.GetProperty("Metadata");
            Assert.Equal("SomeScript", metadata.GetProperty("script-editor-id").GetString());
            Assert.Equal(JsonValueKind.Null, metadata.GetProperty("nullable").ValueKind);
            Assert.Equal(
                ["nullable", "script-editor-id", "script-source-form-id"],
                metadata.EnumerateObject().Select(property => property.Name).ToArray());

            using var completeJson = JsonDocument.Parse(lines[1]);
            var complete = completeJson.RootElement;
            Assert.Equal("Complete", complete.GetProperty("Kind").GetString());
            Assert.Equal(2, complete.GetProperty("SchemaVersion").GetInt32());
            Assert.Equal((3, 1), (complete.GetProperty("RecordsEmitted").GetInt32(),
                complete.GetProperty("RecordsSkipped").GetInt32()));
            Assert.False(complete.TryGetProperty("RecordsConsidered", out _));
            Assert.False(complete.TryGetProperty("RecordsFailed", out _));
            Assert.Equal(123, complete.GetProperty("OutputBytes").GetInt64());
        }
        finally
        {
            File.Delete(path);
        }
    }
}