using System.Security.Cryptography;
using BethesdaMultitool.CLI.Rendering.Npc;
using BethesdaMultitool.Core.Formats.Bsa;
using BethesdaMultitool.Core.Formats.Dds;
using BethesdaMultitool.Core.Formats.Esm.Plugin.AssetPacking;
using BethesdaMultitool.Core.Formats.FaceGen.Egt;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Export;
using BethesdaMultitool.Core.Formats.Nif.Rendering.FaceGen;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Assembly;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Composition;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.FaceGen.Egt;

/// <summary>
///     The production EGT read path after A11 (<see cref="NpcMeshHelpers.LoadAndCacheEgt" /> over
///     <see cref="MeshArchiveSet" />, <see cref="EgtRenderSource" /> and <see cref="EgtReader" />): its cache, its failure
///     contract, and every site that reads EGT, over synthetic archives.
/// </summary>
/// <remarks>
///     The sites, by the name the theories use: <c>head</c> (the planner's generated head, every game), <c>ear</c> (the
///     planner's Oblivion ear), <c>fallout-body</c> (the planner's body for every game but Oblivion, through
///     <see cref="NpcMeshHelpers.ApplyBodyEgtMorph" />), <c>oblivion-body</c> (<c>OblivionNpcBodyTextureComposer</c>), and
///     the two no product reaches, <c>export-head-ear</c> (the ear branch of the settings overload of
///     <c>NpcExportHeadAssembler.AddHeadContent</c>) and <c>export-body</c>
///     (<see cref="NpcExportBodyAssembler.ApplyBodyEgtMorphs" />).
/// </remarks>
public sealed class EgtRenderSourceTests
{
    private const string HeadNif = @"meshes\characters\head\headhuman.nif";
    private const string HeadEgt = @"meshes\characters\head\headhuman.egt";
    private const string HeadTexture = @"textures\characters\male\headhuman.dds";
    private const string EarNif = @"meshes\characters\imperial\earshuman.nif";
    private const string EarEgt = @"meshes\characters\imperial\earshuman.egt";
    private const string EarTexture = @"textures\characters\imperial\earshuman.dds";
    private const string FalloutBodyEgt = @"meshes\characters\_male\body.egt";
    private const string FalloutBodyTexture = @"textures\characters\male\upperbodymale.dds";
    private const string OblivionUpperBodyEgt = @"meshes\characters\_male\upperbodyhumanmale.egt";
    private const string OblivionBodyTexture = @"textures\characters\imperial\male\upperbodymale.dds";

    /// <summary>
    ///     An accepted file is read once per cache: the strict document keeps the source hash, the cache entry records the
    ///     archive and resolved path, and a second request (in any letter case, as the cache has always been keyed)
    ///     returns the same document object. Rejects a loader that re-reads per request or drops the source locator.
    /// </summary>
    [Fact]
    public void AcceptedSourceIsReadOnceAndKeepsItsArchiveLocator()
    {
        using var directory = new TempDirectory();
        var bytes = ValidEgt();
        var archive = WriteBsa(directory, (HeadEgt, bytes));
        using var archives = MeshArchiveSet.Open(archive, null);
        var cache = new NpcCompositionCaches().EgtFiles;

        var document = Assert.IsType<EgtDocument>(NpcMeshHelpers.LoadAndCacheEgt(HeadEgt, archives, cache));

        Assert.Equal(Convert.ToHexString(SHA256.HashData(bytes)), document.SourceHash);
        var entry = Assert.Single(cache);
        Assert.Equal(HeadEgt, entry.Key);
        Assert.Equal(EgtRenderSourceStatus.Loaded, entry.Value.Status);
        Assert.Equal(archive + "::" + HeadEgt, entry.Value.SourceLocator);
        Assert.Null(entry.Value.Failure);
        Assert.Same(document, NpcMeshHelpers.LoadAndCacheEgt(HeadEgt.ToUpperInvariant(), archives, cache));
        Assert.Single(cache);
    }

