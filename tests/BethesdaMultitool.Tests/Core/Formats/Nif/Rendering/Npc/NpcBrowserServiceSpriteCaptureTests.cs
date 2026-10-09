using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using BethesdaMultitool.CLI.Rendering.Npc;
using BethesdaMultitool.Core.Assets;
using BethesdaMultitool.Core.Formats.Esm.Analysis.FileAnalysis;
using BethesdaMultitool.Core.Formats.Esm.Analysis.Geometry;
using BethesdaMultitool.Core.Formats.Esm.Plugin.AssetPacking;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Composition;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Rasterization;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Npc;

/// <summary>
///     Captures the Actors tab's software sprites for four retail actors so the bytes the GUI route produces can
///     be compared across a change to <see cref="NpcBrowserService" />. The route is the one
///     <c>NpcBrowserWorkflowService.RenderPngViewsAsync</c> takes: <see cref="NpcBrowserService.RenderPng" /> at
///     the tab's defaults (Full Body, Armor and Weapon on; "Front (single view)", which is azimuth 90 at the
///     elevation slider's 0; 512 px), over the installed master and the archives <see cref="BsaDiscovery" />
///     finds beside it.
///     <para>
///         Opt-in twice: <c>RUN_BUCKET_B=1</c> for the retail assets and <c>BMT_ACTOR_SPRITE_CAPTURE_DIR</c> for
///         the output directory. Run it before and after a change, then compare the two <c>sprites.sha256</c>
///         manifests: identical manifests mean byte-identical PNGs.
///     </para>
///     <para>
///         The remaining cases pin the split of <see cref="NpcBrowserService.RenderPng" /> into
///         <see cref="NpcBrowserService.RenderSprite" /> plus PNG encoding: the bytes are the same, the pixel
///         comparer can see a composition change, and a cancelled token is honored at the gate.
///     </para>
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", BucketBTestGuard.Category)]
public sealed class NpcBrowserServiceSpriteCaptureTests
{
    /// <summary>Directory that receives the PNGs and the manifest; unset skips the capture.</summary>
    internal const string CaptureDirectoryVariable = "BMT_ACTOR_SPRITE_CAPTURE_DIR";

    /// <summary>Manifest written beside the PNGs: <c>#</c> comment lines, then one <c>sha256  file</c> line per actor.</summary>
    internal const string ManifestFileName = "sprites.sha256";

    // The Actors tab defaults (SingleFileTab.xaml): the Full Body, Armor, Weapon and Idle Pose check boxes are on,
    // so HeadOnly, NoEquip and NoWeapon are false; NpcSizeNumberBox is 512; NpcPerspectiveComboBox is "front",
    // one view at the workflow's defaultAzimuth of 90 with NpcElevationSlider's 0; no preview level, no generation.
    private const bool HeadOnly = false;
    private const bool NoEquip = false;
    private const bool NoWeapon = false;
    private const int SpriteSize = 512;
    private const float Azimuth = 90f;
    private const float Elevation = 0f;

    /// <summary>The four actors the EGM production switch rendered before and after (2026-10-08), by FormID in the retail master.</summary>
    private static readonly (uint FormId, string EditorId)[] Actors =
    [
        (0x00092BD2u, "CraigBoone"),
        (0x00104E84u, "GSSunnySmiles"),
        (0x00104C7Fu, "GSEasyPete"),
        (0x000E60EFu, "RaulTejada")
    ];

    /// <summary>Writes one PNG per actor plus the manifest, whose header records the master and the render settings.</summary>
    [Fact]
    public void RenderPng_WritesTheActorsTabSpritesAndTheirManifest()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var captureDirectory = Environment.GetEnvironmentVariable(CaptureDirectoryVariable);
        Assert.SkipWhen(
            string.IsNullOrWhiteSpace(captureDirectory),
            $"Set {CaptureDirectoryVariable} to the directory that receives the sprites and their manifest.");

        using var browser = InstalledFalloutNvBrowser.Open();
        browser.AssertActorIdentities(Actors);

