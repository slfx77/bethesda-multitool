using System.CommandLine;
using System.Globalization;
using BethesdaMultitool.CLI.Commands.Mesh;
using BethesdaMultitool.CLI.Commands.Scene;
using BethesdaMultitool.CLI.Shared;
using BethesdaMultitool.Core.Modeling;
using BethesdaMultitool.Core.Modeling.Scene;
using BethesdaMultitool.Core.Modeling.Scene.Arena;
using BethesdaMultitool.Tests.Core.Modeling.Scene.Arena;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Assets;
using Slfx77.Multitool.Core.Localization;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Catalog;
using Slfx77.Multitool.Core.Models.Export;
using Slfx77.Multitool.Core.Models.Inspection.Dump;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;

namespace BethesdaMultitool.Tests.CLI.Commands.Scene;

/// <summary>
///     The export light choice on the command line and in the workflows (LIT-EXPORT design 2026-11-11, stage 1, sections 5
///     and 7): <c>--light game|none</c> on <c>scene convert</c> and <c>mesh convert</c>, <c>game</c> by default, any other
///     value refused; the choice reaches the reader of a conversion as <see cref="ClassicExportLight.AppOption" /> and never
///     an inspection; on <c>none</c> the conversion's registry puts the "unlit export requested" row first on the Arena,
///     Battlespire, Redguard and Shadowkey documents and on no other; the commands that report on what a conversion writes
///     (fidelity, package, a Conversion dump) read with <c>game</c>. And for the one reader family whose own tests do not
///     already pin it (Arena; Battlespire's, Redguard's and Shadowkey's light option tests do), <c>none</c> reads exactly
///     the document the reader read before this package. Only the GLB writer runs (a <c>.blend</c> would launch Blender);
///     the memory gate is injected with an ample sample.
/// </summary>
public sealed class SceneConvertLightOptionTests : IDisposable
{
    private const string FormatId = "test.scene";

    private const string MeshLightHelpKey = "Cli_MeshCommand_CreateLightOption_Description_Help";

    private const string SceneLightHelpKey = "Cli_SceneCommand_CreateLightOption_Description_Help";

    private const string UnlitRowText = "The game's light is not applied: unlit export requested.";

    private readonly string _directory = Directory.CreateTempSubdirectory("bmt-scene-light-").FullName;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>Removes the temporary directory.</summary>
    public void Dispose()
    {
        try
        {
            Directory.Delete(_directory, true);
        }
        catch (IOException)
        {
            // A leftover temporary directory is harmless; the test result stands.
        }
    }

