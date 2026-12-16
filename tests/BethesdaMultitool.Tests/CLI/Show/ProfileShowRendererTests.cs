using System.Text;
using BethesdaMultitool.CLI.Show;
using BethesdaMultitool.Core.Formats.Esm.Export.Support;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.Parsing;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Generated;
using BethesdaMultitool.Core.Formats.Esm.Records;
using BethesdaMultitool.Core.Formats.Esm.Runtime;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Helpers;
using Spectre.Console;
using Xunit;

namespace BethesdaMultitool.Tests.CLI.Show;

/// <summary>
///     <c>show</c> reads only the record it shows: a schema-read master holds over 100,000 records, and reading a
///     record's tree decodes it.
/// </summary>
public sealed class ProfileShowRendererTests
{
    private const uint First = 0x00001001;
    private const uint Second = 0x00001002;

    [Theory]
    [InlineData(Second, null)]
    [InlineData(null, "SECONDSWORD")]
    public void ALookupDecodesOnlyTheRecordItShows(uint? formId, string? editorId)
    {
        byte[][] stored = [Weapon(First, "FirstSword"), Weapon(Second, "SecondSword"), Weapon(0x00001003, "ThirdSword")];
        byte[] file = [.. stored.SelectMany(static record => record)];
        var accessor = new RecordingAccessor(file);
        var source = new DecodedTreeSource(
            new RecordParserContext(new EsmRecordScanResult(), null, accessor, file.Length, null),
            SkyrimSchema.Records.ToDictionary(static record => record.Signature, StringComparer.Ordinal));
        var records = new RecordCollection
        {
            Game = BethesdaGame.Skyrim,
            GenericRecords =
            [
                .. stored.Select((record, i) => new GenericEsmRecord
                {
                    FormId = First + (uint)i,
                    RecordType = "WEAP",
                    EditorId = ((string[])["FirstSword", "SecondSword", "ThirdSword"])[i],
                    TreeSource = source,
                    Descriptor = new DetectedMainRecord("WEAP", (uint)record.Length - 24, 0, First + (uint)i,
                        stored.Take(i).Sum(static before => before.Length), false) { HeaderSize = 24 }
                })
            ]
        };
        using var writer = new StringWriter();
        var console = AnsiConsole.Create(new AnsiConsoleSettings
        {
            Ansi = AnsiSupport.No,
            ColorSystem = ColorSystemSupport.NoColors,
            Out = new AnsiConsoleOutput(writer)
        });

        Assert.True(new ProfileShowRenderer().TryShow(records, new FormIdResolver([], [], []), formId, editorId,
            new ShowRenderContext(console, true)));

        Assert.Contains("SecondSword", writer.ToString(), StringComparison.Ordinal);
        Assert.NotEmpty(accessor.Reads);
        Assert.All(accessor.Reads, position =>
            Assert.InRange(position, stored[0].Length, stored[0].Length + stored[1].Length - 1));
    }

    private static byte[] Weapon(uint formId, string editorId) =>
        EsmTestFileBuilder.BuildRecord("WEAP", formId, 0, ("EDID", Encoding.ASCII.GetBytes(editorId + "\0")));

    private sealed class RecordingAccessor(byte[] file) : IMemoryAccessor
    {
        private readonly ByteArrayMemoryAccessor _file = new(file);

        internal List<long> Reads { get; } = [];

        public int ReadArray(long position, byte[] array, int offset, int count)
        {
            Reads.Add(position);
            return _file.ReadArray(position, array, offset, count);
        }
    }
}