        Directory.CreateDirectory(captureDirectory);
        var manifest = new StringBuilder();
        manifest.AppendLine("# NpcBrowserService.RenderPng at the Actors tab defaults; one line per actor: sha256  file");
        manifest.Append("# master=").AppendLine(browser.Master);
        manifest.Append("# masterSha256=").AppendLine(Convert.ToHexStringLower(SHA256.HashData(browser.Esm.Data)));
        manifest.Append("# meshes=").AppendLine(string.Join(';', browser.Archives.MeshesBsaPaths));
        manifest.Append("# textures=").AppendLine(string.Join(';', browser.Archives.TexturesBsaPaths));
        manifest.AppendLine(string.Create(CultureInfo.InvariantCulture,
            $"# composition: headOnly={HeadOnly} noEquip={NoEquip} noWeapon={NoWeapon} previewPlayerLevel=null generation=null"));
        manifest.AppendLine(string.Create(CultureInfo.InvariantCulture,
            $"# camera: spriteSize={SpriteSize} azimuth={Azimuth} elevation={Elevation}"));

        foreach (var (formId, editorId) in Actors)
        {
            var png = browser.Service.RenderPng(
                formId,
                HeadOnly,
                NoEquip,
                NoWeapon,
                SpriteSize,
                Azimuth,
                Elevation);
            Assert.NotNull(png);

            var fileName = editorId + ".png";
            File.WriteAllBytes(Path.Combine(captureDirectory, fileName), png);
            manifest.Append(Convert.ToHexStringLower(SHA256.HashData(png))).Append("  ").AppendLine(fileName);
            TestContext.Current.TestOutputHelper?.WriteLine($"{fileName}: {png.Length} bytes");
        }

