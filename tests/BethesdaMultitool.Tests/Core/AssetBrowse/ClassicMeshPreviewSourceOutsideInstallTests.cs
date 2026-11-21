using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Textures;
using BethesdaMultitool.Core.Formats.Xngine.Mesh;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Modeling;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     BS-LOOSE-3D-LAYOUT: the mesh pane's route (<see cref="ClassicMeshPreviewSource.TryLoad" />, the body the gallery
///     tile runs too) for a Battlespire record whose session names no install: a session opened on the folder ABOVE an
///     install, a folder holding a lone <c>.3D</c>, and a mesh archive copied out of the game. The XnGine game identity
///     decides there (<see cref="ClassicMeshPreviewSource.IdentifyOutsideInstall" />): the container, the install
///     around the node's own file, then the record's bytes; a record that walks only with 10-byte plane headers is
///     Battlespire.
///     <para>
///         Near miss in every drawing test: today's route read such a record with 8-byte plane headers
///         (<c>LoadWithoutInstall</c>), whose parse throws on these records, so the pane showed nothing; each test
///         reproduces that parse and sees it throw. Controls: an 8-byte record at the same place keeps the no-install
///         route, and the location and the container each decide a record the content alone cannot.
///     </para>
///     <para>
///         Synthetic files only: records from <see cref="XnGineTestMeshBuilder" />, a <c>BSI.BSA</c> holding one 2 x 2
///         <c>WALL35.BSI</c> (<see cref="XnGineTestTextureBuilder" />), archives from
///         <see cref="ClassicContainerFixture" />. An install is the profile's two markers, <c>GAMEDATA\3D.BS6</c> and
///         <c>GAMEDATA\BSI.BSA</c>, under a folder named Battlespire.
///     </para>
/// </summary>
public sealed class ClassicMeshPreviewSourceOutsideInstallTests : IDisposable
{
    /// <summary>
    ///     A Battlespire solid-color plane key (0xFFFF high word); its viewer path names the low word over two.
    /// </summary>
    private const uint ColorKey = 0xFFFF_7FFE;

    /// <summary>The viewer path of <see cref="ColorKey" />.</summary>
    private const string ColorPath = "battlespire/color/3fff";

    /// <summary>The viewer path of the <c>wall35</c> key.</summary>
    private const string WallPath = "battlespire/bsi/wall35";

    /// <summary>The one 2 x 2 frame of the WALL35.BSI fixture, as palette indices.</summary>
    private static readonly byte[] WallPixels = [0, 1, 2, 3];

    /// <summary>The bytes of the 3D.BS6 marker file: the locator reads only that it exists.</summary>
    private static readonly byte[] MarkerBytes = [0];

    private readonly ClassicContainerFixture _containers = new();
    private readonly string _root = Directory.CreateTempSubdirectory("bmt-bs-outside-install-").FullName;

    public void Dispose()
    {
        _containers.Dispose();
        Directory.Delete(_root, recursive: true);
    }

    /// <summary>
    ///     The reported case: the session is the folder above the install, so no install is recognized around the
    ///     source, and the node is GAMEDATA\PLANK.3D. The record is drawn with Battlespire's layout, textured through
    ///     the BSI.BSA beside its own file (the 2 x 2 WALL35.BSI), with no no-install note.
    /// </summary>
    [Fact]
    public void AMeshUnderAnInstallOpenedFromAbove_IsDrawnWithBattlespiresLayout_TexturedBesideItsFile()
    {
        var mesh = SquareRecord(XnGineTestTextureBuilder.BattlespireKey("wall35"));
        WriteInstall("PLANK.3D", mesh);
        using var session = AssetBrowseSession.OpenFolder(_root);
        var node = RequireLeaf(session.Root, "PLANK.3D");
        Assert.Throws<InvalidDataException>(() => XnGineMesh.Parse(mesh, 0, XnGineMeshLayout.Daggerfall));

        var scene = ClassicMeshPreviewSource.TryLoad(session, node, TestContext.Current.CancellationToken);

        Assert.NotNull(scene);
        Assert.DoesNotContain(ClassicMeshPreviewSource.NoInstallNote, scene.SourceNotes);
        Assert.Equal(WallPath, Assert.Single(scene.MeshParts).Submesh.DiffuseTexturePath);
        var texture = Assert.Contains(NifTexturePathUtility.Normalize(WallPath), scene.GeneratedTextures);
        Assert.Equal((2, 2), (texture.Width, texture.Height));
    }