    /// <summary>
    ///     Both convert commands declare <c>--light</c> with its help from each command's own <c>Cli_*</c> resource (under
    ///     <c>mesh convert</c> only the Shadowkey zone is lit, so its help never names the scene games), one value, default
    ///     <c>game</c>; <c>game</c> and <c>none</c> parse; <c>bright</c>, a missing value and an option name as the value are
    ///     usage errors (exit 2 through each command's mapping). <c>scene info</c> and <c>mesh info</c> take no light choice.
    ///     ⛔ Near misses: an option without a default (the omitted value reads null, not <c>game</c>); an option without
    ///     the allowed values (<c>bright</c> parses); an option added to the info commands too.
    /// </summary>
    [Fact]
    public void LightOption_ParsesGameAndNone_DefaultsToGame_AndRefusesAnyOtherValue()
    {
        var root = new RootCommand();
        root.Subcommands.Add(SceneCommand.Create());
        root.Subcommands.Add(MeshCommand.Create());
        string[][] converts = [["scene", "convert", "L8.BS6", "out"], ["mesh", "convert", "testzone.zmp", "out"]];
        foreach (var convert in converts)
        {
            var group = root.Subcommands.Single(command => command.Name == convert[0]);
            var option = group.Subcommands.Single(command => command.Name == "convert").Options
                .Single(candidate => candidate.Name == "--light");
            var scene = convert[0] == "scene";
            Assert.Equal(CliText.Get(scene ? SceneLightHelpKey : MeshLightHelpKey), option.Description);
            Assert.StartsWith(
                scene
                    ? "game (the default) exports an Arena, Battlespire or Redguard scene"
                    : "game (the default) exports a Shadowkey zone",
                option.Description, StringComparison.Ordinal);
            Assert.Equal(1, option.Arity.MinimumNumberOfValues);
            Assert.Equal(1, option.Arity.MaximumNumberOfValues);
            Assert.False(option.Required);
            Assert.DoesNotContain(group.Subcommands.Single(command => command.Name == "info").Options,
                static candidate => candidate.Name == "--light");

            var omitted = root.Parse(convert);
            Assert.Empty(omitted.Errors);
            Assert.Equal(ClassicExportLight.GameValue, omitted.GetValue<string>("--light"));
            foreach (var value in new[] { ClassicExportLight.GameValue, ClassicExportLight.NoneValue })
            {
                var given = root.Parse([.. convert, "--light", value]);
                Assert.Empty(given.Errors);
                Assert.Equal(value, given.GetValue<string>("--light"));
            }

            string[][] refused =
            [
                [.. convert, "--light", "bright"], [.. convert, "--light"], [.. convert, "--light", "--overwrite"]
            ];
            foreach (var args in refused)
            {
                var parse = root.Parse(args);
                Assert.True(parse.Errors.Count > 0, string.Join(' ', args) + " parsed without an error");
                var exit = convert[0] == "scene"
                    ? SceneCommand.MapUsageExitCode(parse, 1)
                    : MeshCommand.MapUsageExitCode(parse, 1);
                Assert.Equal(SceneCommand.UsageExitCode, exit);
            }

            Assert.True(root.Parse([convert[0], "info", convert[2], "--light", "none"]).Errors.Count > 0);
        }
    }

    /// <summary>
    ///     <c>scene convert</c> hands the choice to the reader: no <c>--light</c> reads with <c>game</c>, <c>none</c> with
    ///     <c>none</c>, and each writes its GLB; a value other than game or none handed to the command directly is a usage
    ///     error (2) before any read or output. <c>scene info</c> reads without the option. ⛔ Near misses: a workflow that
    ///     drops the choice (the option is missing from the read), the choice checked after the read (the reader is read),
    ///     the choice handed to the inspection too.
    /// </summary>
    [Fact]
    public async Task SceneConvert_HandsTheChoiceToTheReader_WhileInfoReadsWithoutIt()
    {
        var scene = WriteScene("level.scn");
        var reader = new CapturingReader(FormatId);
        var registry = new ModelSourceRegistry([reader]);

        foreach (var (folder, light, expected) in new[]
                 {
                     ("default", (string?)null, ClassicExportLight.GameValue),
                     ("none", ClassicExportLight.NoneValue, ClassicExportLight.NoneValue),
                     ("game", ClassicExportLight.GameValue, ClassicExportLight.GameValue)
                 })
        {
            var before = reader.Options.Count;
            var (exit, text) = await ConvertSceneAsync(scene, folder, registry, light);
            Assert.Equal(0, exit);
            Assert.True(File.Exists(Path.Combine(_directory, folder, "level.glb")), text);
            var reads = reader.Options.Skip(before).ToList();
            Assert.NotEmpty(reads);
            Assert.All(reads, options => Assert.Equal(expected, options[ClassicExportLight.AppOption]));
        }

        var beforeRefusal = reader.Options.Count;
        var (refusedExit, refusedText) = await ConvertSceneAsync(scene, "bright", registry, "bright");
        Assert.Equal(SceneCommand.UsageExitCode, refusedExit);
        Assert.Contains(MeshCommand.LightValueRefusal, refusedText, StringComparison.Ordinal);
        Assert.Equal(beforeRefusal, reader.Options.Count);
        Assert.False(Directory.Exists(Path.Combine(_directory, "bright")));

        var beforeInfo = reader.Options.Count;
        var infoError = new StringWriter();
        var infoExit = await SceneCommand.ExecuteInfoAsync(scene, null, null, false, false, new StringWriter(),
            new MemoryStream(), infoError, Token, AmpleMemory(), readers: registry);
        Assert.Equal(0, infoExit);
        var inspections = reader.Options.Skip(beforeInfo).ToList();
        Assert.NotEmpty(inspections);
        Assert.All(inspections, options => Assert.False(options.ContainsKey(ClassicExportLight.AppOption)));
    }

