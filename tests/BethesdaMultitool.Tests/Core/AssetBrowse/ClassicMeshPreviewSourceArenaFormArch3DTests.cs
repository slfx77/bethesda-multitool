using BethesdaMultitool.CLI.Commands.Render;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Textures;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Modeling;
using BethesdaMultitool.Tests.Core.Formats.Daggerfall;
using BethesdaMultitool.Tests.Core.Modeling.Xngine;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     DF1995-TEXTURES T1 and T2: the mesh pane's route (<see cref="ClassicMeshPreviewSource.TryLoad" />) and the gallery
///     tile's and <c>render classic-model</c>'s preparation (<see cref="ClassicMeshThumbnailSource.Prepare" />, the body
///     both run) for a record of the 1995 Daggerfall demos' Arena-form ARCH3D.BSA, opened as an archive with no install
///     around it (the demos ship no MAPS.BSA, so no install is recognized). The record's container facts
///     (<see cref="ClassicContainerKind.ArenaFormArch3D" />) send it to Daggerfall's load at the facts' object id, so
///     FALL.EXE's plane rule applies, and its textures are drawn through the PAL.RAW beside the archive, the scene saying
///     so, because the demos ship no ART_PAL.COL.
///     <para>
///         Near miss in every drawing test: today's route took such a record to the no-install route (the reference rule
///         at id 0, untextured, <see cref="ClassicMeshPreviewSource.NoInstallNote" />), so the assertions on the
///         textures, the notes and the UVs fail there. Controls: ART_PAL.COL wins when present and adds no palette note;
///         a PAL.PAL alone is never read and the note names both palettes; an Arena-form archive under another name and a
///         loose record beside the same TEXTURE file and PAL.RAW keep the no-install route.
///     </para>
///     <para>
///         Synthetic files only, written by helpers that share no code with the readers: the archive in the demos' layout
///         (<see cref="DaggerfallSoundFileTests.ArenaFormArchive" />), meshes from <see cref="XnGineTestMeshBuilder" />
///         (<see cref="XnGineTextureTestSupport.DaggerfallTileMesh" />, <see cref="DaggerfallPlaneFixtures.Record21818" />),
///         TEXTURE.042 and the palettes from <see cref="XnGineTestTextureBuilder" />; the expected colors are PAL.RAW's
///         entries widened by an independent restatement of bit replication (<see cref="XnGineTextureTestSupport.Expand6" />).
///     </para>
/// </summary>
public sealed class ClassicMeshPreviewSourceArenaFormArch3DTests : IDisposable
{
    /// <summary>21818's kept square corners as viewer texel UVs under FALL.EXE's rule (no texture: scale 1).</summary>
    private static readonly string[] ProgramUvs = ["1088,64", "832,-64", "960,-64", "960,64"];

    /// <summary>The single note a mesh drawn by the no-install route carries.</summary>
    private static readonly string[] NoInstallNotes = [ClassicMeshPreviewSource.NoInstallNote];

    /// <summary>TEXTURE.042 record 0's eight indices (4 x 2), no index 0 (the mesh route keeps index 0 opaque anyway).</summary>
    private static readonly byte[] Indices = [1, 2, 3, 63, 250, 251, 252, 253];

    /// <summary>A 6-bit PAL.RAW whose entry i is (i &amp; 63, 5i &amp; 63, 63 - (i &amp; 63)).</summary>
    private static readonly byte[] PalRaw =
        XnGineTestTextureBuilder.Rgb768(static i => ((byte)(i & 63), (byte)((i * 5) & 63), (byte)(63 - (i & 63))));

    /// <summary>A full-range palette whose entry i is (i, 255 - i, 7i mod 256), far from <see cref="PalRaw" />.</summary>
    private static readonly byte[] ArtPalette =
        XnGineTestTextureBuilder.Rgb768(static i => ((byte)i, (byte)(255 - i), (byte)(i * 7)));

    private readonly string _root = Directory.CreateTempSubdirectory("bmt-df95-textures-").FullName;

