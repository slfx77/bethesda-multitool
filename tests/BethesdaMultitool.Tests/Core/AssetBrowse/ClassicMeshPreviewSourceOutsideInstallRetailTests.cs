using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Xngine.Mesh;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     Opt-in (<c>RUN_BUCKET_B=1</c>) BS-LOOSE-3D-LAYOUT checks on the Steam install's GAMEDATA, what the synthetic
///     <see cref="ClassicMeshPreviewSourceOutsideInstallTests" /> cannot pin: that the retail loose meshes are
///     Battlespire by their own bytes alone, with no container and no install around them, and that a retail mesh
///     copied out of the install is drawn with the geometry the install's own session draws.
///     <para>
///         The figures were measured outside this code (TestOutput/matrix-plan-20261116/BS-LOOSE-3D-LAYOUT/tools, a
///         Python walk with its own BSA and LZSS readers, 2026-11-20): all 245 loose GAMEDATA .3D files, all 2,115
///         3D.BS6 meshes and 2,395 of 2,400 3D.BSA entries (the other five walk neither way) walk only with 10-byte
///         plane headers; all 10,251 ARCH3D records and all 52 Redguard loose .3D files walk with 8-byte headers.
///     </para>
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", BucketBTestGuard.Category)]
public sealed class ClassicMeshPreviewSourceOutsideInstallRetailTests : IDisposable
{
    private readonly string _scratch = Directory.CreateTempSubdirectory("bmt-bs-outside-retail-").FullName;

    public void Dispose()
    {
        Directory.Delete(_scratch, recursive: true);
    }

    private static string RequireGameData()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.Classics.Battlespire();
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("Battlespire (GAMEDATA)"));
        return root;
    }

    /// <summary>
    ///     Every loose retail mesh is Battlespire by its bytes (the identity's content step). Near miss: a rule that
    ///     needs the install, which this call never names.
    /// </summary>
    [Fact]
    public void EveryLooseRetailMesh_IsBattlespireByItsOwnBytes()
    {
        var gameData = RequireGameData();
        var files = Directory.EnumerateFiles(gameData)
            .Where(static path => Path.GetExtension(path).Equals(".3D", StringComparison.OrdinalIgnoreCase))
            .ToList();

        Assert.Equal(245, files.Count);
        Assert.Empty(files.Where(static path =>
                ClassicMeshPreviewSource.IdentifyOutsideInstall(null, null, File.ReadAllBytes(path)) !=
                BethesdaGame.Battlespire)
            .Select(Path.GetFileName));
    }

    /// <summary>
    ///     ANVIL.3D copied to a folder outside the install is drawn from the copy, with the positions the session
    ///     opened on GAMEDATA (an install recognized around its source) draws. Near miss: the 8-byte parse today's
    ///     route took, which throws on the retail bytes.
    /// </summary>
    [Fact]
    public void ARetailMeshCopiedOutOfTheInstall_IsDrawnWithTheInstallsGeometry()
    {
        var gameData = RequireGameData();
        var source = Path.Combine(gameData, "ANVIL.3D");
        Assert.SkipWhen(!File.Exists(source), RealAssetPaths.SkipMessage("ANVIL.3D"));
        File.Copy(source, Path.Combine(_scratch, "ANVIL.3D"));
        var token = TestContext.Current.CancellationToken;
        Assert.Throws<InvalidDataException>(() =>
            XnGineMesh.Parse(File.ReadAllBytes(source), 0, XnGineMeshLayout.Daggerfall));

        using var install = AssetBrowseSession.OpenFolder(gameData);
        var expected = ClassicMeshPreviewSource.TryLoad(install, RequireLeaf(install.Root, "ANVIL.3D"), token);
        using var copy = AssetBrowseSession.OpenFolder(_scratch);
        var actual = ClassicMeshPreviewSource.TryLoad(copy, RequireLeaf(copy.Root, "ANVIL.3D"), token);

        Assert.NotNull(expected);
        Assert.NotNull(actual);
        Assert.NotEmpty(actual.MeshParts);
        Assert.Equal(expected.MeshParts.Count, actual.MeshParts.Count);
        Assert.Equal(expected.MeshParts.SelectMany(static part => part.Submesh.Positions),
            actual.MeshParts.SelectMany(static part => part.Submesh.Positions));
    }

    private static AssetNode RequireLeaf(AssetNode folder, string name)
    {
        var node = folder.Children.FirstOrDefault(child =>
            child.Kind != AssetNodeKind.Folder && child.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        Assert.NotNull(node);
        return node;
    }
}
