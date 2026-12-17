using System.CommandLine;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using BethesdaMultitool.CLI.Commands;
using BethesdaMultitool.CLI.Rendering.Npc;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Thumbnails;
using BethesdaMultitool.Core.Games;
using Slfx77.Multitool.Core.Media;
using Xunit;

namespace BethesdaMultitool.Tests.CLI;

/// <summary>Executes the real serial batch and PNG publication policy without allocating a native device.</summary>
public sealed class ActorThumbnailBatchTests
{
    [Theory]
    [InlineData(0, null)]
    [InlineData(4097, null)]
    [InlineData(512, 0)]
    [InlineData(512, -1)]
    public void InvalidBoundsAreRefusedBeforeOpeningAnything(int size, int? limit) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => new ActorThumbnailBatchOptions("game", "output", size, limit: limit));

    [Fact]
    public void CommandRequiresOutputAndDefaultsTo512WithoutForce()
    {
        var command = GenerateActorThumbnailsCommand.Create();
        Assert.NotEmpty(command.Parse(["game"]).Errors);
        var parsed = command.Parse(["game", "--output", "output"]);
        Assert.Empty(parsed.Errors);
        Assert.Equal(512, parsed.GetValue(Assert.IsType<Option<int>>(command.Options.Single(option => option.Name == "--size"))));
        Assert.False(parsed.GetValue(Assert.IsType<Option<bool>>(command.Options.Single(option => option.Name == "--force"))));
        var fullBody = Assert.IsType<Option<bool>>(command.Options.Single(option => option.Name == "--full-body"));
        Assert.False(parsed.GetValue(fullBody));
        Assert.True(command.Parse(["game", "--output", "output", "--full-body"]).GetValue(fullBody));
    }

    /// <summary>A whole-body tile ends in -body, so it can sit beside the portrait of the same actor.</summary>
    [Fact]
    public void WholeBodyNamesEndInBodyBesideThePortrait()
    {
        string[] sources = [Path.GetFullPath("game/FalloutNV.esm")];
        var actor = Npc(7, "same");

        var portrait = ActorThumbnailBatch.FileName(actor, sources);
        var whole = ActorThumbnailBatch.FileName(actor, sources, wholeBody: true);

        Assert.Equal(portrait[..^".png".Length] + "-body.png", whole);
    }

    /// <summary>A full-body run takes only the whole-body recipe and writes the -body file.</summary>
    [Fact]
    public async Task FullBodyRunsTakeOnlyTheWholeBodyRecipe()
    {
        using var fixture = new Fixture();
        var actor = Npc(7, "whole");
        await Assert.ThrowsAsync<ArgumentException>(() =>
            fixture.Run(new RecordingProducer((_, _) => Pixel()), [actor], fullBody: true));

        var whole = new RecordingProducer((_, _) => Pixel(), ActorThumbnailRecipe.ActorsTabWholeBodyNative(1));
        var result = await fixture.Run(whole, [actor], fullBody: true);

        Assert.Equal(1, result.Written);
        Assert.True(File.Exists(fixture.Image(actor, wholeBody: true)));
        Assert.False(File.Exists(fixture.Image(actor)));
        await Assert.ThrowsAsync<ArgumentException>(() => fixture.Run(whole, [actor]));
    }

    [Theory]
    [InlineData("--size", "0")]
    [InlineData("--size", "4097")]
    [InlineData("--limit", "0")]
    [InlineData("--size", "not-a-number")]
    [InlineData("--limit", "2147483648")]
    public void CommandRejectsInvalidBoundsDuringParsing(string option, string value) =>
        Assert.NotEmpty(GenerateActorThumbnailsCommand.Create().Parse(["game", "--output", "output", option, value]).Errors);

    [Fact]
    public async Task PortableExecutionIsExplicitlyUnsupportedWithoutCreatingOutputs()
    {
        using var fixture = new Fixture();
        Directory.CreateDirectory(fixture.Install);
        var parsed = GenerateActorThumbnailsCommand.Create().Parse([fixture.Install, "--output", fixture.Output]);
        Assert.Equal(2, await parsed.InvokeAsync(cancellationToken: TestContext.Current.CancellationToken));
        Assert.False(Directory.Exists(fixture.Output));
    }

    [Fact]
    public async Task MissingInstallFailsBeforeCreatingOutputs()
    {
        using var fixture = new Fixture();
        var parsed = GenerateActorThumbnailsCommand.Create().Parse([fixture.Install, "--output", fixture.Output]);
        Assert.Equal(1, await parsed.InvokeAsync(cancellationToken: TestContext.Current.CancellationToken));
        Assert.False(Directory.Exists(fixture.Output));
    }

    [Theory]
    [InlineData("Boone")]
    [InlineData("nPCBOONE")]
    [InlineData("0x00000021")]
    public void FilteringUsesTheActorsTabNameEditorIdAndHexIdPolicy(string filter)
    {
        var result = ActorThumbnailBatch.Select([Npc(0x21, "Boone"), Npc(0x22, "Lydia"), Creature(0x23, "Dog")], filter, 1);
        Assert.Equal(0x21u, Assert.Single(result).FormId);
    }

    [Fact]
    public void BothActorFamiliesAreSelectedAndLimitFollowsStableSorting()
    {
        var result = ActorThumbnailBatch.Select([Npc(2, "Same"), Creature(3, "First"), Npc(1, "Same")], null, 2);
        Assert.Equal(new uint[] { 3, 1 }, result.Select(actor => actor.FormId));
        Assert.True(result[0].IsCreature);
    }

    [Fact]
    public void SourceIdentityAndActorKindAvoidCollisionsWithoutTrustingLabels()
    {
        string[] first = [Path.GetFullPath("game/FalloutNV.esm")];
        string[] second = [Path.GetFullPath("other/FalloutNV.esm")];
        var actor = Npc(1, "../unsafe:name");
        var name = ActorThumbnailBatch.FileName(actor, first);
        Assert.Equal(name, Path.GetFileName(name));
        Assert.StartsWith("npc_00000001-", name);
        Assert.Equal(name, ActorThumbnailBatch.FileName(Npc(1, "renamed"), first));
        Assert.NotEqual(name, ActorThumbnailBatch.FileName(actor, second));
        Assert.NotEqual(name, ActorThumbnailBatch.FileName(Creature(1, "same"), first));
    }

    /// <summary>Filenames retain the legacy escaped JSON-array hash, including source order and platform path casing.</summary>
    [Fact]
    public void FileNamePreservesLegacyJsonIdentityBytes()
    {
        string[] sources = [Path.GetFullPath("game/é & 'source'/FalloutNV.esm"), "mods/second.esp"];
        var identity = JsonSerializer.Serialize(sources.Select(path => OperatingSystem.IsWindows()
            ? Path.GetFullPath(path).ToUpperInvariant() : Path.GetFullPath(path)).ToArray());
        var expectedHash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(identity)))[..16];

        Assert.Equal($"npc_00000007-{expectedHash}.png", ActorThumbnailBatch.FileName(Npc(7, "ignored"), sources));
        Assert.NotEqual(ActorThumbnailBatch.FileName(Npc(7, "ignored"), sources),
            ActorThumbnailBatch.FileName(Npc(7, "ignored"), sources.Reverse().ToArray()));
    }

    /// <summary>Real batch reports preserve legacy property order, default escaping and explicit null fields.</summary>
    [Fact]
    public async Task ReportPreservesLegacyJsonLinesForEscapedTextAndNulls()
    {
        using var fixture = new Fixture();
        var primary = Path.GetFullPath("game/é & 'source'/FalloutNV.esm");
        string[] sources = [primary, "mods/second.esp"];
        const string name = "A \"quoted\"\\\n<é>&";
        const string failure = "broken \"mesh\"\\\n<é>&";
        var actor = new NpcListItem(7, null, name, false, 1);
        var producer = new RecordingProducer((_, _) => throw new InvalidDataException(failure));
        var options = new ActorThumbnailBatchOptions(Path.GetDirectoryName(primary)!, fixture.Output, 1);

        var result = await ActorThumbnailBatch.RunAsync(options, BethesdaGame.FalloutNewVegas, primary,
            sources, [actor], producer, TestContext.Current.CancellationToken);

        var lines = await File.ReadAllLinesAsync(result.ReportPath, TestContext.Current.CancellationToken);
        Assert.Equal(3, lines.Length);
        var legacyOptions = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        Assert.Equal(JsonSerializer.Serialize(new
        {
            type = "batch", version = 1, game = "FalloutNewVegas", primaryPlugin = primary,
            sources, renderer = producer.Recipe.Renderer, recipeRevision = producer.Recipe.Revision,
            size = 1, filter = (string?)null, limit = (int?)null, selected = 1
        }, legacyOptions), lines[0]);
        Assert.Equal(JsonSerializer.Serialize(new
        {
            formId = "0x00000007", editorId = (string?)null, name, kind = "npc",
            file = ActorThumbnailBatch.FileName(actor, sources), status = "failed",
            reason = "InvalidDataException: " + failure, pixelOrigin = (string?)null, type = "item"
        }, legacyOptions), lines[1]);
        Assert.Equal("{\"type\":\"summary\",\"selected\":1,\"processed\":1,\"remaining\":0,\"canceled\":false,"
            + "\"stopped\":false,\"written\":0,\"skipped\":0,\"unsupported\":0,\"failed\":1,"
            + "\"persistentCacheHits\":0,\"exitCode\":1}", lines[2]);
        Assert.Equal(1, result.ExitCode);
        Assert.Empty(Directory.GetFiles(fixture.Output, "*.png"));
    }

    [Theory]
    [InlineData("Oblivion.esm")]
    [InlineData("Fallout3.esm")]
    [InlineData("FalloutNV.esm")]
    [InlineData("Skyrim.esm")]
    public void InstallSelectionDoesNotActivateEveryInstalledPlugin(string master)
    {
        var primary = Path.Combine("game", "Data", master);
        Assert.Equal(primary, ActorThumbnailInstall.SelectPrimary([primary, Path.Combine("game", "Data", "OptionalMod.esp")]));
    }

    [Fact]
    public void AmbiguousAndUnknownInstallSelectionsFailInsteadOfPickingAnArbitraryPlugin()
    {
        Assert.Throws<ArgumentException>(() => ActorThumbnailInstall.SelectPrimary(["Skyrim.esm", "FalloutNV.esm"]));
        Assert.Throws<NotSupportedException>(() => ActorThumbnailInstall.SelectPrimary(["OnlyAMod.esp"]));
    }

    [Fact]
    public async Task SerialBatchRetainsPartialSuccessAndActualPngs()
    {
        using var fixture = new Fixture();
        var firstPublishedBeforeSecond = false;
        var producer = new RecordingProducer((actor, _) =>
        {
            if (actor.FormId == 2)
            {
                firstPublishedBeforeSecond = File.Exists(fixture.Image(Npc(1, "A")));
                throw new InvalidDataException("broken actor input");
            }
            return actor.FormId == 3 ? ActorTileResult.Declined("ActorGallery_NoGeometry") : Pixel();
        });
        var result = await fixture.Run(producer, [Npc(1, "A"), Npc(2, "B"), Npc(3, "C"), Creature(4, "D")]);
        Assert.Equal(new uint[] { 1, 2, 3, 4 }, producer.Visited);
        Assert.Equal(1, producer.MaximumActive);
        Assert.True(firstPublishedBeforeSecond);
        Assert.Equal((2, 0, 1, 1, false, 1), (result.Written, result.Skipped, result.Unsupported, result.Failed, result.Canceled, result.ExitCode));
        Assert.Equal(2, Directory.GetFiles(fixture.Output, "*.png").Length);
        Assert.Equal(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }, File.ReadAllBytes(fixture.Image(Npc(1, "A")))[..8]);
        var lines = File.ReadAllLines(result.ReportPath);
        Assert.Equal(6, lines.Length);
        Assert.Contains("broken actor input", lines[2]);
        Assert.Contains("ActorGallery_NoGeometry", lines[3]);
        using var summary = JsonDocument.Parse(lines[^1]);
        Assert.Equal(4, summary.RootElement.GetProperty("processed").GetInt32());
    }

    [Fact]
    public async Task ExistingOutputIsSkippedBeforeRenderingUnlessForceIsExplicit()
    {
        using var fixture = new Fixture();
        Directory.CreateDirectory(fixture.Output);
        var actor = Npc(1, "A");
        var existing = fixture.Image(actor);
        await File.WriteAllTextAsync(existing, "existing output", TestContext.Current.CancellationToken);
        var producer = new RecordingProducer((_, _) => Pixel());
        var skipped = await fixture.Run(producer, [actor]);
        Assert.Equal(1, skipped.Skipped);
        Assert.Empty(producer.Visited);
        Assert.Equal("existing output", File.ReadAllText(existing));
        var replaced = await fixture.Run(producer, [actor], force: true);
        Assert.Equal(1, replaced.Written);
        Assert.Single(producer.Visited);
        Assert.Equal(137, File.ReadAllBytes(existing)[0]);
        Assert.NotEqual(skipped.ReportPath, replaced.ReportPath);
        Assert.True(File.Exists(skipped.ReportPath));
    }

    [Fact]
    public async Task FailedForcedRenderPreservesThePreviousPng()
    {
        using var fixture = new Fixture();
        Directory.CreateDirectory(fixture.Output);
        var actor = Npc(1, "A");
        await File.WriteAllTextAsync(fixture.Image(actor), "previous", TestContext.Current.CancellationToken);
        var result = await fixture.Run(new RecordingProducer((_, _) => throw new InvalidDataException("bad source")), [actor], force: true);
        Assert.Equal(1, result.Failed);
        Assert.Equal("previous", File.ReadAllText(fixture.Image(actor)));
    }

    [Fact]
    public async Task PersistentReuseIsReportedSeparatelyFromRenderingAndExistingOutputs()
    {
        using var fixture = new Fixture();
        Directory.CreateDirectory(fixture.Output);
        await File.WriteAllTextAsync(fixture.Image(Npc(3, "C")), "existing", TestContext.Current.CancellationToken);
        var producer = new RecordingProducer((actor, _) => actor.FormId == 1
            ? ActorTileResult.FromPersistentCache(new DecodedImage(1, 1, new byte[] { 61, 73, 89, 255 }))
            : Pixel());

        var result = await fixture.Run(producer, [Npc(1, "A"), Npc(2, "B"), Npc(3, "C")]);

        Assert.Equal((2, 1, 1, 0), (result.Written, result.PersistentCacheHits, result.Skipped, result.ExitCode));
        Assert.Equal(new uint[] { 1, 2 }, producer.Visited);
        var lines = await File.ReadAllLinesAsync(result.ReportPath, TestContext.Current.CancellationToken);
        using var cached = JsonDocument.Parse(lines[1]);
        using var rendered = JsonDocument.Parse(lines[2]);
        using var skipped = JsonDocument.Parse(lines[3]);
        using var summary = JsonDocument.Parse(lines[^1]);
        Assert.Equal("written", cached.RootElement.GetProperty("status").GetString());
        Assert.Equal("persistent-cache", cached.RootElement.GetProperty("pixelOrigin").GetString());
        Assert.Equal("rendered", rendered.RootElement.GetProperty("pixelOrigin").GetString());
        Assert.Equal("skipped-existing", skipped.RootElement.GetProperty("status").GetString());
        Assert.Equal(JsonValueKind.Null, skipped.RootElement.GetProperty("pixelOrigin").ValueKind);
        Assert.Equal(1, summary.RootElement.GetProperty("persistentCacheHits").GetInt32());
        Assert.NotEqual(await File.ReadAllBytesAsync(fixture.Image(Npc(1, "A")), TestContext.Current.CancellationToken),
            await File.ReadAllBytesAsync(fixture.Image(Npc(2, "B")), TestContext.Current.CancellationToken));
        Assert.Equal("existing", await File.ReadAllTextAsync(fixture.Image(Npc(3, "C")), TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task ForceOverwritesOutputWithVerifiedCachedPixels()
    {
        using var fixture = new Fixture();
        Directory.CreateDirectory(fixture.Output);
        var actor = Npc(1, "A");
        await File.WriteAllTextAsync(fixture.Image(actor), "existing", TestContext.Current.CancellationToken);
        var producer = new RecordingProducer((_, _) => ActorTileResult.FromPersistentCache(
            new DecodedImage(1, 1, new byte[] { 61, 73, 89, 255 })));

        var result = await fixture.Run(producer, [actor], force: true);

        Assert.Equal((1, 1, 0, 0), (result.Written, result.PersistentCacheHits, result.Skipped, result.ExitCode));
        Assert.Single(producer.Visited);
        Assert.Equal(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 },
            (await File.ReadAllBytesAsync(fixture.Image(actor), TestContext.Current.CancellationToken))[..8]);
    }

    [Fact]
    public async Task FailedPublicationDoesNotCountCachedPixelsAsWritten()
    {
        using var fixture = new Fixture();
        var actor = Npc(1, "A");
        Directory.CreateDirectory(fixture.Image(actor));
        var producer = new RecordingProducer((_, _) => ActorTileResult.FromPersistentCache(
            new DecodedImage(1, 1, new byte[] { 61, 73, 89, 255 })));

        var result = await fixture.Run(producer, [actor]);

        Assert.Equal((0, 0, 1, 1), (result.Written, result.PersistentCacheHits, result.Failed, result.ExitCode));
        using var failed = JsonDocument.Parse(
            (await File.ReadAllLinesAsync(result.ReportPath, TestContext.Current.CancellationToken))[1]);
        Assert.Equal("failed", failed.RootElement.GetProperty("status").GetString());
        Assert.Equal(JsonValueKind.Null, failed.RootElement.GetProperty("pixelOrigin").ValueKind);
    }

    [Fact]
    public async Task CancellationDoesNotPublishTheCanceledActorAndReportsEarlierSuccess()
    {
        using var fixture = new Fixture();
        using var stop = new CancellationTokenSource();
        var producer = new RecordingProducer((actor, token) =>
        {
            if (actor.FormId == 2)
            {
                stop.Cancel();
                token.ThrowIfCancellationRequested();
            }
            return Pixel();
        });
        var result = await fixture.Run(producer, [Npc(1, "A"), Npc(2, "B"), Npc(3, "C")], token: stop.Token);
        Assert.Equal(130, result.ExitCode);
        Assert.Equal(1, result.Written);
        Assert.Equal(new uint[] { 1, 2 }, producer.Visited);
        Assert.Single(Directory.GetFiles(fixture.Output, "*.png"));
        using var summary = JsonDocument.Parse(File.ReadAllLines(result.ReportPath)[^1]);
        Assert.True(summary.RootElement.GetProperty("canceled").GetBoolean());
        Assert.Equal(1, summary.RootElement.GetProperty("remaining").GetInt32());
    }

    [Fact]
    public async Task PreCanceledBatchDoesNotCreateOutput()
    {
        using var fixture = new Fixture();
        using var stop = new CancellationTokenSource();
        stop.Cancel();
        var producer = new RecordingProducer((_, _) => Pixel());
        var error = await Assert.ThrowsAsync<OperationCanceledException>(() => fixture.Run(producer, [Npc(1, "A")], token: stop.Token));
        Assert.Equal(stop.Token, error.CancellationToken);
        Assert.False(Directory.Exists(fixture.Output));
        Assert.Empty(producer.Visited);
    }

    [Fact]
    public async Task UnsupportedCreatureIsReportedWithoutInvokingTheRenderer()
    {
        using var fixture = new Fixture();
        var producer = new RecordingProducer((_, _) => Pixel());
        var result = await fixture.Run(producer, [Creature(1, "A")], game: BethesdaGame.Fallout4);
        Assert.Equal(1, result.Unsupported);
        Assert.Equal(2, result.ExitCode);
        Assert.Empty(producer.Visited);
        Assert.Empty(Directory.GetFiles(fixture.Output, "*.png"));
        using var item = JsonDocument.Parse(File.ReadAllLines(result.ReportPath)[1]);
        Assert.Equal("unsupported", item.RootElement.GetProperty("status").GetString());
        Assert.Contains(nameof(BethesdaGame.Fallout4), item.RootElement.GetProperty("reason").GetString(),
            StringComparison.Ordinal);
    }

    [Fact]
    public async Task DuplicateActorIdentityFailsBeforePublication()
    {
        using var fixture = new Fixture();
        var producer = new RecordingProducer((_, _) => Pixel());
        await Assert.ThrowsAsync<InvalidDataException>(() => fixture.Run(producer, [Npc(1, "A"), Npc(1, "B")]));
        Assert.Empty(producer.Visited);
        Assert.False(Directory.Exists(fixture.Output));
    }

    [Fact]
    public async Task BatchLimitIsAppliedBeforeAnyRendering()
    {
        using var fixture = new Fixture();
        var producer = new RecordingProducer((_, _) => Pixel());
        var result = await fixture.Run(producer, [Npc(2, "B"), Npc(1, "A")], limit: 1);
        Assert.Equal(1, result.Written);
        Assert.Equal(1u, Assert.Single(producer.Visited));
    }

    [Fact]
    public async Task UnretiredProducerStopsBeforeTheNextActorAndReportsRemainingWork()
    {
        using var fixture = new Fixture();
        var reusable = true;
        var producer = new RecordingProducer((_, _) =>
        {
            reusable = false;
            throw new AggregateException("native retirement failed", new IOException("retirement sentinel"));
        });
        var result = await fixture.Run(producer, [Npc(1, "A"), Npc(2, "B")], canContinue: () => reusable);
        Assert.Single(producer.Visited);
        Assert.Equal(1, result.Failed);
        Assert.Equal(1, result.ExitCode);
        using var summary = JsonDocument.Parse(File.ReadAllLines(result.ReportPath)[^1]);
        Assert.True(summary.RootElement.GetProperty("stopped").GetBoolean());
        Assert.Equal(1, summary.RootElement.GetProperty("remaining").GetInt32());
    }

    private static NpcListItem Npc(uint id, string name) => new(id, "Npc" + name, name, false, 1);
    private static NpcListItem Creature(uint id, string name) => new(id, "Creature" + name, name, "creature.nif", "Creature");
    private static ActorTileResult Pixel() => ActorTileResult.Drawn(new DecodedImage(1, 1, new byte[] { 21, 35, 49, 255 }));

    private sealed class RecordingProducer(Func<NpcListItem, CancellationToken, ActorTileResult> render,
        ActorThumbnailRecipe? recipe = null) : IActorTileProducer
    {
        private int _active;
        internal List<uint> Visited { get; } = [];
        internal int MaximumActive { get; private set; }
        public ActorThumbnailRecipe Recipe => recipe ?? ActorThumbnailRecipe.ActorsTabFullNative(1, 1);
        public ActorTileResult Render(NpcListItem actor, CancellationToken cancellationToken)
        {
            MaximumActive = Math.Max(MaximumActive, Interlocked.Increment(ref _active));
            try { Visited.Add(actor.FormId); return render(actor, cancellationToken); }
            finally { Interlocked.Decrement(ref _active); }
        }
    }

    private sealed class Fixture : IDisposable
    {
        private readonly string _root = Path.Combine(Path.GetTempPath(), "actor-thumbnail-batch-" + Guid.NewGuid().ToString("N"));
        internal string Install => Path.Combine(_root, "game");
        internal string Output => Path.Combine(_root, "output");
        private string Primary => Path.Combine(Install, "FalloutNV.esm");
        internal string Image(NpcListItem actor, bool wholeBody = false) =>
            Path.Combine(Output, ActorThumbnailBatch.FileName(actor, [Primary], wholeBody: wholeBody));
        internal Task<ActorThumbnailBatchResult> Run(IActorTileProducer producer, IEnumerable<NpcListItem> actors,
            bool force = false, int? limit = null, BethesdaGame game = BethesdaGame.FalloutNewVegas, CancellationToken? token = null,
            Func<bool>? canContinue = null, bool fullBody = false) =>
            ActorThumbnailBatch.RunAsync(new ActorThumbnailBatchOptions(Path.GetDirectoryName(Primary)!, Output, 1,
                limit: limit, force: force, fullBody: fullBody), game, Primary, [Primary], actors, producer,
                token ?? TestContext.Current.CancellationToken, canContinue);
        public void Dispose() { if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true); }
    }
}