    /// <summary>
    ///     A path no archive supplies keeps the long-standing behavior: null (the slot keeps its base texture), cached as
    ///     missing, and the same entry answers the next request. Rejects a loader that turns an absent EGT into a failure.
    /// </summary>
    [Fact]
    public void MissingSourceStaysUnmorphedAndIsCachedOnce()
    {
        using var directory = new TempDirectory();
        var archive = WriteBsa(directory, (HeadEgt, ValidEgt()));
        using var archives = MeshArchiveSet.Open(archive, null);
        var cache = new NpcCompositionCaches().EgtFiles;

        Assert.Null(NpcMeshHelpers.LoadAndCacheEgt(EarEgt, archives, cache));
        var first = cache[EarEgt];
        Assert.Equal(EgtRenderSourceStatus.Missing, first.Status);
        Assert.Null(first.SourceLocator);
        Assert.Null(NpcMeshHelpers.LoadAndCacheEgt(EarEgt, archives, cache));
        Assert.Same(first, cache[EarEgt]);
    }

    /// <summary>
    ///     A file that resolves but fails strict validation throws on every request, naming the path and the archive, and
    ///     is cached as refused (it is not read again). The second column records what the retired path did with the same
    ///     bytes: it evaluated two of these and returned null for the other two, drawing the slot untinted without a word.
    ///     Rejects a loader that falls back to "missing".
    /// </summary>
    /// <param name="variant">The malformation applied to the valid fixture.</param>
    /// <param name="retiredParserAccepted">Whether the retired permissive parser returned a document.</param>
    [Theory]
    [InlineData("trailing-byte", true)]
    [InlineData("nan-scale", true)]
    [InlineData("truncated", false)]
    [InlineData("empty", false)]
    public void RefusedSourceFailsEveryRequestAndIsNeverTreatedAsMissing(string variant, bool retiredParserAccepted)
    {
        var bytes = Malformed(variant);
        Assert.Equal(retiredParserAccepted, LegacyEgtParserOracle.Parse(bytes) is not null);
        using var directory = new TempDirectory();
        var archive = WriteBsa(directory, (HeadEgt, bytes));
        using var archives = MeshArchiveSet.Open(archive, null);
        var cache = new NpcCompositionCaches().EgtFiles;

        var first = Assert.Throws<InvalidDataException>(() => NpcMeshHelpers.LoadAndCacheEgt(HeadEgt, archives, cache));
        Assert.Contains(HeadEgt, first.Message, StringComparison.Ordinal);
        Assert.Contains(archive, first.Message, StringComparison.Ordinal);
        var entry = cache[HeadEgt];
        Assert.Equal(EgtRenderSourceStatus.Rejected, entry.Status);
        Assert.False(string.IsNullOrWhiteSpace(entry.Failure));
        Assert.Null(entry.Document);
        Assert.Throws<InvalidDataException>(() => NpcMeshHelpers.LoadAndCacheEgt(HeadEgt, archives, cache));
        Assert.Same(entry, cache[HeadEgt]);
    }

