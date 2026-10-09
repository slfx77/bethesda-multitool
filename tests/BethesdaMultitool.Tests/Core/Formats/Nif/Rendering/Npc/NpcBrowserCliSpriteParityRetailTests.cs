using System.CommandLine;
using System.Globalization;
using System.Security.Cryptography;
using BethesdaMultitool.CLI.Commands.Render;
using BethesdaMultitool.Core.Assets;
using BethesdaMultitool.Core.Formats.Esm.Analysis.Geometry;
using BethesdaMultitool.Core.Formats.Esm.Records;
using BethesdaMultitool.Core.Formats.Esm.Runtime;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Rasterization;
using BethesdaMultitool.Core.Formats.Png;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Npc;

/// <summary>
///     Route parity for actor sprites (plan slice A5, opt-in with <c>RUN_BUCKET_B=1</c>): the Actors tab's route and
///     the command line's <c>render npc --cpu</c> must produce byte-identical RGBA for the same actor and the same
///     options, on the installed New Vegas, Fallout 3 and Oblivion masters.
///     <para>
///         Actors-tab route, built the way <c>SingleFileTab.NpcBrowser</c> builds it for an opened plugin with no
///         load-order selection and no configured data directory: <see cref="AssetSourceDiscovery" /> over the master
///         with loose files mounted, then <see cref="NpcBrowserService.TryCreateFromAnalyzedEsm" /> over the analysis
///         session's memory mapping and record descriptors (here the shared <see cref="RealAssetEsmCache" /> result,
///         the same semantic parse the tab adopts), then <see cref="NpcBrowserService.RenderSprite" />, the call the
///         thumbnail gallery will make. Command-line route: <c>render npc</c> parsed and invoked in process through
///         <see cref="RenderNpcCommand.Create" />, which runs <c>NpcRenderPipeline.Run</c> with its own whole-file
///         master read and appearance scan, its own mesh archive set and texture sources, and the CPU rasterizer;
///         the PNG it writes is decoded back to RGBA.
///     </para>
///     <para>
///         Equal options, as each route spells them. Archives: the tab's discovered lists in the tab's order (first
///         archive wins in both), the first mesh archive positional, the rest <c>--extra-meshes-archive</c>, every
///         texture source <c>--textures-archive</c>. Actor: <c>--npc 0xFORMID</c>. Composition:
///         <c>--head-only</c> when the recipe is head only; Armor and Weapon on (no <c>--no-equip</c>, no
///         <c>--no-weapon</c>); <c>--size</c> equal to the sprite size. Camera: azimuth 90 and elevation 0, the
///         tab's "Front (single view)" and the command line's single view without <c>--elevation</c>. Rasterizer:
///         <c>--cpu</c>, because <c>render npc</c> otherwise picks D3D12 whenever a device exists. Nothing else:
///         the command line has no option for the tab's preview level or inventory generation, so the tab passes
///         null for both. The tab also mounts the Data directory's loose files ahead of every archive and the command
///         line cannot mount loose meshes at all; parity is therefore defined only when the tab read nothing loose,
///         which each case checks (loose mesh files, and every selected read's source) and skips on otherwise.
///     </para>
///     <para>
///         Controls, so that equality cannot be vacuous: a second render of the first actor on the same service
///         must reproduce the first (determinism after other actors warmed the caches); a PNG encode and decode of
///         each tab sprite must reproduce it (the codec the command line writes through cannot be the source of a
///         difference); every tab sprite must be textured, visible and lit (at least
///         <see cref="MinimumDistinctVisibleColors" /> distinct visible colors); the same actor through
///         <c>render npc --no-egm</c> must DIFFER from the tab sprite (the EGM production switch's positive control,
///         <c>TestOutput/egm-production-switch-20261008</c>, where 44 of 44 files differed); and on New Vegas every
///         pair of the four actors must differ.
///     </para>
///     <para>
///         Fixture identities (FormID, EditorID, sex, race, FaceGen arrays, the inventory slots that could hide a
///         face, archive content flags, loose files) were MEASURED on 2026-10-09 with read-only Python over the
///         installed masters and archives; <c>TestOutput/actor-parity-gate-20261009/NOTES.md</c> records the method
///         and the values. The FNV four are the actors of the EGM switch and of the A1 sprite capture.
///     </para>
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", BucketBTestGuard.Category)]
public sealed class NpcBrowserCliSpriteParityRetailTests
{
    /// <summary>Head-only sprite edge: the proposed tile recipe (OD-3, head only at the Actors-tab camera).</summary>
    private const int HeadSpriteSize = 256;

