using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using BethesdaMultitool.CLI.Commands.Analysis;
using BethesdaMultitool.CLI.Show;
using BethesdaMultitool.Core.Analysis;
using BethesdaMultitool.Core.Formats.Esm.Parsing;
using BethesdaMultitool.Core.Semantic;
using BethesdaMultitool.Tests.Helpers;
using Spectre.Console;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.Parsing;

/// <summary>
///     A lookup of definitions loads a plugin without its placed world, and prints what the full load prints. Any
///     other lookup gets the full load.
/// </summary>
[Collection("Logger")]
public sealed class EsmDefinitionScannerTests : IDisposable
{
    private const uint LeverScript = 0x00001001;
    private const uint Lever = 0x00002001;
    private const uint World = 0x00003000;
    private const uint Cell = 0x00003100;
    private const uint Interior = 0x00003300;
    private const uint LeverRef = 0x00004001;
    private const uint Marker = 0x00004002;
    private const uint NavMesh = 0x00004003;
    private const uint Hazard = 0x00004004;
    private const uint Guard = 0x00005001;
    private const uint WatchLever = 0x00006001;
    private const uint Topic = 0x00007001;
    private const uint Line = 0x00007002;

    private readonly CliExeRunner.TempDirectory _folder = CliExeRunner.CreateTempDirectory();

    public void Dispose() => _folder.Dispose();

    [Theory]
    [InlineData("FalloutNV.esm")] // read by the typed handlers
    [InlineData("Skyrim.esm")] // read by the schema
    [InlineData("SeventySix.esm")]
    [InlineData("Starfield.esm")]
    public async Task ADefinitionLookupPrintsWhatTheFullLoadPrints(string fileName)
    {
        var plugin = CliExeRunner.WritePlugin(_folder, fileName, Plugin());
        uint[] ids = [LeverScript, Lever, Guard, WatchLever, Topic, Line];

        using var full = await LoadAsync(plugin, null);
        using var definitions = await LoadAsync(plugin, [.. ids.Select(static id => $"0x{id:X8}")]);

        Assert.Equal(ids, definitions.RawResult.EsmRecords!.MainRecords.Select(static record => record.FormId).Order());
        Assert.NotEmpty(full.Records.Cells);
        Assert.Empty(definitions.Records.Cells);
        Assert.Equal(full.Resolver.EditorIds, definitions.Resolver.EditorIds);
        Assert.Equal(full.Resolver.DisplayNames, definitions.Resolver.DisplayNames);
        Assert.Equal(full.Resolver.RefToBase, definitions.Resolver.RefToBase);
        Assert.Equal("TestNavMesh", definitions.Resolver.EditorIds[NavMesh]);
        Assert.Equal("Old Mill", definitions.Resolver.DisplayNames[Marker]);
        Assert.Equal("Cellar", definitions.Resolver.DisplayNames[Interior]);
        Assert.Equal(Lever, full.Resolver.RefToBase[Hazard]); // named by its base, as any placement
        Assert.All(ids, id => Assert.Equal(Print(full, id), Print(definitions, id)));
        Assert.Contains("Town Guard", Print(definitions, Guard), StringComparison.Ordinal); // stored compressed
    }

