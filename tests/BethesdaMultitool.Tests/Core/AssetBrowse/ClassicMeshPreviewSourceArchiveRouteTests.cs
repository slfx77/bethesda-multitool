using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     DF-PLANE-UV fix B4: the preview's route when no install is recognized around the source. A record of an opened
///     NUMBERED XnGine BSA (the container only Daggerfall's ARCH3D.BSA is, decided from the archive's directory, never
///     from a file name) takes Daggerfall's load and so FALL.EXE's plane texture rule at the record's own id; a loose
///     mesh file in a plain folder keeps the unchanged no-install route (the reference rule at id 0, which unfolds).
///     Synthetic files in temporary folders; the 21818 plane from <see cref="DaggerfallPlaneFixtures" />.
/// </summary>
public sealed class ClassicMeshPreviewSourceArchiveRouteTests : IDisposable
{
    /// <summary>21818's kept square corners as viewer texel UVs under FALL.EXE's rule (no texture: scale 1).</summary>
    private static readonly string[] ProgramUvs = ["1088,64", "832,-64", "960,-64", "960,64"];

    private readonly ClassicContainerFixture _fixture = new();
    private readonly string _folder = Directory.CreateTempSubdirectory("bmt-df-plane-route-").FullName;

    public void Dispose()
    {
        _fixture.Dispose();
        Directory.Delete(_folder, recursive: true);
    }

    /// <summary>
    ///     A numbered archive outside any install: record 21818 is drawn by FALL.EXE's rule, corner 1 at texel u 1088
    ///     (the four kept corners 1088, 960, 832, 960 by 64, 64, -64, -64), and the scene does not carry the no-install
    ///     note. Near miss: today's no-install route (id 0, reference rule) puts corner 1 at u 64.
    /// </summary>
    [Fact]
    public void ANumberedArchiveOutsideAnInstall_TakesDaggerfallsRule()
    {
        var path = _fixture.WriteNumberedBsa((21818u, DaggerfallPlaneFixtures.Record21818()));
        using var session = AssetBrowseSession.OpenArchive(path);
        var node = RequireLeaf(session, "21818");
        Assert.True(ClassicMeshPreviewSource.IsNumberedXnGineBsaRecord(session, node));

        var scene = ClassicMeshPreviewSource.TryLoad(session, node, TestContext.Current.CancellationToken);

        Assert.NotNull(scene);
        Assert.DoesNotContain(ClassicMeshPreviewSource.NoInstallNote, scene.SourceNotes);
        Assert.Equal(ProgramUvs, UvPairs(scene));
        Assert.DoesNotContain("64,64", UvPairs(scene));
    }

    /// <summary>
    ///     The same bytes as a loose .3D in a plain folder: the game is not known, so the unchanged no-install route
    ///     draws them (reference rule at id 0: 16384 folds to 0 and -15360 to 1024, so corner 1 sits at texel (64,
    ///     64)), with the no-install note. Near miss: guessing Daggerfall would put corner 1 at 1088.
    /// </summary>
    [Fact]
    public void ALooseFileKeepsTheUnchangedNoInstallRoute()
    {
        File.WriteAllBytes(Path.Combine(_folder, "GARDEN.3D"), DaggerfallPlaneFixtures.Record21818());
        using var session = AssetBrowseSession.OpenFolder(_folder);
        var node = RequireLeaf(session, "GARDEN.3D");
        Assert.False(ClassicMeshPreviewSource.IsNumberedXnGineBsaRecord(session, node));

        var scene = ClassicMeshPreviewSource.TryLoad(session, node, TestContext.Current.CancellationToken);

        Assert.NotNull(scene);
        Assert.Contains(ClassicMeshPreviewSource.NoInstallNote, scene.SourceNotes);
        Assert.Contains("64,64", UvPairs(scene));
        Assert.DoesNotContain("1088,64", UvPairs(scene));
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
