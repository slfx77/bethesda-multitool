using System.Globalization;
using System.Numerics;
using System.Text;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Dds;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Core.Localization;
using BethesdaMultitool.Core.Vfs;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Caching;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     CLASSIC-MESH-TILES (design CLASSIC-PREVIEWS 6.A): which nodes ask for a classic mesh tile, that the tile's
///     preparation is the preview's own scene (the <c>.3DC</c> trap included), the reasons a tile is declined, the
///     persistent identity following what is drawn, and the store rule. Synthetic files in a temporary folder only.
/// </summary>
public sealed class ClassicMeshThumbnailSourceTests : IDisposable
{
    private static readonly EnglishResourceCatalog Catalog = new(CultureInfo.InvariantCulture);

    /// <summary>The single note a mesh with no install around it carries.</summary>
    private static readonly string[] NoInstallNotes = [ClassicMeshPreviewSource.NoInstallNote];

    private readonly string _root = Directory.CreateTempSubdirectory("bmt-classic-tile-").FullName;

    public void Dispose()
    {
        Directory.Delete(_root, recursive: true);
    }

    /// <summary>
    ///     Near miss: an extension-only rule (loses every ARCH3D record, named by id) or "any model that is not a NIF"
    ///     (admits Shadowkey's models.huge and a .glb).
    /// </summary>
    [Theory]
    [InlineData("44005", AssetNodeKind.Model, true)]
    [InlineData("5090~3", AssetNodeKind.Model, true)]
    [InlineData("7ARCH.3D", AssetNodeKind.Model, true)]
    [InlineData("bwaga001.3dc", AssetNodeKind.Model, true)]
    [InlineData("barrel.nif", AssetNodeKind.Model, false)]
    [InlineData("models.huge", AssetNodeKind.Model, false)]
    [InlineData("scene.glb", AssetNodeKind.Model, false)]
    [InlineData("044005", AssetNodeKind.Model, false)]
    [InlineData("44005~0", AssetNodeKind.Model, false)]
    [InlineData("44005", AssetNodeKind.Raw, false)]
    internal void CandidatesAreNamedClassicMeshes(string name, AssetNodeKind kind, bool expected)
    {
        Assert.Equal(expected, ClassicMeshThumbnailSource.IsCandidate(new AssetNode(name, name, kind, 1)));
    }

    /// <summary>Near miss: a tile route that reads the bytes with another layout or id than the preview.</summary>
    [Fact]
    public void AStaticMeshPreparesThePreviewsOwnScene()
    {
        var bytes = BuildStack();
        File.WriteAllBytes(Path.Combine(_root, "SYNTH.3D"), bytes);
        using var session = AssetBrowseSession.OpenFolder(_root);
        var node = RequireLeaf(session, "SYNTH.3D");

        var prepared = ClassicMeshThumbnailSource.Prepare(session, node, TestContext.Current.CancellationToken);
        var preview = ClassicMeshPreviewSource.TryLoad(session, node, TestContext.Current.CancellationToken);

        Assert.Equal(ClassicMeshTileOutcome.Prepared, prepared.Outcome);
        Assert.NotNull(prepared.Read);
        Assert.Equal(bytes, prepared.Read.Data);
        Assert.NotNull(prepared.Scene);
        Assert.NotNull(preview);
        Assert.Equal(NoInstallNotes, prepared.Scene.SourceNotes);
        Assert.Equal(preview.SourceNotes, prepared.Scene.SourceNotes);
        Assert.Equal(Assert.Single(preview.MeshParts).Submesh.Positions,
            Assert.Single(prepared.Scene.MeshParts).Submesh.Positions);
    }