    /// <summary>
    ///     <c>mesh convert</c> refuses a value other than game or none before it opens the input: on a missing input the
    ///     refusal exits 2 with its message, while the same missing input under <c>none</c> fails as a missing file (1),
    ///     so the 2 is the light value's. ⛔ Near miss: the value checked after the input is opened (exit 1 both times).
    /// </summary>
    [Fact]
    public async Task MeshConvert_RefusesAnotherLightValue_BeforeOpeningTheInput()
    {
        var missing = Path.Combine(_directory, "missing.nif");

        var refused = await ConvertMeshAsync(missing, "bright");
        var control = await ConvertMeshAsync(missing, ClassicExportLight.NoneValue);

        Assert.Equal(MeshCommand.UsageExitCode, refused.Exit);
        Assert.Contains(MeshCommand.LightValueRefusal, refused.Error, StringComparison.Ordinal);
        Assert.Equal(1, control.Exit);
        Assert.DoesNotContain(MeshCommand.LightValueRefusal, control.Error, StringComparison.Ordinal);
        Assert.Contains("existing file", control.Error, StringComparison.Ordinal);
    }

    /// <summary>
    ///     The conversion registry (<see cref="BethesdaModelWorkflow.WithUnlitExportRow" />) wraps a classic lit format's
    ///     reader only: under <c>none</c> the wrapped read is the reader's own document with the not-applied row FIRST
    ///     (Information, "unlit export requested") and its coverage itself; under <c>game</c> and without the option it is
    ///     the reader's result itself; an unknown value is refused before the reader reads. The format id, probe, metadata
    ///     and inspection capability pass through; another format's reader is the same instance and gains no row; a
    ///     registry without a lit format is returned as it is. ⛔ Near misses: a row on every format (the plain reader's
    ///     document gains one), a row appended last, a row on <c>game</c>, the choice checked after the read.
    /// </summary>
    [Fact]
    public async Task UnlitExportRow_IsFirst_OnTheClassicLitFormatsOnly()
    {
        var lit = new CapturingReader(ArenaSceneFormat.MifFormatId);
        var plain = new CapturingReader(FormatId);
        var registry = new ModelSourceRegistry([lit, plain]);

        var wrapped = BethesdaModelWorkflow.WithUnlitExportRow(registry);

        Assert.NotSame(registry, wrapped);
        Assert.Equal([ArenaSceneFormat.MifFormatId, FormatId], wrapped.Registrations.Select(static r => r.FormatId));
        Assert.Same(plain, wrapped.GetReader(FormatId));
        var reader = wrapped.GetReader(ArenaSceneFormat.MifFormatId);
        Assert.NotSame(lit, reader);
        Assert.Equal(ArenaSceneFormat.MifFormatId, reader.FormatId);
        Assert.True(reader.SupportsInspectionWithoutPixelDecoding);
        Assert.Same(lit.FormatMetadata, Assert.IsAssignableFrom<IModelSourceFormatMetadataProvider>(reader).FormatMetadata);
        Assert.Equal(ModelProbeKind.Supported, reader.Probe(Candidate()).Kind);

        var none = await ReadSceneAsync(reader, ClassicExportLight.NoneValue);
        var original = lit.Last!;
        Assert.Same(original.Coverage, none.Coverage);
        Assert.Equal(original.Document.Diagnostics.Count + 1, none.Document.Diagnostics.Count);
        var row = none.Document.Diagnostics[0];
        Assert.Equal(ClassicExportLight.NotAppliedCode, row.Code);
        Assert.Equal(SceneDiagnosticSeverity.Information, row.Severity);
        Assert.Equal(UnlitRowText, Text(row));
        Assert.Equal(Json(ClassicExportLight.WithRow(original.Document,
            ClassicExportLight.NotAppliedRow(ClassicExportLight.UnlitExportReason))), Json(none.Document));

        var game = await ReadSceneAsync(reader, ClassicExportLight.GameValue);
        Assert.Same(lit.Last, game);
        var absent = await ReadSceneAsync(reader, null);
        Assert.Same(lit.Last, absent);
        Assert.Empty(absent.Document.Diagnostics);

        var plainNone = await ReadSceneAsync(wrapped.GetReader(FormatId), ClassicExportLight.NoneValue);
        Assert.Same(plain.Last, plainNone);
        Assert.Empty(plainNone.Document.Diagnostics);

        var readsBefore = lit.Options.Count;
        var error = await Assert.ThrowsAsync<ArgumentException>(() => ReadSceneAsync(reader, "bright"));
        Assert.Equal("appOptions", error.ParamName);
        Assert.Equal(readsBefore, lit.Options.Count);

        var unlitOnly = new ModelSourceRegistry([new CapturingReader(FormatId), new CapturingReader("bmt.shadowkey.mesh")]);
        Assert.Same(unlitOnly, BethesdaModelWorkflow.WithUnlitExportRow(unlitOnly));
    }