    /// <summary>Full-body sprite edge: the Actors tab's default size, the recipe the A1 capture used.</summary>
    private const int BodySpriteSize = 512;

    /// <summary>The tab's "Front (single view)" azimuth, and the command line's fixed single-view azimuth.</summary>
    private const float FrontAzimuth = 90f;

    /// <summary>The tab's elevation slider default, and the command line's single-view elevation without <c>--elevation</c>.</summary>
    private const float FrontElevation = 0f;

    /// <summary>A sprite with fewer distinct visible colors is not a lit, textured actor; equality of such frames proves little.</summary>
    private const int MinimumDistinctVisibleColors = 64;

    /// <summary>How many loose mesh files a skip message names.</summary>
    private const int LooseFileReportLimit = 5;

    /// <summary>New Vegas: the four actors of the EGM production switch and of the A1 Actors-tab capture.</summary>
    private static readonly ParityActor[] NewVegasActors =
    [
        new(0x00092BD2u, "CraigBoone"),
        new(0x00104E84u, "GSSunnySmiles"),
        new(0x00104C7Fu, "GSEasyPete"),
        new(0x000E60EFu, "RaulTejada")
    ];

    /// <summary>Fallout 3: the actor pinned by <c>Fallout3NpcCompositionRetailTests</c> (A2).</summary>
    private static readonly ParityActor[] Fallout3Actors = [new(0x00000A60u, "LucasSimms")];

    /// <summary>Oblivion: Mazoga the Orc, female Orc, every FaceGen coefficient non-zero, no head or hair slot item.</summary>
    private static readonly ParityActor[] OblivionActors = [new(0x00085969u, "MazogatheOrc")];

    /// <summary>
    ///     New Vegas, four actors (Caucasian, Hispanic female, aged, Ghoul), in both recipes: the two routes agree
    ///     pixel for pixel, dropping the EGM morphs changes every one of them, and no two actors render alike.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task FalloutNewVegas_FourActors_ActorsTabAndRenderNpcCpu_RenderIdenticalRgba(bool headOnly)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var master = RealAssetPaths.Masters.FalloutNv();
        Assert.SkipWhen(master is null, RealAssetPaths.SkipMessage("Installed FalloutNV.esm"));

        var recipe = Recipe.For(headOnly);
        var sprites = await AssertRouteParityAsync(
            master,
            NewVegasActors,
            recipe,
            TestContext.Current.CancellationToken);