    /// <summary>
    ///     The trap (redguard.md): the same bytes named .3D parse with no error and give frame 1's points. The tile
    ///     routes by extension first, as the pane does. Near miss: routing a .3DC by its content tag alone.
    /// </summary>
    [Fact]
    public void AFrameStackPreparesFrameZero_NotTheStaticMisreading()
    {
        var bytes = BuildStack();
        File.WriteAllBytes(Path.Combine(_root, "SYNTH.3DC"), bytes);
        File.WriteAllBytes(Path.Combine(_root, "SYNTH.3D"), bytes);
        using var session = AssetBrowseSession.OpenFolder(_root);
        var token = TestContext.Current.CancellationToken;
        var stack = RequireLeaf(session, "SYNTH.3DC");
        var misnamed = RequireLeaf(session, "SYNTH.3D");

        var prepared = ClassicMeshThumbnailSource.Prepare(session, stack, token);
        var preview = ClassicMeshPreviewSource.TryLoad(session, stack, token);
        var misread = ClassicMeshThumbnailSource.Prepare(session, misnamed, token);

        Assert.Equal(ClassicMeshTileOutcome.Prepared, prepared.Outcome);
        Assert.NotNull(prepared.Scene);
        Assert.NotNull(preview);
        Assert.NotNull(misread.Scene);
        var positions = Assert.Single(prepared.Scene.MeshParts).Submesh.Positions;
        Assert.Equal(Assert.Single(preview.MeshParts).Submesh.Positions, positions);
        Assert.NotEqual(Assert.Single(misread.Scene.MeshParts).Submesh.Positions, positions);
    }

    /// <summary>Near miss: mapping every tag but v2.x to "not a mesh" (loses the reason the matrix names).</summary>
    [Fact]
    public void A3dfxMeshIsDeclinedWithItsTag()
    {
        byte[] demo = [.. "v4.0"u8, .. new byte[60]];
        File.WriteAllBytes(Path.Combine(_root, "DEMO.3D"), demo);
        using var session = AssetBrowseSession.OpenFolder(_root);

        var prepared = ClassicMeshThumbnailSource.Prepare(session, RequireLeaf(session, "DEMO.3D"),
            TestContext.Current.CancellationToken);
        var tile = ClassicMeshThumbnailSource.Unprepared(prepared);

        Assert.Equal(ClassicMeshTileOutcome.Fxart, prepared.Outcome);
        Assert.Equal("v4.0", prepared.Detail);
        Assert.Null(prepared.Scene);
        Assert.True(tile.Declined);
        Assert.Null(tile.Thumbnail);
        Assert.NotNull(tile.Diagnostic);
        Assert.Equal("No reader for Redguard's 3dfx meshes yet (tag v4.0).", tile.Diagnostic.Resolve(Catalog));
    }

    /// <summary>A NetImmerse file named .3D and a .3DC that does not tile are declined, never parsed.</summary>
    [Fact]
    public void ANonMeshIsDeclined()
    {
        File.WriteAllBytes(Path.Combine(_root, "NI.3D"), Encoding.ASCII.GetBytes("NetImmerse File Format"));
        File.WriteAllBytes(Path.Combine(_root, "BROKEN.3DC"), BuildStack()[..^4]);
        using var session = AssetBrowseSession.OpenFolder(_root);
        var token = TestContext.Current.CancellationToken;

        var netImmerse = ClassicMeshThumbnailSource.Prepare(session, RequireLeaf(session, "NI.3D"), token);
        var broken = ClassicMeshThumbnailSource.Prepare(session, RequireLeaf(session, "BROKEN.3DC"), token);

        Assert.Equal(ClassicMeshTileOutcome.NotAMesh, netImmerse.Outcome);
        Assert.Equal(ClassicMeshTileOutcome.NotAMesh, broken.Outcome);
        var tile = ClassicMeshThumbnailSource.Unprepared(netImmerse);
        Assert.True(tile.Declined);
        Assert.NotNull(tile.Diagnostic);
        Assert.Equal(EnglishResources.All[ClassicMeshThumbnailSource.NotAMeshKey], tile.Diagnostic.Resolve(Catalog));
    }