    /// <summary>
    ///     The real conversion registries wrap exactly the classic lit readers: the scene registry its Arena map and chunk,
    ///     Battlespire level and Redguard map readers, the model registry its Shadowkey zone reader; ids and order stay,
    ///     and each wrapped scene reader still declares its format metadata (the <c>dimension:</c> line reads it).
    ///     ⛔ Near misses: a format missing from the list (Arena's chunk, say) keeps its reader unwrapped and its unlit export
    ///     carries no row; a wrapper without the metadata drops the dimension.
    /// </summary>
    [Fact]
    public void TheConversionRegistries_WrapExactlyTheClassicLitReaders()
    {
        Assert.Equal(["bmt.arena.mif", "bmt.arena.rmd", "bmt.battlespire.bs6", "bmt.redguard.rgm", "bmt.shadowkey.zone"],
            BethesdaModelWorkflow.ClassicLitFormats);

        var scene = BethesdaSceneRegistration.CreateReaders();
        var wrappedScene = BethesdaModelWorkflow.WithUnlitExportRow(scene);
        Assert.Equal(scene.Registrations.Select(static r => r.FormatId), wrappedScene.Registrations.Select(static r => r.FormatId));
        Assert.Equal(["bmt.arena.mif", "bmt.arena.rmd", "bmt.battlespire.bs6", "bmt.redguard.rgm"], Wrapped(scene, wrappedScene));
        foreach (var id in new[] { "bmt.arena.mif", "bmt.arena.rmd", "bmt.battlespire.bs6", "bmt.redguard.rgm" })
        {
            Assert.IsAssignableFrom<IModelSourceFormatMetadataProvider>(wrappedScene.GetReader(id));
        }

        var model = BethesdaModelWorkflow.CreateReaders();
        var wrappedModel = BethesdaModelWorkflow.WithUnlitExportRow(model);
        Assert.Equal(model.Registrations.Select(static r => r.FormatId), wrappedModel.Registrations.Select(static r => r.FormatId));
        Assert.Equal(["bmt.shadowkey.zone"], Wrapped(model, wrappedModel));
    }