    /// <summary>
    ///     A mesh in a subfolder of the install (GAMEDATA\SUB\PLANK.3D, Explore opened above the install) reads
    ///     BSI.BSA from the install's GAMEDATA, not from its own folder. Near miss: the mesh's own folder, which holds
    ///     no BSI.BSA, so its wall35 plane would be drawn bare.
    /// </summary>
    [Fact]
    public void AMeshInASubfolderOfTheInstall_IsTexturedFromTheInstallsGameData()
    {
        var path = WriteInstall(Path.Combine("SUB", "PLANK.3D"),
            SquareRecord(XnGineTestTextureBuilder.BattlespireKey("wall35")));
        var ownFolder = Path.GetDirectoryName(path)!;
        Assert.False(File.Exists(Path.Combine(ownFolder, "BSI.BSA")));
        Assert.Equal(Path.GetDirectoryName(ownFolder),
            ClassicMeshPreviewSource.BattlespireTextureDirectory(ClassicModelInstall.Detect(path), path));
        Assert.Equal(ownFolder, ClassicMeshPreviewSource.BattlespireTextureDirectory(null, path));
        using var session = AssetBrowseSession.OpenFolder(_root);
        var node = RequireLeaf(session.Root, "PLANK.3D");

        var scene = ClassicMeshPreviewSource.TryLoad(session, node, TestContext.Current.CancellationToken);

        Assert.NotNull(scene);
        Assert.Equal(WallPath, Assert.Single(scene.MeshParts).Submesh.DiffuseTexturePath);
        Assert.Contains(NifTexturePathUtility.Normalize(WallPath), scene.GeneratedTextures);
    }

    /// <summary>
    ///     A lone .3D in a plain folder: no install and no container, so the record's own bytes decide (they walk only
    ///     with 10-byte plane headers). Its solid-color plane is drawn as Battlespire draws one.
    /// </summary>
    [Fact]
    public void ALoneBattlespireFile_IsDrawnWithBattlespiresLayout()
    {
        var mesh = SquareRecord(ColorKey);
        var folder = Directory.CreateDirectory(Path.Combine(_root, "lone")).FullName;
        File.WriteAllBytes(Path.Combine(folder, "PLANK.3D"), mesh);
        using var session = AssetBrowseSession.OpenFolder(folder);
        var node = RequireLeaf(session.Root, "PLANK.3D");
        Assert.Throws<InvalidDataException>(() => XnGineMesh.Parse(mesh, 0, XnGineMeshLayout.Daggerfall));

        var scene = ClassicMeshPreviewSource.TryLoad(session, node, TestContext.Current.CancellationToken);

        Assert.NotNull(scene);
        Assert.DoesNotContain(ClassicMeshPreviewSource.NoInstallNote, scene.SourceNotes);
        Assert.Equal(ColorPath, Assert.Single(scene.MeshParts).Submesh.DiffuseTexturePath);
        Assert.Contains(NifTexturePathUtility.Normalize(ColorPath), scene.GeneratedTextures);
    }