    /// <summary>Near miss: treating the bounded read's null as unreadable (the generic "no preview").</summary>
    [Fact]
    public void AnOversizedEntryIsDeclinedWithBothSizes()
    {
        var bytes = new byte[ClassicMeshPreviewSource.MeshProbeBudget + 1];
        "v2.7"u8.CopyTo(bytes);
        File.WriteAllBytes(Path.Combine(_root, "BIG.3D"), bytes);
        using var session = AssetBrowseSession.OpenFolder(_root);

        var prepared = ClassicMeshThumbnailSource.Prepare(session, RequireLeaf(session, "BIG.3D"),
            TestContext.Current.CancellationToken);
        var tile = ClassicMeshThumbnailSource.Unprepared(prepared);

        Assert.Equal(ClassicMeshTileOutcome.TooLarge, prepared.Outcome);
        Assert.Equal(4_194_305L, prepared.Bytes);
        Assert.Equal(4_194_304L, prepared.Budget);
        Assert.True(tile.Declined);
        Assert.NotNull(tile.Diagnostic);
        Assert.Equal("4,194,305 bytes: larger than the 4,194,304 bytes a classic mesh preview reads.",
            tile.Diagnostic.Resolve(Catalog));
    }

    /// <summary>
    ///     The listed copy is over the budget and a lower layer holds a small valid mesh of the same name: the bounded
    ///     read falls through to the lower copy, which is not the file the node lists, so it is declined with both
    ///     sizes. Near miss: preparing whatever the bounded read returned (the lower stack prepares).
    /// </summary>
    [Fact]
    public void ALowerLayersCopyIsNeverPrepared()
    {
        var big = new byte[ClassicMeshPreviewSource.MeshProbeBudget + 1];
        "v2.7"u8.CopyTo(big);
        using var upper = new MemoryGameFileSystem(@"C:\fixture\upper", ("SYNTH.3D", big));
        using var lower = new MemoryGameFileSystem(@"C:\fixture\lower", ("SYNTH.3D", BuildStack()));
        using var layered = new LayeredGameFileSystem([upper, lower]);
        var root = AssetTreeBuilder.Build(layered, "fixture", cancellationToken: TestContext.Current.CancellationToken);
        using var session = new AssetBrowseSession(layered, "fixture", @"C:\fixture", root);
        var node = Assert.Single(root.Children);
        Assert.Equal(upper.Label, node.Source);

        var prepared = ClassicMeshThumbnailSource.Prepare(session, node, TestContext.Current.CancellationToken);

        Assert.Equal(ClassicMeshTileOutcome.TooLarge, prepared.Outcome);
        Assert.Null(prepared.Scene);
        Assert.Null(prepared.Read);
        Assert.Equal(4_194_305L, prepared.Bytes);
        Assert.Equal(4_194_304L, prepared.Budget);
        Assert.Equal((0, 1), (upper.Reads, lower.Reads));
    }

    /// <summary>
    ///     Every input the drawn picture depends on moves the key: a generated texture, one byte of its pixels, a
    ///     note, the code identity, the light and the tile size. Near miss: a key over the mesh bytes alone, which
    ///     would serve a stale tile after a palette or companion change.
    /// </summary>
    [Fact]
    public void TheIdentityFollowsTheDrawnScene()
    {
        File.WriteAllBytes(Path.Combine(_root, "SYNTH.3D"), BuildStack());
        using var session = AssetBrowseSession.OpenFolder(_root);
        var node = RequireLeaf(session, "SYNTH.3D");
        var token = TestContext.Current.CancellationToken;
        var code = new Guid("0f0e0d0c-0b0a-0908-0706-050403020100");
        var light = ClassicMeshThumbnailSource.PreviewLight;
        var first = ClassicMeshThumbnailSource.Prepare(session, node, token);
        var second = ClassicMeshThumbnailSource.Prepare(session, node, token);

        var baseline = Key(first, 96, code, light);
        Assert.NotNull(baseline);
        Assert.Equal(baseline, Key(second, 96, code, light));

        Assert.NotNull(first.Scene);
        first.Scene.AddGeneratedTexture("synth/skin", DecodedTexture.FromBaseLevel(new byte[16], 2, 2, false));
        var textured = Key(first, 96, code, light);
        Assert.NotEqual(baseline, textured);

        var flipped = new byte[16];
        flipped[5] = 1;
        first.Scene.AddGeneratedTexture("synth/skin", DecodedTexture.FromBaseLevel(flipped, 2, 2, false));
        var repainted = Key(first, 96, code, light);
        Assert.NotEqual(textured, repainted);

        first.Scene.SourceNotes.Add("palette island.COL");
        Assert.NotEqual(repainted, Key(first, 96, code, light));

        Assert.NotEqual(baseline, Key(second, 96, Guid.Empty, light));
        Assert.NotEqual(baseline, Key(second, 96, code, new BethesdaViewerPreviewLightRig(Vector3.UnitZ, 0.6f, 0.4f)));
        Assert.NotEqual(baseline, Key(second, 128, code, light));

        var declined = new ClassicMeshTilePreparation(ClassicMeshTileOutcome.NotAMesh, null, null, null, 0, 0);
        Assert.Null(Key(declined, 96, code, light));

        ThumbnailCacheKey? Key(ClassicMeshTilePreparation prepared, int pixels,
            Guid identity, BethesdaViewerPreviewLightRig rig) =>
            ClassicMeshThumbnailSource.Identity(prepared, session.SourcePath, node.VirtualPath, pixels, 1.0,
                identity, rig);
    }