        File.WriteAllText(Path.Combine(captureDirectory, ManifestFileName), manifest.ToString());
    }

    /// <summary>
    ///     <see cref="NpcBrowserService.RenderPng" /> is exactly the PNG encoding of
    ///     <see cref="NpcBrowserService.RenderSprite" />: same arguments, same encoder, byte for byte. Two
    ///     compositions of one actor must therefore also rasterize identically, which is what the capture above
    ///     relies on when it is compared across a change.
    /// </summary>
    [Fact]
    public void RenderPng_IsThePngEncodingOfRenderSprite()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        using var browser = InstalledFalloutNvBrowser.Open();
        var (formId, editorId) = Actors[0];

        var sprite = browser.Service.RenderSprite(
            formId,
            HeadOnly,
            NoEquip,
            NoWeapon,
            SpriteSize,
            Azimuth,
            Elevation,
            null,
            null,
            TestContext.Current.CancellationToken);
        Assert.NotNull(sprite);
        var png = browser.Service.RenderPng(formId, HeadOnly, NoEquip, NoWeapon, SpriteSize, Azimuth, Elevation);
        Assert.NotNull(png);

        var encoded = PngWriter.EncodeRgba(sprite.Pixels, sprite.Width, sprite.Height);
        var commonPrefix = encoded.AsSpan().CommonPrefixLength(png);
        Assert.True(
            encoded.Length == png.Length && commonPrefix == encoded.Length,
            $"{editorId}: RenderPng ({png.Length} bytes) is not the PNG encoding of RenderSprite " +
            $"({encoded.Length} bytes); the first differing byte is at offset {commonPrefix}.");
    }

    /// <summary>
    ///     Positive control for <see cref="RgbaImageAssert" /> on this route. The EGM head morphs are the one
    ///     composition input the service never exposes (<see cref="NpcRenderSettings.NoEgm" /> is the only toggle
    ///     and <see cref="NpcBrowserService.RenderSprite" /> leaves it false), so a replica of the planner, adapter
    ///     and rasterizer calls the service makes, on the archives it discovered, renders Boone with and without
    ///     them. The EGM production switch's control saw every head image differ (44 of 44 files); the same must
    ///     hold here, and the replica with morphs on must reproduce the service's own sprite exactly, or the
    ///     difference could not be attributed to the morphs.
    /// </summary>
    [Fact]
    public void RenderSprite_DiffersFromTheSamePipelineWithEgmDisabled()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        using var browser = InstalledFalloutNvBrowser.Open();
        var (formId, editorId) = Actors[0];

        var fromService = browser.Service.RenderSprite(
            formId,
            HeadOnly,
            NoEquip,
            NoWeapon,
            SpriteSize,
            Azimuth,
            Elevation,
            null,
            null,
            TestContext.Current.CancellationToken);
        Assert.NotNull(fromService);

        using var replica = new ServicePipelineReplica(browser);
        var morphed = replica.Render(formId, false);
        var unmorphed = replica.Render(formId, true);

        RgbaImageAssert.Differ(morphed, unmorphed, $"{editorId} with and without EGM morphs through the replica");
        RgbaImageAssert.Differ(fromService, unmorphed, $"{editorId} from the service against the replica without EGM morphs");
        RgbaImageAssert.Equal(morphed, fromService, $"{editorId} from the service against the replica with EGM morphs");
    }

    /// <summary>
    ///     A token cancelled before the call is honored at the gate, and the gate is released afterwards: a second
    ///     caller on another thread (the same thread would re-enter a leaked lease unnoticed) completes its render.
    /// </summary>
    [Fact]
    public async Task RenderSprite_HonorsAPreCancelledTokenAndReleasesTheGate()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var cancellationToken = TestContext.Current.CancellationToken;
        using var browser = InstalledFalloutNvBrowser.Open();
        var (formId, _) = Actors[0];
        var cancelled = new CancellationToken(true);

        Assert.Throws<OperationCanceledException>(() => browser.Service.RenderSprite(
            formId,
            HeadOnly,
            NoEquip,
            NoWeapon,
            SpriteSize,
            Azimuth,
            Elevation,
            null,
            null,
            cancelled));

        var sprite = await Task.Run(
            () => browser.Service.RenderSprite(
                formId,
                HeadOnly,
                NoEquip,
                NoWeapon,
                SpriteSize,
                Azimuth,
                Elevation,
                null,
                null,
                cancellationToken),
            cancellationToken).WaitAsync(TimeSpan.FromMinutes(5), cancellationToken);
        Assert.NotNull(sprite);
        Assert.Equal(sprite.Width * sprite.Height * 4, sprite.Pixels.Length);
    }

    /// <summary>
    ///     The installed master, the archives discovered beside it and a browser service over both, created the
    ///     way a plugin session creates one: <c>NpcBrowserService.TryCreate</c> over
    ///     <see cref="BsaDiscovery.Discover" />. Skips, never returns, when the master or its meshes archive is absent.
    /// </summary>
    private sealed class InstalledFalloutNvBrowser : IDisposable
    {
        private InstalledFalloutNvBrowser(
            string master,
            EsmFileLoadResult esm,
            BsaDiscoveryResult archives,
            NpcBrowserService service)
        {
            Master = master;
            Esm = esm;
            Archives = archives;
            Service = service;
        }

        public string Master { get; }
        public EsmFileLoadResult Esm { get; }
        public BsaDiscoveryResult Archives { get; }
        public NpcBrowserService Service { get; }

        public static InstalledFalloutNvBrowser Open()
        {
            var master = RealAssetPaths.Masters.FalloutNv();
            Assert.SkipWhen(master is null, RealAssetPaths.SkipMessage("Installed FalloutNV.esm"));
            var archives = BsaDiscovery.Discover(master);
            Assert.SkipWhen(!archives.HasMeshes, RealAssetPaths.SkipMessage("Installed FNV meshes archive"));

            var esm = EsmFileLoader.Load(master, false);
            Assert.NotNull(esm);
            var service = NpcBrowserService.TryCreate(esm.Data, esm.IsBigEndian, master, archives);
            Assert.NotNull(service);
            return new InstalledFalloutNvBrowser(master, esm, archives, service);
        }

        /// <summary>Checks each FormID names the expected EditorID in this master, so the capture says what it rendered.</summary>
        public void AssertActorIdentities(IEnumerable<(uint FormId, string EditorId)> actors)
        {
            var list = Service.GetNpcList();
            foreach (var (formId, editorId) in actors)
            {
                var item = Assert.Single(list, candidate => candidate.FormId == formId);
                Assert.Equal(editorId, item.EditorId);
            }
        }

        public void Dispose()
        {
            Service.Dispose();
        }
    }

    /// <summary>
    ///     The calls <see cref="NpcBrowserService.RenderSprite" /> makes, on archives opened from the same
    ///     <see cref="BsaDiscoveryResult" /> the way the service opens them and on an appearance resolver built
    ///     the way <c>NpcBrowserService.TryCreate</c> builds one, with the one setting the service never
    ///     exposes: <see cref="NpcRenderSettings.NoEgm" />. Each render evicts the actor's generated textures
    ///     afterwards, as the service does, so the next render starts from the same state.
    /// </summary>
    private sealed class ServicePipelineReplica : IDisposable
    {
        private readonly MeshArchiveSet _meshArchives;
        private readonly string _pluginName;
        private readonly NpcAppearanceResolver _resolver;
        private readonly NifTextureResolver _textureResolver;

        public ServicePipelineReplica(InstalledFalloutNvBrowser browser)
        {
            _resolver = NpcAppearanceResolver.Build(browser.Esm.Data, browser.Esm.IsBigEndian);
            _resolver.DescribeSingleSource(browser.Master);
            _pluginName = Path.GetFileName(browser.Master);

            var archives = browser.Archives;
            var extraMeshes = archives.MeshesBsaPaths.Length > 1 ? archives.MeshesBsaPaths[1..] : null;
            _meshArchives = archives.MeshPlan is { } meshPlan
                ? MeshArchiveSet.Open(meshPlan)
                : MeshArchiveSet.Open(archives.MeshesBsaPaths[0], extraMeshes);
            _textureResolver = new NifTextureResolver(
                archives.TexturePlan ?? AssetSourcePlan.FromPaths(archives.TexturesBsaPaths));
        }

        /// <summary>Composes and rasterizes <paramref name="formId" /> at the Actors tab defaults, with or without EGM morphs.</summary>
        public SpriteResult Render(uint formId, bool noEgm)
        {
            var appearance = _resolver.ResolveHeadOnly(formId, _pluginName);
            Assert.NotNull(appearance);
            try
            {
                var settings = new NpcRenderSettings
                {
                    MeshesBsaPath = string.Empty,
                    EsmPath = string.Empty,
                    OutputDir = string.Empty,
                    HeadOnly = HeadOnly,
                    NoEquip = NoEquip,
                    NoWeapon = NoWeapon,
                    SpriteSize = SpriteSize,
                    NoEgm = noEgm
                };
                var caches = new NpcRenderCaches();
                var plan = NpcCompositionPlanner.CreatePlan(
                    appearance,
                    _meshArchives,
                    _textureResolver,
                    caches.Composition,
                    NpcCompositionOptions.From(settings));
                var model = NpcCompositionRenderAdapter.BuildNpc(
                    plan,
                    _meshArchives,
                    _textureResolver,
                    caches.Composition,
                    caches.RenderModels);
                Assert.NotNull(model);

                var sprite = NifSpriteRenderer.Render(
                    model, _textureResolver, 1.0f, 32, SpriteSize, Azimuth, Elevation, SpriteSize);
                Assert.NotNull(sprite);
                return sprite;
            }
            finally
            {
                foreach (var textureKey in NpcTextureHelpers.BuildNpcGeneratedTextureKeys(appearance))
                {
                    _textureResolver.EvictTexture(textureKey);
                }
            }
        }

        public void Dispose()
        {
            _textureResolver.Dispose();
            _meshArchives.Dispose();
        }
    }
}
