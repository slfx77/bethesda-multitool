using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Media.Sprite;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     DF1995-TEXTURES T5 (opt-in, RUN_BUCKET_B=1) on the staged corpus builds, each resolved through
///     <see cref="RealAssetPaths.SampleDirectory" /> as the corpus tests resolve builds, never an extracted tree. What the
///     synthetic tests cannot pin: that the two 1995 demos' Arena-form ARCH3D.BSA records are drawn through each demo's
///     PAL.RAW with the counts measured independently of BMT on 2026-11-25 (the package's
///     <c>tools/measure_df95_textures.py</c>: 2,947 of 2,947 model planes of the October demo's 192 records resolve to a
///     decodable record, 4,076 of the November demo's 4,124 planes in 252 records, the 48 that do not all in
///     <c>99700XXX.3D</c>, which names TEXTURE.112 and TEXTURE.169, absent from that demo), that their TEXTURE.176 (49
///     frames, byte-identical to retail's) previews, and that every OTHER Daggerfall build in the corpus ships ART_PAL.COL
///     beside its mesh archive, so the PAL.RAW fallback never fires there and retail draws exactly as before.
///     Near miss, the base: every demo record took the no-install route, untextured, and TEXTURE.176 gave no frames.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class DaggerfallDemoTexturesRetailTests
{
    /// <summary>The corpus folder name every Daggerfall build starts with.</summary>
    private const string BuildPrefix = "The Elder Scrolls II - Daggerfall (";

    /// <summary>The two builds that ship no ART_PAL.COL (measured 2026-11-25).</summary>
    private static readonly string[] PalRawBuilds =
    [
        "The Elder Scrolls II - Daggerfall (1995-10, PC - Demo)",
        "The Elder Scrolls II - Daggerfall (1995-11-9, PC - Demo)"
    ];

    /// <summary>
    ///     Every record of a demo's ARCH3D.BSA, opened as an archive (since DF-DEMO-DETECT inside a detected install,
    ///     whose Daggerfall route passes the record's object id from its container facts), is an Arena-form record
    ///     whose preview is drawn through the demo's PAL.RAW: the PAL.RAW note first (never "object id unknown"), never
    ///     the no-install note, at least one texture; and only the records the measurement found partly unresolved say
    ///     that some material is untextured.
    /// </summary>
    /// <param name="arena2">The demo's ARENA2 folder under Sample.</param>
    /// <param name="records">The archive's record count.</param>
    /// <param name="partlyUntextured">The one record with materials that resolve no record, or null for none.</param>
    [Theory]
    [InlineData(@"Builds\The Elder Scrolls II - Daggerfall (1995-10, PC - Demo)\ARENA2", 192, null)]
    [InlineData(@"Builds\The Elder Scrolls II - Daggerfall (1995-11-9, PC - Demo)\Game\ARENA2", 252, "99700XXX.3D")]
    public void DemoArch3D_EveryRecordIsDrawnThroughThePalRawBesideIt(string arena2, int records,
        string? partlyUntextured)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var folder = RealAssetPaths.SampleDirectory(arena2);
        Assert.SkipWhen(folder is null, RealAssetPaths.SkipMessage(arena2));
        var archive = Path.Combine(folder!, "ARCH3D.BSA");
        Assert.SkipWhen(!File.Exists(archive), RealAssetPaths.SkipMessage(archive));
        Assert.False(File.Exists(Path.Combine(folder!, DaggerfallTexturePalette.ColFileName)));
        Assert.True(File.Exists(Path.Combine(folder!, DaggerfallTexturePalette.RawFileName)));

        var token = TestContext.Current.CancellationToken;
        using var session = AssetBrowseSession.OpenArchive(archive, cancellationToken: token);
        var directory = Path.GetDirectoryName(Path.GetFullPath(archive))!;
        var paletteNote = ClassicMeshPreviewSource.DaggerfallPalRawNote(directory);
        var leaves = session.Root.Children.Where(static node => node.Kind != AssetNodeKind.Folder).ToList();
        Assert.Equal(records, leaves.Count);

        var partly = new List<string>();
        foreach (var leaf in leaves)
        {
            Assert.NotNull(ClassicMeshPreviewSource.ArenaFormArch3DRecord(session, leaf));
            var scene = ClassicMeshPreviewSource.TryLoad(session, leaf, token)
                        ?? throw new InvalidOperationException(leaf.Name + " did not load");
            Assert.Equal(paletteNote, scene.SourceNotes[0]);
            Assert.DoesNotContain(ClassicMeshPreviewSource.NoInstallNote, scene.SourceNotes);
            Assert.True(scene.GeneratedTextures.Count > 0, leaf.Name + " has no texture");
            if (scene.SourceNotes.Any(static note => note.Contains("material(s) untextured", StringComparison.Ordinal)))
            {
                partly.Add(leaf.Name);
            }
        }

        var expected = partlyUntextured is null ? Array.Empty<string>() : new[] { partlyUntextured };
        Assert.Equal(expected, partly);
    }

    /// <summary>
    ///     A demo's TEXTURE.176 (seven records, 49 frames) previews in Explore over the demo's ARENA2 folder with PAL.RAW as
    ///     every frame's stated palette, and <c>sprite render</c> resolves the PAL.RAW beside it. Near miss, the base:
    ///     Explore gave no frames ("no preview", no reason) and the CLI threw "No palette".
    /// </summary>
    /// <param name="arena2">The demo's ARENA2 folder under Sample.</param>
    [Theory]
    [InlineData(@"Builds\The Elder Scrolls II - Daggerfall (1995-10, PC - Demo)\ARENA2")]
    [InlineData(@"Builds\The Elder Scrolls II - Daggerfall (1995-11-9, PC - Demo)\Game\ARENA2")]
    public void DemoTexture176_PreviewsThroughThePalRawBesideIt(string arena2)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var folder = RealAssetPaths.SampleDirectory(arena2);
        Assert.SkipWhen(folder is null, RealAssetPaths.SkipMessage(arena2));
        var path = Path.Combine(folder!, "TEXTURE.176");
        Assert.SkipWhen(!File.Exists(path), RealAssetPaths.SkipMessage(path));

        using (var session = AssetBrowseSession.OpenFolder(folder!))
        {
            var node = Assert.Single(session.Root.Children,
                static node => string.Equals(node.Name, "TEXTURE.176", StringComparison.OrdinalIgnoreCase));
            var decoded = AssetImageDecoding.TryDecode(session, node,
                cancellationToken: TestContext.Current.CancellationToken);
            Assert.NotNull(decoded);
            Assert.Equal(49, decoded.Frames.Count);
            Assert.All(decoded.PaletteSources!,
                static source => Assert.Equal(DaggerfallTexturePalette.RawFileName, source));
        }

        var cli = SpriteRenderPipeline.Decode(path, null);
        Assert.Equal(DaggerfallTexturePalette.RawFileName, Path.GetFileName(cli.PaletteSource));
        Assert.Equal(49, cli.Frames.Count);
    }

    /// <summary>
    ///     The census that keeps retail unchanged: every Daggerfall build staged in the corpus has an ARENA2 holding its
    ///     mesh archive (ARCH3D.BSA, or PACKED.DAT on the 1.0 CD), and the texture source over each picks ART_PAL.COL there
    ///     except in exactly the two 1995 demos, which pick PAL.RAW; the Steam install, when present, picks ART_PAL.COL
    ///     too. A build added without ART_PAL.COL joins the PAL.RAW set and fails this test.
    /// </summary>
    [Fact]
    public void EveryOtherDaggerfallBuild_ShipsArtPalCol_SoTheFallbackNeverFires()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var builds = RealAssetPaths.SampleDirectory("Builds");
        Assert.SkipWhen(builds is null, RealAssetPaths.SkipMessage("Builds"));
        var daggerfall = Directory.EnumerateDirectories(builds!, BuildPrefix + "*")
            .Order(StringComparer.OrdinalIgnoreCase).ToList();
        Assert.SkipWhen(daggerfall.Count == 0, RealAssetPaths.SkipMessage(BuildPrefix + "*"));

        var options = new EnumerationOptions
        {
            RecurseSubdirectories = true,
            MatchCasing = MatchCasing.CaseInsensitive,
            MaxRecursionDepth = 4
        };
        var palRaw = new List<string>();
        var artPalCol = new List<string>();
        foreach (var build in daggerfall)
        {
            var name = Path.GetFileName(build);
            var arena2s = Directory.EnumerateDirectories(build, "ARENA2", options)
                .Where(static dir => File.Exists(Path.Combine(dir, "ARCH3D.BSA")) ||
                                     File.Exists(Path.Combine(dir, "PACKED.DAT")))
                .ToList();
            Assert.True(arena2s.Count > 0, name + " holds no ARENA2 with a mesh archive");
            foreach (var arena2 in arena2s)
            {
                var file = new DaggerfallMeshTextureSource(arena2).PaletteFile;
                if (file == DaggerfallTexturePalette.RawFileName)
                {
                    palRaw.Add(name);
                }
                else
                {
                    Assert.True(file == DaggerfallTexturePalette.ColFileName, arena2 + " has palette " + (file ?? "none"));
                    artPalCol.Add(name);
                }
            }
        }

        Assert.Equal(PalRawBuilds, palRaw);
        Assert.True(artPalCol.Count >= 5, "only " + artPalCol.Count + " builds ship ART_PAL.COL: " +
                                          string.Join(", ", artPalCol));
        Assert.Empty(artPalCol.Intersect(PalRawBuilds, StringComparer.Ordinal));

        if (RealAssetPaths.Classics.Daggerfall() is { } steam)
        {
            Assert.Equal(DaggerfallTexturePalette.ColFileName, new DaggerfallMeshTextureSource(steam).PaletteFile);
        }
    }
}