    /// <summary>The variable belongs to the script of the object the reference places, and no placement is parsed.</summary>
    [Fact]
    public async Task AConditionOnAPlacedReferenceStillNamesTheVariable()
    {
        var plugin = CliExeRunner.WriteFalloutNvEsm(_folder, Plugin());

        using var definitions = await LoadAsync(plugin, ["WATCHlever"]);

        Assert.Empty(definitions.RawResult.EsmRecords!.RefrRecords);
        Assert.Contains("bPulled", Print(definitions, WatchLever), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("0x00004001")] // a placed reference
    [InlineData("LeverRef")]
    [InlineData("3100")] // a cell
    [InlineData("TestCell")]
    [InlineData("testworld")]
    [InlineData("TestNavMesh")]
    [InlineData("0x00999999")] // nothing
    [InlineData("NoSuchRecord")]
    [InlineData("0")]
    [InlineData("0x")]
    public async Task AnyOtherLookupGetsTheFullLoad(string id)
    {
        var plugin = CliExeRunner.WriteFalloutNvEsm(_folder, Plugin());

        Assert.Null(Scan(plugin, id));
        Assert.Null(Scan(plugin, "Guard", id));
        Assert.NotNull(Scan(plugin, "Guard", $"0x{Line:X8}"));

        var progress = new LoadingProgress();
        using var loaded = await SemanticFileLoader.LoadAsync(plugin, new SemanticFileLoadOptions
        {
            AnalysisProgress = progress,
            DefinitionIds = ["Guard", id]
        }, TestContext.Current.CancellationToken);
        Assert.Equal(1, progress.Loads);
        Assert.NotEmpty(loaded.Records.Cells);
        Assert.Empty(loaded.Records.PlacementBases);
    }

    [Fact]
    public void AnIdSharedWithThePlacedWorldGetsTheFullLoad()
    {
        var plugin = CliExeRunner.WriteFalloutNvEsm(_folder, Plugin().AddTopLevelGrup("MISC",
            EsmTestFileBuilder.BuildRecord("MISC", Marker, 0, ("EDID", Text("SharedFormId"))),
            EsmTestFileBuilder.BuildRecord("MISC", 0x00008001, 0, ("EDID", Text("LeverRef")))));

        Assert.Null(Scan(plugin, $"0x{Marker:X8}"));
        Assert.Null(Scan(plugin, "SharedFormId"));
        Assert.Null(Scan(plugin, "LeverRef"));
        Assert.NotNull(Scan(plugin, "0x00008001"));
    }

    private static AnalysisResult? Scan(string plugin, params string[] ids) =>
        EsmDefinitionScanner.TryAnalyze(plugin, File.ReadAllBytes(plugin), ids, null,
            TestContext.Current.CancellationToken);

    private sealed class LoadingProgress : IProgress<AnalysisProgress>
    {
        public int Loads { get; private set; }

        public void Report(AnalysisProgress value)
        {
            if (value.Phase == "Loading")
            {
                Loads++;
            }
        }
    }

    private static Task<UnifiedAnalysisResult> LoadAsync(string plugin, IReadOnlyList<string>? ids) =>
        SemanticFileLoader.LoadAsync(plugin, new SemanticFileLoadOptions { DefinitionIds = ids },
            TestContext.Current.CancellationToken);

    private static string Print(UnifiedAnalysisResult result, uint id)
    {
        using var writer = new StringWriter();
        var console = AnsiConsole.Create(new AnsiConsoleSettings
        {
            Ansi = AnsiSupport.No,
            ColorSystem = ColorSystemSupport.NoColors,
            Out = new AnsiConsoleOutput(writer)
        });
        console.Profile.Width = 200;
        Assert.True(ShowCommand.TryRender(result.Records, result.Resolver, id, null, new ShowRenderContext(console, true)));
        return writer.ToString();
    }

    /// <summary>
    ///     A lever with a script, placed twice; a package that asks for a variable of the placed lever; a compressed
    ///     NPC; a topic with one line; a worldspace with a cell and its landscape; an interior with a map marker, a
    ///     placed hazard and a compressed navmesh that has an editor ID.
    /// </summary>
    private static EsmTestFileBuilder Plugin() => new EsmTestFileBuilder()
        .AddTopLevelGrup("SCPT", EsmTestFileBuilder.BuildRecord("SCPT", LeverScript, 0,
            ("EDID", Text("LeverSCRIPT")), ("SCHR", Words(0, 0, 0, 1, 0)), ("SLSD", Words(3, 0, 0, 0, 1, 0)),
            ("SCVR", Text("bPulled"))))
        .AddTopLevelGrup("ACTI", EsmTestFileBuilder.BuildRecord("ACTI", Lever, 0,
            ("EDID", Text("Lever")), ("FULL", Text("Rusty Lever")), ("SCRI", Words(LeverScript))))
        .AddTopLevelGrup("NPC_", Compressed(EsmTestFileBuilder.BuildRecord("NPC_", Guard, 0x00040000,
            ("EDID", Text("Guard")), ("FULL", Text("Town Guard")))))
        // GetScriptVariable(LeverRef, variable 3) == 1
        .AddTopLevelGrup("PACK", EsmTestFileBuilder.BuildRecord("PACK", WatchLever, 0,
            ("EDID", Text("WatchLever")), ("PKDT", Words(0, 6, 0)),
            ("CTDA", Words(0, 0x3F800000, 53, LeverRef, 3, 0, 0))))
        .AddRawChunk(Group("DIAL", 0,
            EsmTestFileBuilder.BuildRecord("DIAL", Topic, 0, ("EDID", Text("AskLever")), ("FULL", Text("The lever?"))),
            Group(Topic, 7, EsmTestFileBuilder.BuildRecord("INFO", Line, 0, ("DATA", [0, 0, 0, 0]),
                ("TRDT", new byte[24]), ("NAM1", Text("Leave it be."))))))
        .AddWorldspace(new EsmTestFileBuilder.WorldspaceData
        {
            FormId = World,
            EditorId = "TestWorld",
            FullName = "Test World",
            ExteriorCells =
            [
                new EsmTestFileBuilder.CellData
                {
                    FormId = Cell, EditorId = "TestCell", GridX = 1, GridY = 2,
                    Land = new EsmTestFileBuilder.LandData { FormId = 0x00003200, HeightOffset = 4 },
                    TemporaryRefs =
                    [
                        new EsmTestFileBuilder.PlacedRefData
                        {
                            RecordType = "REFR", FormId = LeverRef, BaseFormId = Lever, EditorId = "LeverRef"
                        }
                    ]
                }
            ]
        })
        .AddRawChunk(Group("CELL", 0,
            EsmTestFileBuilder.BuildRecord("CELL", Interior, 0,
                ("EDID", Text("TestInterior")), ("FULL", Text("Cellar")), ("DATA", [1])),
            Group(Interior, 6, Group(Interior, 8, EsmTestFileBuilder.BuildRecord("REFR", Marker, 0x400,
                ("NAME", Words(Lever)), ("XMRK", []), ("FULL", Text("Old Mill")), ("DATA", new byte[24])),
                // A hazard stands in its cell's own list in the full load; both loads link it to its base
                EsmTestFileBuilder.BuildRecord("PHZD", Hazard, 0, ("NAME", Words(Lever)), ("DATA", new byte[24]))),
                Group(Interior, 9, Compressed(EsmTestFileBuilder.BuildRecord("NAVM", NavMesh, 0x00040000,
                    ("EDID", Text("TestNavMesh")), ("NVER", Words(11)), ("NVVX", new byte[1200])))))));

    private static byte[] Group(string label, int type, params byte[][] content) =>
        Group(BinaryPrimitives.ReadUInt32LittleEndian(Encoding.ASCII.GetBytes(label)), type, content);

    private static byte[] Group(uint label, int type, params byte[][] content) =>
    [
        .. "GRUP"u8, .. Words((uint)(24 + content.Sum(static part => part.Length)), label, (uint)type, 0, 0),
        .. content.SelectMany(static part => part)
    ];

    private static byte[] Text(string value) => Encoding.ASCII.GetBytes(value + "\0");

    private static byte[] Words(params uint[] values) => [.. values.SelectMany(BitConverter.GetBytes)];

    /// <summary>Stores a record's payload as the game does: its size, then a zlib stream.</summary>
    private static byte[] Compressed(byte[] record)
    {
        const int header = 24;
        using var stored = new MemoryStream();
        stored.Write(record, 0, header);
        stored.Write(BitConverter.GetBytes(record.Length - header));
        using (var zlib = new ZLibStream(stored, CompressionLevel.Optimal, leaveOpen: true))
        {
            zlib.Write(record, header, record.Length - header);
        }

        var result = stored.ToArray();
        BinaryPrimitives.WriteInt32LittleEndian(result.AsSpan(4), result.Length - header);
        return result;
    }
}