    /// <summary>
    ///     The preparation carries the eye its scene chooses (the synthetic triangle fronts +Y in the viewer frame, which
    ///     the default eye sees, so the default), and the eye is part of the key: the same scene from another eye is
    ///     another tile. Near miss: a key that ignores the eye, serving a v1 picture for a tile now drawn from below.
    /// </summary>
    [Fact]
    public void ThePreparationCarriesItsEyeAndTheKeyFollowsIt()
    {
        File.WriteAllBytes(Path.Combine(_root, "SYNTH.3D"), BuildStack());
        using var session = AssetBrowseSession.OpenFolder(_root);
        var node = RequireLeaf(session, "SYNTH.3D");
        var code = new Guid("0f0e0d0c-0b0a-0908-0706-050403020100");
        var light = ClassicMeshThumbnailSource.PreviewLight;
        var prepared = ClassicMeshThumbnailSource.Prepare(session, node, TestContext.Current.CancellationToken);

        Assert.NotNull(prepared.Scene);
        Assert.Equal(ClassicMeshThumbnailEye.For(prepared.Scene), prepared.Eye);
        Assert.Equal(ClassicMeshThumbnailEye.Default, prepared.Eye);
        var declined = new ClassicMeshTilePreparation(ClassicMeshTileOutcome.NotAMesh, null, null, null, 0, 0);
        Assert.Equal(ClassicMeshThumbnailEye.Default, declined.Eye);

        var fromDefault = Key(prepared);
        var fromBelow = Key(prepared with { Eye = new Vector3(1, 1, -1) });
        Assert.NotNull(fromDefault);
        Assert.NotNull(fromBelow);
        Assert.NotEqual(fromDefault, fromBelow);
        Assert.Equal("eye=(1,1,-1)", ClassicMeshThumbnailSource.EyeToken(new Vector3(1, 1, -1)));

        ThumbnailCacheKey? Key(ClassicMeshTilePreparation tile) =>
            ClassicMeshThumbnailSource.Identity(tile, session.SourcePath, node.VirtualPath, 96, 1.0, code, light);
    }

    /// <summary>Near miss: storing when the reads are null (incomplete upload) or over the stated backdrop.</summary>
    [Fact]
    public void ATileIsStoredOnlyFromTheAdmittedProfile()
    {
        Assert.True(ClassicMeshThumbnailSource.MayStore(true, false, 0));
        Assert.False(ClassicMeshThumbnailSource.MayStore(false, false, 0));
        Assert.False(ClassicMeshThumbnailSource.MayStore(true, true, 0));
        Assert.False(ClassicMeshThumbnailSource.MayStore(true, false, null));
        Assert.False(ClassicMeshThumbnailSource.MayStore(true, false, 1));
    }