    /// <summary>
    ///     The commands that report on what a conversion writes read with the default choice: <c>mesh fidelity</c>,
    ///     <c>mesh package</c> and a Conversion-purpose <c>mesh dump</c> carry <c>game</c>; <c>mesh info</c>,
    ///     <c>mesh validate</c> and an Inspection dump carry none. <see cref="BethesdaModelWorkflow.WithExportLight" /> adds
    ///     the choice and keeps every other option, the given bag unchanged. ⛔ Near misses: a fidelity or package read
    ///     without the choice (it would describe a document the conversion does not write once a lit reader is there), the
    ///     choice on an inspection.
    /// </summary>
    [Fact]
    public async Task ReportingRequests_CarryTheDefaultChoice_AndInspectionsNone()
    {
        await using var source = new InMemoryAssetSource("light-requests");
        var item = ModelInputItem.ContainerEntry(new ModelSourceItem(source, source.Add("testzone.zmp", [1, 2, 3])),
            Path.Combine(_directory, "zones.bsa"));
        using var output = new MemoryStream();

        Assert.Equal(ClassicExportLight.GameValue, Light(BethesdaModelWorkflow.CreateFidelityRequest(item,
            new ModelConvertOptions("glb"), null).AppOptions));
        Assert.Equal(ClassicExportLight.GameValue, Light(BethesdaModelWorkflow.CreatePackageRequest(item,
            Path.Combine(_directory, "a.zip"), new ModelConvertOptions("blend"), null).AppOptions));
        Assert.Equal(ClassicExportLight.GameValue, Light(BethesdaModelWorkflow.CreateDumpRequest(item, output, false, null,
            purpose: ModelReadPurpose.Conversion).AppOptions));
        Assert.Null(Light(BethesdaModelWorkflow.CreateDumpRequest(item, output, false, null).AppOptions));
        Assert.Null(Light(BethesdaModelWorkflow.CreateInspectionRequest(item, null).AppOptions));
        Assert.Null(Light(BethesdaModelWorkflow.CreateValidationRequest(item, null).AppOptions));

        var bag = BethesdaModelWorkflow.CreateAppOptions("battlespire");
        var none = BethesdaModelWorkflow.WithExportLight(bag, ClassicExportLightMode.None);
        Assert.Equal(ClassicExportLight.NoneValue, Light(none));
        Assert.Equal(bag.Count + 1, none.Count);
        Assert.All(bag, pair => Assert.Equal(pair.Value, none[pair.Key]));
        Assert.Null(Light(bag));
    }

    /// <summary>
    ///     Arena (the reader family whose own tests pin only "no program, no light row" for <c>none</c>): on a synthetic
    ///     interior map and a wilderness chunk, the reader's <c>none</c> document is byte for byte (as the document JSON
    ///     states it) the document it reads without the option, which is the read before this package; through the
    ///     conversion registry the same read gains only the not-applied row, first. Control: <c>game</c> differs (a light
    ///     row comes first: the baked row for the interior, the no-sky-moment row for the chunk), so the option reaches
    ///     the reader and the equality is not vacuous. ⛔ Near misses: a reader that lights or annotates on <c>none</c>;
    ///     a registry that drops or reorders anything besides the row.
    /// </summary>
    [Fact]
    public async Task ArenaLightNone_IsTheReadBeforeThisPackage_AndTheConversionAddsOnlyTheRow()
    {
        var registry = BethesdaModelWorkflow.WithUnlitExportRow(BethesdaSceneRegistration.CreateReaders());
        foreach (var (bytes, name, formatId) in new[]
                 {
                     (InteriorMap(), ArenaSceneTestData.MapName, ArenaSceneFormat.MifFormatId),
                     (ArenaSceneTestData.RawRmd(5), "WILD099.RMD", ArenaSceneFormat.RmdFormatId)
                 })
        {
            IModelSourceReader reader = formatId == ArenaSceneFormat.RmdFormatId
                ? new ArenaRmdSceneModelReader()
                : new ArenaMifSceneModelReader();
            var absent = await ReadArenaAsync(reader, bytes, name, null);
            var none = await ReadArenaAsync(reader, bytes, name, ClassicExportLight.NoneValue);
            var game = await ReadArenaAsync(reader, bytes, name, ClassicExportLight.GameValue);
            var converted = await ReadArenaAsync(registry.GetReader(formatId), bytes, name, ClassicExportLight.NoneValue);

            var expected = Json(absent.Document);
            Assert.Equal(expected, Json(none.Document));
            Assert.NotEqual(expected, Json(game.Document));
            Assert.Contains(game.Document.Diagnostics[0].Code,
                new[] { ClassicExportLight.BakedCode, ClassicExportLight.NotAppliedCode });
            Assert.DoesNotContain(none.Document.Diagnostics, static diagnostic =>
                diagnostic.Code is ClassicExportLight.BakedCode or ClassicExportLight.NotAppliedCode);
            Assert.Equal(Json(ClassicExportLight.WithRow(absent.Document,
                ClassicExportLight.NotAppliedRow(ClassicExportLight.UnlitExportReason))), Json(converted.Document));
            Assert.Equal(UnlitRowText, Text(converted.Document.Diagnostics[0]));
        }
    }