    /// <summary>
    ///     A mesh archive copied out of the game (named, LZSS entries): its entry is drawn with Battlespire's layout.
    /// </summary>
    [Fact]
    public void AnEntryOfAMeshArchiveOutsideTheInstall_IsDrawnWithBattlespiresLayout()
    {
        var mesh = SquareRecord(ColorKey);
        var archive = _containers.WriteNamedBsa(("PLANK.3D", mesh, true));
        using var session = AssetBrowseSession.OpenArchive(archive);
        var node = RequireLeaf(session.Root, "PLANK.3D");
        Assert.Throws<InvalidDataException>(() => XnGineMesh.Parse(mesh, 0, XnGineMeshLayout.Daggerfall));

        var scene = ClassicMeshPreviewSource.TryLoad(session, node, TestContext.Current.CancellationToken);

        Assert.NotNull(scene);
        Assert.Equal(ColorPath, Assert.Single(scene.MeshParts).Submesh.DiffuseTexturePath);
    }

    /// <summary>
    ///     The thumbnail tile prepares the pane's own scene for the same node (one route), so the tile is drawn too.
    ///     Near miss: today the preparation failed with the 8-byte parse's message.
    /// </summary>
    [Fact]
    public void TheGalleryTile_PreparesThePanesScene()
    {
        WriteInstall("PLANK.3D", SquareRecord(XnGineTestTextureBuilder.BattlespireKey("wall35")));
        using var session = AssetBrowseSession.OpenFolder(_root);
        var node = RequireLeaf(session.Root, "PLANK.3D");

        var prepared = ClassicMeshThumbnailSource.Prepare(session, node, TestContext.Current.CancellationToken);

        Assert.Equal(ClassicMeshTileOutcome.Prepared, prepared.Outcome);
        Assert.NotNull(prepared.Scene);
        Assert.Equal(WallPath, Assert.Single(prepared.Scene.MeshParts).Submesh.DiffuseTexturePath);
    }

    /// <summary>
    ///     Control: an 8-byte record at the same place keeps the no-install route. The install says Battlespire, but
    ///     the record does not walk with Battlespire's plane headers, so that step is refuted and the content leaves
    ///     the game open (8-byte headers, header +20 = 0): drawn by the 8-byte parse with the no-install note, as
    ///     before.
    /// </summary>
    [Fact]
    public void AnEightByteRecordUnderTheInstall_KeepsTheNoInstallRoute()
    {
        WriteInstall("PLANK.3D", XnGineTestMeshBuilder.EightByteRecord());
        using var session = AssetBrowseSession.OpenFolder(_root);
        var node = RequireLeaf(session.Root, "PLANK.3D");

        var scene = ClassicMeshPreviewSource.TryLoad(session, node, TestContext.Current.CancellationToken);

        Assert.NotNull(scene);
        Assert.Contains(ClassicMeshPreviewSource.NoInstallNote, scene.SourceNotes);
        Assert.Null(Assert.Single(scene.MeshParts).Submesh.DiffuseTexturePath);
    }

    /// <summary>
    ///     The location decides a record the content cannot (it walks with both plane-header sizes, as 20 ARCH3D
    ///     records do): under a Battlespire install it is Battlespire; the same bytes in a plain folder stay undecided.
    ///     Near miss: identifying by the content alone.
    /// </summary>
    [Fact]
    public void TheInstallAroundTheFile_DecidesARecordThatWalksBothWays()
    {
        var bytes = XnGineTestMeshBuilder.BothWaysRecord();
        var inside = WriteInstall("BOTH.3D", bytes);
        var outside = Path.Combine(Directory.CreateDirectory(Path.Combine(_root, "plain")).FullName, "BOTH.3D");
        File.WriteAllBytes(outside, bytes);

        Assert.Equal(BethesdaGame.Battlespire, ClassicMeshPreviewSource.IdentifyOutsideInstall(null, inside, bytes));
        Assert.Equal(BethesdaGame.Unknown, ClassicMeshPreviewSource.IdentifyOutsideInstall(null, outside, bytes));
        Assert.Equal(BethesdaGame.Unknown, ClassicMeshPreviewSource.IdentifyOutsideInstall(null, null, bytes));
    }