    /// <summary>A reader failure shows the failure marker with its message; an unreadable entry "no preview".</summary>
    [Fact]
    public void AFailureShowsTheFailureMarker()
    {
        var failed = ClassicMeshThumbnailSource.Unprepared(
            new ClassicMeshTilePreparation(ClassicMeshTileOutcome.Failed, null, null, "boom", 10, 20));
        var empty = ClassicMeshThumbnailSource.Unprepared(
            new ClassicMeshTilePreparation(ClassicMeshTileOutcome.Failed, null, null, null, 10, 20));
        var unreadable = ClassicMeshThumbnailSource.Unprepared(
            new ClassicMeshTilePreparation(ClassicMeshTileOutcome.Unreadable, null, null, null, 10, 20));

        Assert.False(failed.Declined);
        Assert.NotNull(failed.Diagnostic);
        Assert.Equal("Model thumbnail unavailable: boom", failed.Diagnostic.Resolve(Catalog));
        Assert.False(empty.Declined);
        Assert.NotNull(empty.Diagnostic);
        Assert.Equal("No drawable geometry was resolved.", empty.Diagnostic.Resolve(Catalog));
        Assert.Same(AssetThumbnailResult.None, unreadable);
    }

    /// <summary>The three tile declines and the sixteen command texts exist in English, without a long dash.</summary>
    [Theory]
    [InlineData("AssetGallery_ClassicMesh3dfxDeclined")]
    [InlineData("AssetGallery_ClassicMeshNotRead")]
    [InlineData("AssetGallery_ClassicMeshTooLarge")]
    [InlineData("Cli_ClassicModel_Help")]
    [InlineData("Cli_ClassicModel_Source")]
    [InlineData("Cli_ClassicModel_Asset")]
    [InlineData("Cli_ClassicModel_Output")]
    [InlineData("Cli_ClassicModel_Size")]
    [InlineData("Cli_ClassicModel_Unavailable")]
    [InlineData("Cli_ClassicModel_Failure")]
    [InlineData("Cli_ClassicModel_InvalidAsset")]
    [InlineData("Cli_ClassicModel_Ambiguous")]
    [InlineData("Cli_ClassicModel_NotFound")]
    [InlineData("Cli_ClassicModel_InvalidSize")]
    [InlineData("Cli_ClassicModel_InvalidOutput")]
    [InlineData("Cli_ClassicModel_Complete")]
    [InlineData("Cli_ClassicModel_Note")]
    [InlineData("Cli_ClassicModel_Provenance")]
    [InlineData("Cli_ClassicModel_Unreadable")]
    public void TheTileWordsExistInEnglish(string key)
    {
        Assert.True(EnglishResources.All.ContainsKey(key), key + " is missing");
        var value = EnglishResources.All[key];
        Assert.False(string.IsNullOrWhiteSpace(value));
        Assert.DoesNotContain(char.ConvertFromUtf32(0x2014), value, StringComparison.Ordinal);
        Assert.DoesNotContain(char.ConvertFromUtf32(0x2013), value, StringComparison.Ordinal);
    }

    /// <summary>
    ///     A two-frame WIDE stack of one triangle (ClassicMeshPreviewSourceNotesTests.BuildStack, copied): wide, so the
    ///     same bytes also parse as a .3D; frame 1 is the keyframe moved by 1,000 units, so the readings differ.
    /// </summary>
    private static byte[] BuildStack()
    {
        var builder = new Redguard3DcTestStackBuilder("v2.6", wide: true);
        var a = builder.AddPoint(0, 0, 0);
        var b = builder.AddPoint(256, 0, 0);
        var c = builder.AddPoint(0, 256, 0);
        builder.AddPlane(0x1234, [(a, (short)0, (short)0), (b, (short)16, (short)0), (c, (short)0, (short)16)]);
        builder.AddFrame([(1000, 1000, 1000), (1256, 1000, 1000), (1000, 1256, 1000)]);
        return builder.Build();
    }

    private static AssetNode RequireLeaf(AssetBrowseSession session, string name)
    {
        var node = session.Root.Children.FirstOrDefault(n =>
            n.Kind != AssetNodeKind.Folder && n.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        Assert.NotNull(node);
        return node;
    }
}