    /// <summary>A gate whose every sample reports 64 GiB available, so admission never waits on the host.</summary>
    private static ModelMemoryGate AmpleMemory()
    {
        return new ModelMemoryGate(() => new ModelMemorySample(64L * 1024 * 1024 * 1024));
    }

    /// <summary>The ids whose reader the wrapped registry replaced, sorted ordinally.</summary>
    private static List<string> Wrapped(ModelSourceRegistry original, ModelSourceRegistry wrapped)
    {
        return wrapped.Registrations
            .Where(registration => registration.Reader.GetType() != original.GetReader(registration.FormatId).GetType())
            .Select(static registration => registration.FormatId).Order(StringComparer.Ordinal).ToList();
    }

    /// <summary>The export light choice a bag carries, or null.</summary>
    private static string? Light(IReadOnlyDictionary<string, string> options)
    {
        return options.TryGetValue(ClassicExportLight.AppOption, out var value) ? value : null;
    }

    /// <summary>The app options of a read: none, or the one light choice.</summary>
    private static Dictionary<string, string>? Options(string? light)
    {
        return light is null
            ? null
            : new Dictionary<string, string>(StringComparer.Ordinal) { [ClassicExportLight.AppOption] = light };
    }

    /// <summary>The fake scene's bytes: its magic and four zero bytes.</summary>
    private static byte[] SceneBytes()
    {
        return [.. FakeSceneReader.Magic, 0, 0, 0, 0];
    }

    /// <summary>A probe candidate of the fake scene.</summary>
    private static ModelSourceCandidate Candidate()
    {
        var bytes = SceneBytes();
        return new ModelSourceCandidate(new AssetEntry(new AssetReference("memory", "level.scn"), bytes.Length), bytes,
            true);
    }

    /// <summary>One read of the fake scene through a reader, with the given choice.</summary>
    private static async Task<ModelReadResult> ReadSceneAsync(IModelSourceReader reader, string? light)
    {
        var bytes = SceneBytes();
        await using var source = new InMemoryAssetSource("light-row");
        var item = new ModelSourceItem(source, source.Add("level.scn", bytes));
        await using var cache = BethesdaModelRegistration.CreateCache();
        using var input = new MemoryStream(bytes, false);
        var context = new ModelReadContext(item, input, cache, ModelNativeDetail.Metadata, Options(light));
        return reader.Read(item, context, Token);
    }

    /// <summary>One Conversion read of an Arena map or chunk, its companions beside it in the same source.</summary>
    private static async Task<ModelReadResult> ReadArenaAsync(IModelSourceReader reader, byte[] bytes, string name,
        string? light)
    {
        await using var source = new InMemoryAssetSource("arena-light-option");
        foreach (var pair in ArenaCompanions())
        {
            source.Add(pair.Key, pair.Value);
        }

        var item = new ModelSourceItem(source, source.Add(name, bytes));
        await using var cache = BethesdaModelRegistration.CreateCache();
        using var input = new MemoryStream(bytes, false);
        var context = new ModelReadContext(item, input, cache, ModelNativeDetail.Metadata, Options(light), null,
            ModelReadPurpose.Conversion);
        return reader.Read(item, context, Token);
    }

