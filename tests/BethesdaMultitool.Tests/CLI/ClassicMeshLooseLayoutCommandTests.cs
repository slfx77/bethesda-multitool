using BethesdaMultitool.CLI.Commands.Classic;
using BethesdaMultitool.Core.Formats.Xngine.Mesh;
using BethesdaMultitool.Tests.CLI.Commands.Esm;
using BethesdaMultitool.Tests.Core.Formats.Esm.Tes3;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.CLI;

/// <summary>
///     BS-LOOSE-3D-LAYOUT on the command line: <c>classic mesh info</c> on a loose <c>.3D</c> outside any install, run
///     as the CLI runs it (<see cref="ClassicCommand.Create" />) against a recording console, and the layout rule it
///     takes (<see cref="ClassicCommand.ResolveLooseMeshLayout" />): the XnGine game identity, so the install around
///     the file when the record walks with its game's plane headers, else the record's own bytes. Near miss: today the
///     install alone decided, a Battlespire record outside its install was parsed with 8-byte plane headers, and the
///     command printed the parse's error and exited 1. Synthetic records from <see cref="XnGineTestMeshBuilder" />.
/// </summary>
[Collection(GlobalAnsiConsoleGroup.Name)]
public sealed class ClassicMeshLooseLayoutCommandTests : IDisposable
{
    /// <summary>The bytes of an install marker file: the locator reads only that it exists.</summary>
    private static readonly byte[] MarkerBytes = [0];

    private readonly ClassicContainerFixture _files = new();
    private readonly string _root = Directory.CreateTempSubdirectory("bmt-bs-loose-layout-").FullName;

    public void Dispose()
    {
        _files.Dispose();
        Directory.Delete(_root, recursive: true);
    }

    [Fact]
    public async Task MeshInfo_OnALoneBattlespireFile_ReadsBattlespiresLayout()
    {
        var path = _files.WriteLoose("PLANK.3D", XnGineTestMeshBuilder.TenByteRecord());

        var (exitCode, output) = await SemanticTes3CommandInvoker.InvokeAsync(ClassicCommand.Create(),
            ["mesh", "info", path], TestContext.Current.CancellationToken);

        Assert.Equal(0, exitCode);
        Assert.Contains("PLANK.3D (v2.7, Battlespire layout)", output, StringComparison.Ordinal);
        Assert.Contains("points 4, planes 1", output, StringComparison.Ordinal);
        Assert.DoesNotContain("Error:", output, StringComparison.Ordinal);
    }

    [Fact]
    public void TheLayout_FollowsTheRecordOutsideAnInstall()
    {
        var ten = XnGineTestMeshBuilder.TenByteRecord();
        var eight = XnGineTestMeshBuilder.EightByteRecord(headerPlus20: 7);
        var both = XnGineTestMeshBuilder.BothWaysRecord();

        Assert.Equal(XnGineMeshLayout.Battlespire,
            ClassicCommand.ResolveLooseMeshLayout(_files.WriteLoose("TEN.3D", ten), ten));
        Assert.Equal(XnGineMeshLayout.Daggerfall,
            ClassicCommand.ResolveLooseMeshLayout(_files.WriteLoose("EIGHT.3D", eight), eight));
        Assert.Equal(XnGineMeshLayout.Daggerfall,
            ClassicCommand.ResolveLooseMeshLayout(_files.WriteLoose("BOTH.3D", both), both));
        Assert.Throws<InvalidDataException>(() => XnGineMesh.Parse(ten, 0, XnGineMeshLayout.Daggerfall));
    }

    /// <summary>
    ///     Inside a Battlespire install the install still decides a record the content leaves open (it walks both
    ///     ways), and is refuted by one that walks only with 8-byte plane headers, which keeps them.
    /// </summary>
    [Fact]
    public void InsideAnInstall_TheInstallDecidesWhatTheRecordAllows()
    {
        var gameData = Directory.CreateDirectory(Path.Combine(_root, "Battlespire", "GAMEDATA")).FullName;
        File.WriteAllBytes(Path.Combine(gameData, "3D.BS6"), MarkerBytes);
        File.WriteAllBytes(Path.Combine(gameData, "BSI.BSA"), MarkerBytes);
        var both = XnGineTestMeshBuilder.BothWaysRecord();
        var eight = XnGineTestMeshBuilder.EightByteRecord(headerPlus20: 7);
        var bothPath = Path.Combine(gameData, "BOTH.3D");
        var eightPath = Path.Combine(gameData, "EIGHT.3D");
        File.WriteAllBytes(bothPath, both);
        File.WriteAllBytes(eightPath, eight);

        Assert.Equal(XnGineMeshLayout.Battlespire, ClassicCommand.ResolveLooseMeshLayout(bothPath, both));
        Assert.Equal(XnGineMeshLayout.Daggerfall, ClassicCommand.ResolveLooseMeshLayout(eightPath, eight));
    }
}