    /// <inheritdoc />
    public void Dispose()
    {
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
            // A leftover temporary directory is harmless; the test result stands.
        }
    }

    /// <summary>
    ///     T1: record <c>41001XXX.3D</c> of an Arena-form ARCH3D.BSA beside TEXTURE.042 and PAL.RAW is Daggerfall's: its
    ///     facts give id 41001, its plane's TEXTURE.042 record 0 is drawn through PAL.RAW (each texel PAL.RAW's entry,
    ///     bit-replicated), and the notes are exactly the PAL.RAW note: no no-install note, no "object id unknown" (the id
    ///     comes from the facts, not the stored name). Near miss, the base: the no-install route, untextured, with
    ///     <see cref="ClassicMeshPreviewSource.NoInstallNote" />.
    /// </summary>
    [Fact]
    public void AnArenaFormArch3DRecord_TakesDaggerfallsRoute_AndIsTexturedThroughPalRaw()
    {
        var arena2 = WriteArena2("demo", "ARCH3D.BSA", ("PAL.RAW", PalRaw));
        using var session = AssetBrowseSession.OpenArchive(Path.Combine(arena2, "ARCH3D.BSA"),
            cancellationToken: TestContext.Current.CancellationToken);
        var node = RequireLeaf(session, "41001XXX.3D");

        var facts = ClassicMeshPreviewSource.ArenaFormArch3DRecord(session, node);
        Assert.NotNull(facts);
        Assert.Equal(ClassicContainerKind.ArenaFormArch3D, facts.Kind);
        Assert.Equal(41001u, facts.EntryId);
        Assert.Equal("41001XXX.3D", facts.EntryName);
        Assert.False(ClassicMeshPreviewSource.IsNumberedXnGineBsaRecord(session, node));

        var scene = ClassicMeshPreviewSource.TryLoad(session, node, TestContext.Current.CancellationToken);

        Assert.NotNull(scene);
        Assert.Equal(new[] { ClassicMeshPreviewSource.DaggerfallPalRawNote(arena2) }, scene.SourceNotes);
        var path = DaggerfallMeshTextureSource.TexturePathFor(42, 0);
        Assert.Equal("daggerfall/texture/042/0", path);
        var texture = Assert.Single(scene.GeneratedTextures);
        Assert.Equal(NifTexturePathUtility.Normalize(path), texture.Key);
        Assert.Equal((4, 2), (texture.Value.Width, texture.Value.Height));
        Assert.Equal(ExpectedRgba(PalRaw, sixBit: true), texture.Value.Pixels);
        Assert.Equal(path, Assert.Single(scene.MeshParts).Submesh.DiffuseTexturePath);
    }

    /// <summary>
    ///     T1, the plane rule: record <c>21818GDN.3D</c> (21818's retail plane) is drawn by FALL.EXE's rule, corner 1 at
    ///     texel u 1088 (the kept corners 1088, 960, 832, 960 by 64, 64, -64, -64); TEXTURE.031 is absent, so its one
    ///     material is untextured and the scene says so after the PAL.RAW note. Near miss, the base: the no-install route
    ///     (the reference rule at id 0) puts corner 1 at texel (64, 64).
    /// </summary>
    [Fact]
    public void AnArenaFormArch3DRecord_TakesFallExesPlaneRule()
    {
        var arena2 = WriteArena2("plane", "ARCH3D.BSA", ("PAL.RAW", PalRaw));
        using var session = AssetBrowseSession.OpenArchive(Path.Combine(arena2, "ARCH3D.BSA"),
            cancellationToken: TestContext.Current.CancellationToken);
        var node = RequireLeaf(session, "21818GDN.3D");

        var scene = ClassicMeshPreviewSource.TryLoad(session, node, TestContext.Current.CancellationToken);

        Assert.NotNull(scene);
        Assert.Equal(ProgramUvs, UvPairs(scene));
        Assert.DoesNotContain("64,64", UvPairs(scene));
        Assert.Equal(
            new[]
            {
                ClassicMeshPreviewSource.DaggerfallPalRawNote(arena2),
                "1 of 1 material(s) untextured: no record for them in TEXTURE.nnn in " + arena2
            },
            scene.SourceNotes);
    }

    /// <summary>
    ///     DF-DEMO-DETECT S3: the same archive inside a folder the classic locator now detects as Daggerfall (FALL.EXE
    ///     beside an ARENA2 holding TEXT.RSC and no MAPS.BSA, the 1995 demos' shape) takes the Daggerfall arm, which
    ///     passes the container facts' object id: <c>41001XXX.3D</c> is drawn through PAL.RAW with exactly the PAL.RAW
    ///     note and <c>21818GDN.3D</c> keeps FALL.EXE's plane rule at id 21818 with the PAL.RAW note and its untextured
    ///     note. Near miss: the Daggerfall arm without the facts' id reads both records as id 0 and adds an "object id
    ///     unknown" note first, so the exact note lists fail.
    /// </summary>
    [Fact]
    public void InsideADetected1995Install_TheRecordKeepsItsObjectId()
    {
        var arena2 = WriteArena2("detected", "ARCH3D.BSA", ("PAL.RAW", PalRaw));
        File.WriteAllBytes(Path.Combine(arena2, "TEXT.RSC"), [0, 0, 0, 0]);
        File.WriteAllBytes(Path.Combine(Path.GetDirectoryName(arena2)!, "FALL.EXE"), "MZ"u8.ToArray());
        var archive = Path.Combine(arena2, "ARCH3D.BSA");
        Assert.Equal(BethesdaGame.Daggerfall, ClassicGameLocator.DetectRootForFile(archive)?.Profile.Game);
        using var session = AssetBrowseSession.OpenArchive(archive,
            cancellationToken: TestContext.Current.CancellationToken);

        var textured = ClassicMeshPreviewSource.TryLoad(session, RequireLeaf(session, "41001XXX.3D"),
            TestContext.Current.CancellationToken);
        var plane = ClassicMeshPreviewSource.TryLoad(session, RequireLeaf(session, "21818GDN.3D"),
            TestContext.Current.CancellationToken);

        Assert.NotNull(textured);
        Assert.Equal(new[] { ClassicMeshPreviewSource.DaggerfallPalRawNote(arena2) }, textured.SourceNotes);
        Assert.Equal(ExpectedRgba(PalRaw, sixBit: true), Assert.Single(textured.GeneratedTextures).Value.Pixels);
        Assert.NotNull(plane);
        Assert.Equal(ProgramUvs, UvPairs(plane));
        Assert.Equal(
            new[]
            {
                ClassicMeshPreviewSource.DaggerfallPalRawNote(arena2),
                "1 of 1 material(s) untextured: no record for them in TEXTURE.nnn in " + arena2
            },
            plane.SourceNotes);
    }

    /// <summary>
    ///     Control: with ART_PAL.COL beside the archive as well, ART_PAL.COL draws the record (its full-range entries), as
    ///     every other Daggerfall build is drawn, and the scene carries no palette note. Fails on the base too (the
    ///     no-install route draws nothing there), so it also pins the route.
    /// </summary>
    [Fact]
    public void ArtPalCol_WinsWhenPresent_AndAddsNoNote()
    {
        var arena2 = WriteArena2("both", "ARCH3D.BSA", ("PAL.RAW", PalRaw),
            ("ART_PAL.COL", XnGineTestTextureBuilder.ColFile(ArtPalette)));
        using var session = AssetBrowseSession.OpenArchive(Path.Combine(arena2, "ARCH3D.BSA"),
            cancellationToken: TestContext.Current.CancellationToken);

        var scene = ClassicMeshPreviewSource.TryLoad(session, RequireLeaf(session, "41001XXX.3D"),
            TestContext.Current.CancellationToken);

        Assert.NotNull(scene);
        Assert.Empty(scene.SourceNotes);
        Assert.Equal(ExpectedRgba(ArtPalette, sixBit: false), Assert.Single(scene.GeneratedTextures).Value.Pixels);
    }

    /// <summary>
    ///     Control: a PAL.PAL alone (a valid 776-byte COL file, the palette no demo executable names) is never read; the
    ///     record is drawn bare with the note that names both palettes it looked for. Near miss, the base: the no-install
    ///     note, which names neither.
    /// </summary>
    [Fact]
    public void APalPalAlone_IsNeverRead_AndTheNoteNamesBothPalettes()
    {
        var arena2 = WriteArena2("palpal", "ARCH3D.BSA", ("PAL.PAL", XnGineTestTextureBuilder.ColFile(ArtPalette)));
        using var session = AssetBrowseSession.OpenArchive(Path.Combine(arena2, "ARCH3D.BSA"),
            cancellationToken: TestContext.Current.CancellationToken);

        var scene = ClassicMeshPreviewSource.TryLoad(session, RequireLeaf(session, "41001XXX.3D"),
            TestContext.Current.CancellationToken);

        Assert.NotNull(scene);
        Assert.Empty(scene.GeneratedTextures);
        var note = Assert.Single(scene.SourceNotes);
        Assert.Equal(ClassicMeshPreviewSource.DaggerfallCompanionsAbsentNote(arena2), note);
        Assert.Contains("ART_PAL.COL", note, StringComparison.Ordinal);
        Assert.Contains("PAL.RAW", note, StringComparison.Ordinal);
        Assert.DoesNotContain("PAL.PAL", note, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Control: the same Arena-form archive under another name (GLOBAL.BSA, Arena's) answers no container facts, and a
    ///     loose copy of the record (a loose file has no container) beside the same TEXTURE.042 and PAL.RAW keeps today's
    ///     no-install route: id 0, untextured, the no-install note. Passes on the base by design: it pins that the new
    ///     route is the container's, never a name or a palette beside the file.
    /// </summary>
    [Fact]
    public void AnotherArchiveName_AndALooseRecord_KeepTheNoInstallRoute()
    {
        var global = WriteArena2("global", "GLOBAL.BSA", ("PAL.RAW", PalRaw));
        using (var session = AssetBrowseSession.OpenArchive(Path.Combine(global, "GLOBAL.BSA"),
                   cancellationToken: TestContext.Current.CancellationToken))
        {
            var node = RequireLeaf(session, "41001XXX.3D");
            Assert.Null(ClassicMeshPreviewSource.ArenaFormArch3DRecord(session, node));
            var scene = ClassicMeshPreviewSource.TryLoad(session, node, TestContext.Current.CancellationToken);
            Assert.NotNull(scene);
            Assert.Equal(NoInstallNotes, scene.SourceNotes);
            Assert.Empty(scene.GeneratedTextures);
        }

        var loose = Directory.CreateDirectory(Path.Combine(_root, "loose")).FullName;
        File.WriteAllBytes(Path.Combine(loose, "41001XXX.3D"), TexturedRecord());
        File.WriteAllBytes(Path.Combine(loose, "TEXTURE.042"), Texture042());
        File.WriteAllBytes(Path.Combine(loose, "PAL.RAW"), PalRaw);
        using (var session = AssetBrowseSession.OpenFolder(loose))
        {
            var node = RequireLeaf(session, "41001XXX.3D");
            Assert.Null(ClassicMeshPreviewSource.ArenaFormArch3DRecord(session, node));
            var scene = ClassicMeshPreviewSource.TryLoad(session, node, TestContext.Current.CancellationToken);
            Assert.NotNull(scene);
            Assert.Equal(NoInstallNotes, scene.SourceNotes);
            Assert.Empty(scene.GeneratedTextures);
        }
    }

    /// <summary>
    ///     T2: the gallery tile's preparation and <c>render classic-model</c>'s (the runner opens the archive with the
    ///     content sniff, selects the record by <see cref="ClassicModelCaptureCommand.SelectAsset" /> and prepares it by
    ///     <see cref="ClassicMeshThumbnailSource.Prepare" />, then only captures) give the preview's own textured scene:
    ///     prepared, the same notes (the PAL.RAW note), the same generated texture and pixels. Near miss, the base: the
    ///     prepared scene is the no-install one, untextured.
    /// </summary>
    [Fact]
    public void TheTileAndTheCommandLine_PrepareThePreviewsTexturedScene()
    {
        var arena2 = WriteArena2("tile", "ARCH3D.BSA", ("PAL.RAW", PalRaw));
        var token = TestContext.Current.CancellationToken;
        using var session = AssetBrowseSession.OpenArchive(Path.Combine(arena2, "ARCH3D.BSA"), sniffContent: true,
            cancellationToken: token);
        var node = ClassicModelCaptureCommand.SelectAsset(session.Root, "41001XXX.3D", token);
        Assert.True(ClassicMeshThumbnailSource.IsCandidate(node));

        var prepared = ClassicMeshThumbnailSource.Prepare(session, node, token);
        var preview = ClassicMeshPreviewSource.TryLoad(session, node, token);

        Assert.Equal(ClassicMeshTileOutcome.Prepared, prepared.Outcome);
        Assert.NotNull(prepared.Scene);
        Assert.NotNull(preview);
        Assert.Equal(new[] { ClassicMeshPreviewSource.DaggerfallPalRawNote(arena2) }, prepared.Scene.SourceNotes);
        Assert.Equal(preview.SourceNotes, prepared.Scene.SourceNotes);
        var tileTexture = Assert.Single(prepared.Scene.GeneratedTextures);
        Assert.Equal(Assert.Single(preview.GeneratedTextures).Key, tileTexture.Key);
        Assert.Equal(ExpectedRgba(PalRaw, sixBit: true), tileTexture.Value.Pixels);
    }

    /// <summary>
    ///     A folder <paramref name="name" /> holding an Arena-form archive <paramref name="archiveName" /> (records
    ///     <c>21818GDN.3D</c>, then <c>41001XXX.3D</c>), TEXTURE.042 and the given palette files. Returns the folder.
    /// </summary>
    private string WriteArena2(string name, string archiveName, params (string Name, byte[] Bytes)[] palettes)
    {
        var folder = Directory.CreateDirectory(Path.Combine(_root, name, "ARENA2")).FullName;
        File.WriteAllBytes(Path.Combine(folder, archiveName), DaggerfallSoundFileTests.ArenaFormArchive(
            ("21818GDN.3D", DaggerfallPlaneFixtures.Record21818(), 0),
            ("41001XXX.3D", TexturedRecord(), 0)));
        File.WriteAllBytes(Path.Combine(folder, "TEXTURE.042"), Texture042());
        foreach (var (file, bytes) in palettes)
        {
            File.WriteAllBytes(Path.Combine(folder, file), bytes);
        }

        return folder;
    }

    /// <summary>One Daggerfall-sized textured square (8-byte plane headers): TEXTURE.042 record 0.</summary>
    private static byte[] TexturedRecord()
    {
        return XnGineTextureTestSupport.DaggerfallTileMesh(XnGineTestTextureBuilder.Key(42, 0));
    }

    /// <summary>TEXTURE.042: record 0, single-frame, 4 x 2, <see cref="Indices" />.</summary>
    private static byte[] Texture042()
    {
        return XnGineTestTextureBuilder.TextureFile("Test Set",
            new XnGineTestTextureBuilder.TextureRecord(4, 2, [Indices])).Bytes;
    }

    /// <summary>
    ///     <see cref="Indices" /> as opaque RGBA through <paramref name="rgb768" />: a 6-bit palette's components widened by
    ///     the restated bit replication, a full-range palette's as stored.
    /// </summary>
    private static byte[] ExpectedRgba(byte[] rgb768, bool sixBit)
    {
        var rgba = new byte[Indices.Length * 4];
        for (var i = 0; i < Indices.Length; i++)
        {
            for (var c = 0; c < 3; c++)
            {
                var stored = rgb768[Indices[i] * 3 + c];
                rgba[i * 4 + c] = sixBit ? XnGineTextureTestSupport.Expand6(stored) : stored;
            }

            rgba[i * 4 + 3] = 255;
        }

        return rgba;
    }

    /// <summary>Every part's UV pairs as "u,v" strings, sorted (the decomposer owns the corner order).</summary>
    private static string[] UvPairs(BethesdaViewerScene scene)
    {
        var uvs = scene.MeshParts.SelectMany(static part => part.Submesh.UVs ?? []).ToArray();
        return [.. Enumerable.Range(0, uvs.Length / 2)
            .Select(i => FormattableString.Invariant($"{uvs[2 * i]},{uvs[2 * i + 1]}"))
            .Order(StringComparer.Ordinal)];
    }

    private static AssetNode RequireLeaf(AssetBrowseSession session, string name)
    {
        var node = session.Root.Children.FirstOrDefault(n =>
            n.Kind != AssetNodeKind.Folder && n.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        Assert.NotNull(node);
        return node;
    }
}