    /// <summary>
    ///     The fixture companions with a flat (PLAIN.IMG, S:2) in the .INF and an identity NORMAL.LGT of 13 rows, as
    ///     <c>ArenaExportLightTests</c> sets them up (its LGT shifts indices; the rows' content does not matter here).
    /// </summary>
    private static Dictionary<string, byte[]> ArenaCompanions()
    {
        var companions = ArenaSceneTestData.Companions();
        companions[ArenaSceneTestData.InfName] = ArenaSceneTestData.Inf(ArenaSceneTestData.InfWithFlats("PLAIN.IMG S:2"));
        companions["PLAIN.IMG"] = ArenaSceneTestData.FlatImg(4, 6, 10);
        var lgt = new byte[13 * 256];
        for (var index = 0; index < lgt.Length; index++)
        {
            lgt[index] = (byte)(index % 256);
        }

        companions["NORMAL.LGT"] = lgt;
        return companions;
    }

    /// <summary>The interior of <c>ArenaExportLightTests</c>: walls at (2, 1) and (12, 1), the S:2 flat at (7, 2).</summary>
    private static byte[] InteriorMap()
    {
        var map = new ArenaSceneTestData.Map(16, 3);
        map.StartPoints.Add((584, 64));
        map.AddLevel().SetMap1Voxel(2, 1, 0x0202).SetMap1Voxel(12, 1, 0x0202).SetMap1Voxel(7, 2, 0x8000);
        return map.Build();
    }

    private static string Text(SceneDiagnostic diagnostic)
    {
        return diagnostic.Message.Resolve(SharedStrings.Create(CultureInfo.InvariantCulture));
    }

    private static byte[] Json(ModelDocument document)
    {
        using var output = new MemoryStream();
        ModelDocumentJsonWriter.Write(output, document, Token);
        return output.ToArray();
    }

    private string WriteScene(string name)
    {
        var path = Path.Combine(_directory, name);
        File.WriteAllBytes(path, SceneBytes());
        return path;
    }

    private async Task<(int Exit, string Text)> ConvertSceneAsync(string input, string outputFolder,
        ModelSourceRegistry readers, string? light)
    {
        var request = new SceneConvertRequest(input, Path.Combine(_directory, outputFolder), "glb");
        var text = new StringWriter();
        var error = new StringWriter();
        var exit = light is null
            ? await SceneCommand.ExecuteConvertAsync(request, text, error, Token, AmpleMemory(), readers: readers)
            : await SceneCommand.ExecuteConvertAsync(request, text, error, Token, AmpleMemory(), readers: readers,
                light: light);
        return (exit, text + Environment.NewLine + error);
    }

    private static async Task<(int Exit, string Error)> ConvertMeshAsync(string input, string light)
    {
        var error = new StringWriter();
        var exit = await MeshCommand.ExecuteConvertAsync(input, Path.GetDirectoryName(input)!, null, null, "glb", 1,
            false, new StringWriter(), error, Token, AmpleMemory(), light: light);
        return (exit, error.ToString());
    }

    /// <summary>
    ///     The fake scene reader (<see cref="FakeSceneReader" />) under a given format id, recording the app options of every
    ///     read it starts and the result of the last; its format metadata is one instance.
    /// </summary>
    private sealed class CapturingReader : IModelSourceReader, IModelSourceFormatMetadataProvider
    {
        private readonly FakeSceneReader _inner;

        public CapturingReader(string formatId)
        {
            _inner = new FakeSceneReader(formatId);
            FormatMetadata = _inner.FormatMetadata;
        }

        public string FormatId => _inner.FormatId;

        public bool SupportsInspectionWithoutPixelDecoding => true;

        public ModelSourceFormatMetadata FormatMetadata { get; }

        /// <summary>The app options of every read, in order.</summary>
        public List<IReadOnlyDictionary<string, string>> Options { get; } = [];

        /// <summary>The last read's result.</summary>
        public ModelReadResult? Last { get; private set; }

        public ModelProbeResult Probe(ModelSourceCandidate candidate)
        {
            return _inner.Probe(candidate);
        }

        public ModelReadResult Read(ModelSourceItem item, ModelReadContext context, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(context);
            Options.Add(context.AppOptions);
            Last = _inner.Read(item, context, cancellationToken);
            return Last;
        }
    }
}