    /// <summary>
    ///     Every EGT read site, the two unreachable ones included, fails on a refused file with an exception that names the
    ///     EGT path, so the actor fails instead of drawing the slot untinted. Rejects a site that catches the refusal or
    ///     reads EGT around the strict path.
    /// </summary>
    /// <param name="site">The read site, as listed in the class remarks.</param>
    [Theory]
    [InlineData("head")]
    [InlineData("ear")]
    [InlineData("fallout-body")]
    [InlineData("oblivion-body")]
    [InlineData("export-head-ear")]
    [InlineData("export-body")]
    public void EveryReadSiteFailsOnARefusedEgt(string site)
    {
        using var directory = new TempDirectory();
        var archive = WriteBsa(directory, (SiteEgt(site), Malformed("truncated")));
        using var archives = MeshArchiveSet.Open(archive, null);
        using var textures = CreateTextures();

        var failure = Assert.Throws<InvalidDataException>(() => RunSite(site, archives, textures, applyEgt: true));
        Assert.Contains(SiteEgt(site), failure.Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     The reachable sites with their EGT missing draw exactly what they draw with EGT off, and the cache records the
    ///     miss; with a valid EGT they draw something else and the cache records the load. Rejects a site that stops
    ///     reading its EGT, or that treats a missing one as a failure.
    /// </summary>
    /// <param name="site">The read site, as listed in the class remarks.</param>
    [Theory]
    [InlineData("head")]
    [InlineData("ear")]
    [InlineData("fallout-body")]
    [InlineData("oblivion-body")]
    public void ReachableSitesDrawTheEgtOnlyWhenItLoads(string site)
    {
        using var directory = new TempDirectory();
        var withEgt = WriteBsa(directory, (SiteEgt(site), ValidEgt()), "with.bsa");
        var withoutEgt = WriteBsa(directory, (@"meshes\characters\unrelated.egt", ValidEgt()), "without.bsa");

        var (off, offStatus) = SampleSite(site, withEgt, applyEgt: false);
        var (missing, missingStatus) = SampleSite(site, withoutEgt, applyEgt: true);
        var (loaded, loadedStatus) = SampleSite(site, withEgt, applyEgt: true);

        Assert.Null(offStatus);
        Assert.Equal(EgtRenderSourceStatus.Missing, missingStatus);
        Assert.Equal(EgtRenderSourceStatus.Loaded, loadedStatus);
        RgbaImageAssert.Equal(off.Width, off.Height, off.Pixels, missing.Width, missing.Height, missing.Pixels,
            $"{site}: a missing EGT against EGT off");
        RgbaImageAssert.Differ(off.Width, off.Height, off.Pixels, loaded.Width, loaded.Height, loaded.Pixels,
            $"{site}: a loaded EGT against EGT off");
    }

    /// <summary>
    ///     Builds the site's slot with fresh caches and textures, and returns a copy of its texture and the site's EGT
    ///     outcome (null when the plan requested no EGT).
    /// </summary>
    private static (DecodedTexture Texture, EgtRenderSourceStatus? Status) SampleSite(string site, string archive,
        bool applyEgt)
    {
        using var archives = MeshArchiveSet.Open(archive, null);
        using var textures = CreateTextures();
        var caches = new NpcCompositionCaches();
        var plan = NpcCompositionPlanner.CreatePlan(SiteAppearance(site), archives, textures, caches,
            SiteOptions(site, applyEgt));
        var slot = site switch
        {
            "head" => plan.Head.EffectiveHeadTexturePath,
            "ear" => plan.Head.EffectiveEarTexturePath,
            _ => plan.EffectiveBodyTexturePath
        };
        EgtRenderSourceStatus? status = caches.EgtFiles.TryGetValue(SiteEgt(site), out var source) ? source.Status : null;
        var texture = Assert.IsType<DecodedTexture>(textures.GetTexture(Assert.IsType<string>(slot)));
        return (DecodedTexture.FromBaseLevel(texture.Pixels.ToArray(), texture.Width, texture.Height), status);
    }

    /// <summary>Runs one site the way its product caller does; the two export sites are called directly.</summary>
    private static void RunSite(string site, MeshArchiveSet archives, NifTextureResolver textures, bool applyEgt)
    {
        var caches = new NpcCompositionCaches();
        var npc = SiteAppearance(site);
        switch (site)
        {
            case "export-head-ear":
                NpcExportHeadAssembler.AddHeadContent(new GlbScene(), npc, archives, textures, caches.EgmFiles,
                    caches.EgtFiles, ExportSettings(!applyEgt), null, null, null);
                break;
            case "export-body":
                var body = npc.BodyTexturePath;
                var hand = npc.HandTexturePath;
                NpcExportBodyAssembler.ApplyBodyEgtMorphs(npc, archives, textures, caches.EgtFiles, ref body, ref hand);
                break;
            default:
                _ = NpcCompositionPlanner.CreatePlan(npc, archives, textures, caches, SiteOptions(site, applyEgt));
                break;
        }
    }

    private static string SiteEgt(string site)
    {
        return site switch
        {
            "head" => HeadEgt,
            "ear" or "export-head-ear" => EarEgt,
            "fallout-body" or "export-body" => FalloutBodyEgt,
            "oblivion-body" => OblivionUpperBodyEgt,
            _ => throw new ArgumentOutOfRangeException(nameof(site), site, "Unknown site.")
        };
    }

    private static NpcCompositionOptions SiteOptions(string site, bool applyEgt)
    {
        return new NpcCompositionOptions
        {
            HeadOnly = site is "head" or "ear",
            IncludeEquipment = false,
            IncludeWeapon = false,
            ApplyEgm = false,
            ApplyEgt = applyEgt
        };
    }

    private static NpcAppearance SiteAppearance(string site)
    {
        float[] coefficients = [1f, -0.5f];
        return site switch
        {
            "head" => new NpcAppearance
            {
                Game = BethesdaGame.FalloutNewVegas, NpcFormId = 0x00092BD2, BaseHeadNifPath = HeadNif,
                HeadDiffuseOverride = @"characters\male\headhuman.dds", FaceGenTextureCoeffs = coefficients
            },
            "ear" or "export-head-ear" => new NpcAppearance
            {
                Game = BethesdaGame.Oblivion, NpcFormId = 0x000133C0, EarNifPath = EarNif, EarTexturePath = EarTexture,
                FaceGenTextureCoeffs = coefficients
            },
            "fallout-body" or "export-body" => new NpcAppearance
            {
                Game = BethesdaGame.FalloutNewVegas, NpcFormId = 0x00092BD2, BodyEgtPath = FalloutBodyEgt,
                BodyTexturePath = FalloutBodyTexture, FaceGenTextureCoeffs = coefficients
            },
            "oblivion-body" => new NpcAppearance
            {
                Game = BethesdaGame.Oblivion, NpcFormId = 0x000133C0, BodyTexturePath = OblivionBodyTexture,
                FaceGenTextureCoeffs = coefficients
            },
            _ => throw new ArgumentOutOfRangeException(nameof(site), site, "Unknown site.")
        };
    }

    private static NpcExportSettings ExportSettings(bool noEgt)
    {
        return new NpcExportSettings
        {
            MeshesBsaPath = "unused.bsa", EsmPath = "unused.esm", OutputDir = "unused", NoEgt = noEgt
        };
    }

    /// <summary>Base textures for every site's slot, 4 x 4 so the 2 x 3 EGT is upscaled as on retail.</summary>
    private static NifTextureResolver CreateTextures()
    {
        var bases = new Dictionary<string, DecodedTexture>(StringComparer.OrdinalIgnoreCase)
        {
            [HeadTexture] = TestTextures.Uniform(4, 4, 100, 110, 120),
            [EarTexture] = TestTextures.Uniform(4, 4, 90, 100, 110),
            [FalloutBodyTexture] = TestTextures.Uniform(4, 4, 80, 90, 100),
            [OblivionBodyTexture] = TestTextures.Uniform(4, 4, 70, 80, 90)
        };
        return new NifTextureResolver(path => bases.GetValueOrDefault(path));
    }

    /// <summary>A valid two-morph 2 x 3 EGT with large deltas, so a loaded one visibly changes every slot.</summary>
    private static byte[] ValidEgt()
    {
        return EgtTestFile.Build(2, 3, [EgtTestFile.Ramp(2, 3, 0.5f, 3), EgtTestFile.Ramp(2, 3, 0.25f, 60)]);
    }

    /// <summary>The valid fixture with one malformation applied.</summary>
    private static byte[] Malformed(string variant)
    {
        var bytes = ValidEgt();
        switch (variant)
        {
            case "trailing-byte":
                return [.. bytes, 0];
            case "nan-scale":
                bytes.AsSpan(64, 4).Fill(0xFF);
                return bytes;
            case "truncated":
                return bytes[..^1];
            case "empty":
                return [];
            default:
                throw new ArgumentOutOfRangeException(nameof(variant), variant, "Unknown malformation.");
        }
    }

    private static string WriteBsa(TempDirectory directory, (string Path, byte[] Data) file, string name = "meshes.bsa")
    {
        var path = Path.Combine(directory.Path, name);
        using var writer = BsaWriter.CreateWithAutoFlags([file.Path]);
        writer.AddFile(file.Path, file.Data);
        writer.Write(path);
        return path;
    }

    private sealed class TempDirectory : IDisposable
    {
        public TempDirectory()
        {
            Directory.CreateDirectory(Path);
        }

        public string Path { get; } = System.IO.Path.Combine(
            System.IO.Path.GetTempPath(),
            "EgtRenderSourceTests_" + Guid.NewGuid().ToString("N"));

        public void Dispose()
        {
            if (Directory.Exists(Path))
            {
                Directory.Delete(Path, true);
            }
        }
    }
}