    /// <summary>
    ///     The container decides it too: a named archive with LZSS entries is Battlespire's; the same record in a named
    ///     archive without LZSS entries answers nothing, and the record stays undecided.
    /// </summary>
    [Fact]
    public void TheContainer_DecidesARecordThatWalksBothWays()
    {
        var bytes = XnGineTestMeshBuilder.BothWaysRecord();

        Assert.Equal(BethesdaGame.Battlespire, IdentifyInArchive(bytes, compressed: true));
        Assert.Equal(BethesdaGame.Unknown, IdentifyInArchive(bytes, compressed: false));
    }

    /// <summary>The identity of the record as the only entry of a named archive opened outside any install.</summary>
    private BethesdaGame IdentifyInArchive(byte[] bytes, bool compressed)
    {
        using var session = AssetBrowseSession.OpenArchive(_containers.WriteNamedBsa(("BOTH.3D", bytes, compressed)));
        var node = RequireLeaf(session.Root, "BOTH.3D");
        var container = ClassicContainerFacts.TryDescribe(session.FileSystem, node.VirtualPath);
        Assert.NotNull(container);
        return ClassicMeshPreviewSource.IdentifyOutsideInstall(container, null, bytes);
    }

    /// <summary>
    ///     Writes a synthetic install under the root (Battlespire\GAMEDATA with the profile's two markers, BSI.BSA
    ///     holding WALL35.BSI) and the mesh into its GAMEDATA; returns the mesh's path.
    /// </summary>
    private string WriteInstall(string fileName, byte[] mesh)
    {
        var gameData = Directory.CreateDirectory(Path.Combine(_root, "Battlespire", "GAMEDATA")).FullName;
        File.WriteAllBytes(Path.Combine(gameData, "3D.BS6"), MarkerBytes);
        var palette = Enumerable.Range(0, 768).Select(static value => (byte)(value % 64)).ToArray();
        var highColor = Enumerable.Range(0, 256).Select(static value => (byte)((value * 37) & 0xFE)).ToArray();
        var texture = XnGineTestTextureBuilder.Bsi(false,
            new XnGineTestTextureBuilder.BsiImage(2, 2, [WallPixels], palette, highColor, null));
        File.Copy(_containers.WriteNamedBsa(("WALL35.BSI", texture, false)), Path.Combine(gameData, "BSI.BSA"),
            overwrite: true);
        var path = Path.Combine(gameData, fileName);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, mesh);
        return path;
    }

    /// <summary>
    ///     A unit square with one 4-corner plane under 10-byte plane headers. Read with 8-byte headers its second
    ///     corner lands on bytes that address point 65,536 of 4, so the 8-byte walk fails at plane 0.
    /// </summary>
    private static byte[] SquareRecord(uint textureKey)
    {
        var builder = new XnGineTestMeshBuilder("v2.7", 10) { Radius = 362 };
        builder.AddPoint(0, 0, 0);
        builder.AddPoint(256, 0, 0);
        builder.AddPoint(256, 0, 256);
        builder.AddPoint(0, 0, 256);
        return builder.AddPlane(textureKey, [(0, 0, 0), (1, 1024, 0), (2, 1024, 1024), (3, 0, 1024)]).Build();
    }

    /// <summary>The first leaf named <paramref name="name" /> anywhere under <paramref name="folder" />.</summary>
    private static AssetNode RequireLeaf(AssetNode folder, string name)
    {
        var found = Find(folder, name);
        Assert.NotNull(found);
        return found;
    }

    private static AssetNode? Find(AssetNode folder, string name)
    {
        foreach (var child in folder.Children)
        {
            if (child.Kind != AssetNodeKind.Folder && child.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
            {
                return child;
            }

            if (child.Kind == AssetNodeKind.Folder && Find(child, name) is { } nested)
            {
                return nested;
            }
        }

        return null;
    }
}