        // Second must-differ control: different actors through the same route and options. A route that ignored
        // the actor, or drew one blank frame for everybody, would make every pair equal.
        for (var first = 0; first < sprites.Length; first++)
        {
            for (var second = first + 1; second < sprites.Length; second++)
            {
                RgbaImageAssert.Differ(
                    sprites[first],
                    sprites[second],
                    $"{NewVegasActors[first].Label} against {NewVegasActors[second].Label}, {recipe.Name}, " +
                    "both through the Actors-tab route");
            }
        }
    }

    /// <summary>Fallout 3, LucasSimms (hat and duster on), in both recipes.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Fallout3_LucasSimms_ActorsTabAndRenderNpcCpu_RenderIdenticalRgba(bool headOnly)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var master = RealAssetPaths.Masters.Fallout3();
        Assert.SkipWhen(master is null, RealAssetPaths.SkipMessage("Installed Fallout3.esm"));

        var sprites = await AssertRouteParityAsync(
            master,
            Fallout3Actors,
            Recipe.For(headOnly),
            TestContext.Current.CancellationToken);

        Assert.Single(sprites);
    }

    /// <summary>Oblivion, MazogatheOrc, in both recipes: the 20-byte-header game through both routes.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Oblivion_MazogatheOrc_ActorsTabAndRenderNpcCpu_RenderIdenticalRgba(bool headOnly)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var master = RealAssetPaths.Masters.Oblivion();
        Assert.SkipWhen(master is null, RealAssetPaths.SkipMessage("Installed Oblivion.esm"));

        var sprites = await AssertRouteParityAsync(
            master,
            OblivionActors,
            Recipe.For(headOnly),
            TestContext.Current.CancellationToken);

        Assert.Single(sprites);
    }

    /// <summary>
    ///     Renders <paramref name="actors" /> through both routes with equal options and asserts, in order: the
    ///     tab read nothing the command line could not (else skip), the tab route is deterministic, and per actor
    ///     the visible-content check, the PNG instrument control, the parity itself and the no-EGM control.
    ///     Returns the tab sprites for the caller's cross-actor control.
    /// </summary>
    private static async Task<SpriteResult[]> AssertRouteParityAsync(
        string master,
        ParityActor[] actors,
        Recipe recipe,
        CancellationToken cancellationToken)
    {
        // The tab's discovery (SingleFileTab.NpcBrowser): content-flag archives beside the master, and the Data
        // directory mounted as loose files ahead of them.
        var discovery = AssetSourceDiscovery.Discover(
            master,
            includeLooseFiles: true,
            cancellationToken: cancellationToken);
        Assert.SkipWhen(
            discovery.MeshesBsaPaths.Length == 0 || discovery.TexturesBsaPaths.Length == 0,
            RealAssetPaths.SkipMessage($"The meshes and textures archives beside {Path.GetFileName(master)}"));
        var looseMeshes = FindLooseMeshFiles(discovery);
        Assert.SkipWhen(
            looseMeshes.Count > 0,
            $"Loose mesh files sit under the Data directory ({string.Join(", ", looseMeshes)}). The Actors tab " +
            "mounts them ahead of every archive (its head-shape proof reads resolve them too, with no read receipt) " +
            "and render npc cannot mount loose meshes, so the two routes cannot be given equal inputs here.");

        var loaded = await RealAssetEsmCache.LoadAsync(master, cancellationToken);
        var accessor = loaded.Accessor
                       ?? throw new InvalidOperationException("Retail ESM memory mapping is missing.");
        var scan = Assert.IsType<EsmRecordScanResult>(loaded.RawResult.EsmRecords);
        using var service = NpcBrowserService.TryCreateFromAnalyzedEsm(
            new MmfMemoryAccessor(accessor),
            loaded.RawResult.FileSize,
            scan,
            scan.BigEndianRecords > 0,
            master,
            discovery,
            cancellationToken: cancellationToken);
        Assert.NotNull(service);
        AssertActorIdentities(service, actors);

        using var scratch = new ScratchDirectory();

        // The command line runs first on purpose: NpcRenderPipeline writes the process-wide NifSpriteRenderer
        // switches from its own options (all off here) and never restores them, while RenderSprite only reads them,
        // so rendering the tab sprites afterwards puts both routes on the same switches.
        var cliRun = await RenderThroughCliAsync(
            master,
            discovery,
            actors,
            recipe,
            noEgm: false,
            Path.Combine(scratch.FullPath, "render-npc"),
            cancellationToken);
        var noEgmRun = await RenderThroughCliAsync(
            master,
            discovery,
            actors,
            recipe,
            noEgm: true,
            Path.Combine(scratch.FullPath, "render-npc-no-egm"),
            cancellationToken);

        var sprites = new SpriteResult[actors.Length];
        for (var index = 0; index < actors.Length; index++)
        {
            sprites[index] = RenderThroughActorsTab(service, actors[index], recipe, cancellationToken);
        }

        var repeat = RenderThroughActorsTab(service, actors[0], recipe, cancellationToken);

        AssertTabReadOnlyTheArchivesTheCliWasGiven(service, discovery);

        // Determinism first: a route whose second render of an actor differs from its first cannot be compared.
        RgbaImageAssert.Equal(
            sprites[0],
            repeat,
            $"{actors[0].Label}, {recipe.Name}: a second Actors-tab render after {actors.Length} render(s) on the " +
            "same service (determinism control)");

        for (var index = 0; index < actors.Length; index++)
        {
            await AssertActorParityAsync(
                actors[index],
                $"{actors[index].Label}, {recipe.Name}",
                sprites[index],
                cliRun,
                noEgmRun,
                cancellationToken);
        }

        return sprites;
    }

    /// <summary>Visible content, the PNG instrument control, the route parity and the no-EGM control for one actor.</summary>
    private static async Task AssertActorParityAsync(
        ParityActor actor,
        string label,
        SpriteResult sprite,
        CliRun cli,
        CliRun noEgm,
        CancellationToken cancellationToken)
    {
        var (visible, colors) = AssertVisibleContent(sprite, label);

        // Instrument control: the command line's output is a PNG, so it is compared after a decode. An encode and
        // decode of the tab's own sprite must give back every sample, or a difference could be the codec's.
        var encoded = PngWriter.EncodeRgba(sprite.Pixels, sprite.Width, sprite.Height);
        var roundTrip = PngImageDecoder.Decode(encoded);
        RgbaImageAssert.Equal(
            sprite.Width,
            sprite.Height,
            sprite.Pixels,
            roundTrip.Width,
            roundTrip.Height,
            roundTrip.Pixels,
            $"{label}: the Actors-tab sprite after a PNG encode and decode (instrument control)");

        // The gate: exact equality, no tolerance, on the CPU path (OD-7).
        var cliPng = await ReadCliPngAsync(cli, actor, cancellationToken);
        var cliSprite = PngImageDecoder.Decode(cliPng);
        RgbaImageAssert.Equal(
            sprite.Width,
            sprite.Height,
            sprite.Pixels,
            cliSprite.Width,
            cliSprite.Height,
            cliSprite.Pixels,
            $"{label}: Actors-tab RenderSprite (expected) against {cli.Summary} (actual)");

        // Must-differ control: the same command line with only --no-egm added must not reproduce the tab sprite.
        var noEgmPng = await ReadCliPngAsync(noEgm, actor, cancellationToken);
        var noEgmSprite = PngImageDecoder.Decode(noEgmPng);
        RgbaImageAssert.Differ(
            sprite.Width,
            sprite.Height,
            sprite.Pixels,
            noEgmSprite.Width,
            noEgmSprite.Height,
            noEgmSprite.Pixels,
            $"{label}: Actors-tab sprite against {noEgm.Summary} (must differ: the EGM head morphs are dropped)");

        var noEgmDifference = noEgmSprite.Width == sprite.Width && noEgmSprite.Height == sprite.Height
            ? RgbaImageAssert.Compare(sprite.Width, sprite.Height, sprite.Pixels, noEgmSprite.Pixels)
                .DifferingPixels.ToString(CultureInfo.InvariantCulture)
            : "a different size, so all";
        TestContext.Current.TestOutputHelper?.WriteLine(string.Create(
            CultureInfo.InvariantCulture,
            $"{label}: {sprite.Width}x{sprite.Height}, {visible} visible pixels, {colors} colors; " +
            $"RGBA sha256 {Sha256(sprite.Pixels)}; PNG sha256 {Sha256(encoded)} (tab, PngWriter.EncodeRgba) " +
            $"and {Sha256(cliPng)} (render npc); without EGM {noEgmDifference} pixels differ"));
    }

    /// <summary>Composes and rasterizes one actor exactly as the Actors tab's thumbnail call will.</summary>
    private static SpriteResult RenderThroughActorsTab(
        NpcBrowserService service,
        ParityActor actor,
        Recipe recipe,
        CancellationToken cancellationToken)
    {
        // Beyond the recipe, the tab's defaults: Armor and Weapon on, the front view, no preview level and no
        // inventory generation (the command line has no option for either of the last two).
        var sprite = service.RenderSprite(
            actor.FormId,
            recipe.HeadOnly,
            noEquip: false,
            noWeapon: false,
            recipe.SpriteSize,
            FrontAzimuth,
            FrontElevation,
            previewPlayerLevel: null,
            generation: null,
            cancellationToken);
        Assert.NotNull(sprite);
        return sprite;
    }

    /// <summary>
    ///     Runs <c>render npc</c> in process, exactly as the command line would parse it under its <c>render</c>
    ///     group, for every actor at once (the way a batch of head sprites is rendered), into
    ///     <paramref name="outputDirectory" />. The full command line goes to the test output; the result keeps the
    ///     directory and a short form for assertion messages.
    /// </summary>
    private static async Task<CliRun> RenderThroughCliAsync(
        string master,
        BsaDiscoveryResult discovery,
        ParityActor[] actors,
        Recipe recipe,
        bool noEgm,
        string outputDirectory,
        CancellationToken cancellationToken)
    {
        // Without these lists render npc would read only the archive it is handed for meshes and *Texture*.bsa BY
        // NAME beside it for textures (NpcTextureHelpers.ResolveTexturesBsaPaths), not the tab's content-flag set.
        var arguments = new List<string> { "render", "npc", discovery.MeshesBsaPaths[0] };
        for (var index = 1; index < discovery.MeshesBsaPaths.Length; index++)
        {
            arguments.Add("--extra-meshes-archive");
            arguments.Add(discovery.MeshesBsaPaths[index]);
        }

        foreach (var textures in discovery.TexturesBsaPaths)
        {
            arguments.Add("--textures-archive");
            arguments.Add(textures);
        }

        arguments.Add("--esm");
        arguments.Add(master);
        foreach (var actor in actors)
        {
            arguments.Add("--npc");
            arguments.Add(actor.FormIdText);
        }

        var switches = new List<string> { "--cpu", "--size", recipe.SpriteSize.ToString(CultureInfo.InvariantCulture) };
        if (recipe.HeadOnly)
        {
            switches.Add("--head-only");
        }

        if (noEgm)
        {
            switches.Add("--no-egm");
        }

        arguments.AddRange(switches);
        arguments.Add("-o");
        arguments.Add(outputDirectory);

        var render = new Command("render");
        render.Subcommands.Add(RenderNpcCommand.Create());
        var root = new RootCommand("BMT command line, render npc only");
        root.Subcommands.Add(render);

        var commandLine = string.Join(' ', arguments.Select(QuoteArgument));
        var summary = string.Create(
            CultureInfo.InvariantCulture,
            $"`render npc {string.Join(' ', switches)}` over {discovery.MeshesBsaPaths.Length} mesh and " +
            $"{discovery.TexturesBsaPaths.Length} texture archive(s)");
        TestContext.Current.TestOutputHelper?.WriteLine(commandLine);

        var parsed = root.Parse(arguments.ToArray());
        Assert.Empty(parsed.Errors);
        var exitCode = await parsed.InvokeAsync(
            new InvocationConfiguration
            {
                Output = TextWriter.Null,
                Error = TextWriter.Null,
                EnableDefaultExceptionHandler = false
            },
            cancellationToken);
        Assert.Equal(0, exitCode);
        return new CliRun(outputDirectory, summary);
    }

    /// <summary>
    ///     Reads the sprite <c>render npc</c> wrote for <paramref name="actor" />. A single view is named by
    ///     <c>NpcTextureHelpers.BuildNpcRenderName</c>, which is the EditorID for a plain actor.
    /// </summary>
    private static async Task<byte[]> ReadCliPngAsync(CliRun run, ParityActor actor, CancellationToken cancellationToken)
    {
        var path = Path.Combine(run.OutputDirectory, actor.EditorId + ".png");
        if (!File.Exists(path))
        {
            var present = Directory.Exists(run.OutputDirectory)
                ? string.Join(", ", Directory.GetFiles(run.OutputDirectory).Select(Path.GetFileName))
                : "no output directory";
            Assert.Fail(
                $"{run.Summary} wrote no {actor.EditorId}.png for {actor.FormIdText} (present: {present}); " +
                "the full command line is in the test output and the command's own FAIL line is on the console.");
        }

        var png = await File.ReadAllBytesAsync(path, cancellationToken);
        Assert.True(PngImageDecoder.HasPngSignature(png), $"{path} is not a PNG.");
        return png;
    }

    /// <summary>Each pinned FormID must name the pinned EditorID in this master, so the gate says what it rendered.</summary>
    private static void AssertActorIdentities(NpcBrowserService service, ParityActor[] actors)
    {
        var listed = service.GetNpcList();
        foreach (var actor in actors)
        {
            var item = Assert.Single(listed, candidate => candidate.FormId == actor.FormId);
            Assert.Equal(actor.EditorId, item.EditorId);
        }
    }

    /// <summary>
    ///     The equal-inputs precondition, from the tab's own read receipts: every asset it selected came from an
    ///     archive the command line was also given (a loose file would make parity undefined, so the case skips).
    ///     The check must be able to fail, so it must also have seen selected mesh and texture reads at all.
    /// </summary>
    private static void AssertTabReadOnlyTheArchivesTheCliWasGiven(NpcBrowserService service, BsaDiscoveryResult discovery)
    {
        var archives = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var path in discovery.MeshesBsaPaths)
        {
            archives.Add(Path.GetFullPath(path));
        }

        foreach (var path in discovery.TexturesBsaPaths)
        {
            archives.Add(Path.GetFullPath(path));
        }

        var outside = new List<string>();
        var meshReads = 0;
        var textureReads = 0;
        foreach (var receipt in service.AssetReceipts)
        {
            if (receipt.Selected is not { } selected)
            {
                continue;
            }

            if (!archives.Contains(Path.GetFullPath(selected.SourcePath)))
            {
                outside.Add(receipt.RequestedPath + " from " + selected.SourcePath);
            }
            else if (receipt.RequestedPath.EndsWith(".nif", StringComparison.OrdinalIgnoreCase))
            {
                meshReads++;
            }
            else if (receipt.RequestedPath.EndsWith(".dds", StringComparison.OrdinalIgnoreCase))
            {
                textureReads++;
            }
        }

        Assert.SkipWhen(
            outside.Count > 0,
            $"The Actors-tab route read {outside.Count} asset(s) from outside the archives render npc was given " +
            $"(first: {string.Join("; ", outside.Take(LooseFileReportLimit))}); parity is undefined on this install.");
        Assert.True(
            meshReads > 0 && textureReads > 0,
            $"The tab's read receipts show {meshReads} selected .nif and {textureReads} selected .dds read(s); the " +
            "equal-inputs check cannot see what it is meant to check.");
    }

    /// <summary>Loose files under a loose mount's <c>meshes</c> folder, at most <see cref="LooseFileReportLimit" />.</summary>
    private static List<string> FindLooseMeshFiles(BsaDiscoveryResult discovery)
    {
        var plan = discovery.MeshPlan;
        Assert.NotNull(plan);
        var found = new List<string>();
        foreach (var mount in plan.Mounts)
        {
            var meshes = Path.Combine(mount.Path, "meshes");
            if (mount.Kind != AssetMountKind.LooseDirectory || !Directory.Exists(meshes))
            {
                continue;
            }

            found.AddRange(Directory.EnumerateFiles(meshes, "*", SearchOption.AllDirectories)
                .Take(LooseFileReportLimit - found.Count));
            if (found.Count >= LooseFileReportLimit)
            {
                break;
            }
        }

        return found;
    }

    /// <summary>Asserts the sprite is a visible, textured, lit frame; returns its visible-pixel and color counts.</summary>
    private static (int Visible, int Colors) AssertVisibleContent(SpriteResult sprite, string label)
    {
        Assert.Equal(sprite.Width * sprite.Height * 4, sprite.Pixels.Length);
        Assert.True(sprite.HasTexture, $"{label}: no submesh of the Actors-tab sprite was texture-mapped.");
        var visible = 0;
        var colors = new HashSet<int>();
        var pixels = sprite.Pixels;
        for (var offset = 0; offset < pixels.Length; offset += 4)
        {
            if (pixels[offset + 3] == 0)
            {
                continue;
            }

            visible++;
            colors.Add(BitConverter.ToInt32(pixels, offset));
        }

        Assert.True(visible > 0, $"{label}: the Actors-tab sprite has no visible pixel.");
        Assert.True(
            colors.Count >= MinimumDistinctVisibleColors,
            $"{label}: the Actors-tab sprite has {colors.Count} distinct visible colors, fewer than " +
            $"{MinimumDistinctVisibleColors}.");
        return (visible, colors.Count);
    }

    private static string QuoteArgument(string argument)
    {
        return argument.Contains(' ', StringComparison.Ordinal) ? "\"" + argument + "\"" : argument;
    }

    private static string Sha256(byte[] data)
    {
        return Convert.ToHexStringLower(SHA256.HashData(data));
    }

    /// <summary>A pinned actor: its FormID in the master and the EditorID that FormID was measured to carry.</summary>
    private sealed record ParityActor(uint FormId, string EditorId)
    {
        public string FormIdText => string.Create(CultureInfo.InvariantCulture, $"0x{FormId:X8}");

        public string Label => string.Create(CultureInfo.InvariantCulture, $"{EditorId} 0x{FormId:X8}");
    }

    /// <summary>One composition recipe, spelled once for both routes.</summary>
    private sealed record Recipe(bool HeadOnly, int SpriteSize)
    {
        public string Name => HeadOnly
            ? string.Create(CultureInfo.InvariantCulture, $"head only at {SpriteSize} px")
            : string.Create(CultureInfo.InvariantCulture, $"full body at {SpriteSize} px");

        public static Recipe For(bool headOnly)
        {
            return headOnly ? new Recipe(true, HeadSpriteSize) : new Recipe(false, BodySpriteSize);
        }
    }

    /// <summary>One <c>render npc</c> invocation: where it wrote, and a short form of its command line for messages.</summary>
    private sealed record CliRun(string OutputDirectory, string Summary);

    /// <summary>A unique directory under the temp path for the command line's sprites, deleted afterwards.</summary>
    private sealed class ScratchDirectory : IDisposable
    {
        public string FullPath { get; } = Path.Combine(
            Path.GetTempPath(),
            "bmt-actor-sprite-parity-" + Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture));

        public void Dispose()
        {
            if (Directory.Exists(FullPath))
            {
                Directory.Delete(FullPath, true);
            }
        }
    }
}
