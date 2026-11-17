using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Games.Sources;
using BethesdaMultitool.Tests.Core.Games.Sources;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     Pins <see cref="ExploreSourceNotice.OpensNothing" /> on the planner's real answers: Explore opens nothing for a
///     program whose game the data does not confirm, and opens every other plan as before.
/// </summary>
public sealed class ExploreSourceNoticeTests : IDisposable
{
    private readonly string _directory =
        Path.Combine(Path.GetTempPath(), "explore-notice-" + Guid.NewGuid().ToString("N"));

    public ExploreSourceNoticeTests() => Directory.CreateDirectory(_directory);

    /// <summary>A program with no game beside it opens nothing (its archive plan could only fail).</summary>
    [Fact]
    public void ProgramWithNoGame_OpensNothing()
    {
        // In a subfolder, so the resolver's look at the program's parent folder sees this test's folder, not TEMP.
        var tool = Directory.CreateDirectory(Path.Combine(_directory, "tool")).FullName;
        var program = FakeInstall.Program(tool, "notes.exe", ExecutableFormat.Mz);

        var plan = ExploreSourcePlanner.Create(program, TestContext.Current.CancellationToken);

        Assert.True(ExploreSourceNotice.OpensNothing(plan));
    }

    /// <summary>
    ///     A program two games' data confirm (Fallout 3's and New Vegas's masters beside one default.xex) opens nothing
    ///     either. The near miss is a rule keyed on the Unknown kind alone.
    /// </summary>
    [Fact]
    public void ProgramOfSeveralGames_OpensNothing()
    {
        var program = FakeInstall.Program(_directory, "default.xex", ExecutableFormat.Xex);
        FakeInstall.Master(_directory, @"Data\Fallout3.esm", BethesdaGame.Fallout3);
        FakeInstall.Master(_directory, @"Data\FalloutNV.esm", BethesdaGame.FalloutNewVegas);

        var plan = ExploreSourcePlanner.Create(program, TestContext.Current.CancellationToken);

        Assert.Equal(GameSourceKind.SeveralGames, plan.Resolution?.Kind);
        Assert.True(ExploreSourceNotice.OpensNothing(plan));
    }

    /// <summary>A program that places its game opens it. The near miss is a rule keyed on the input alone.</summary>
    [Fact]
    public void ProgramOfOneGame_Opens()
    {
        var program = FakeInstall.Program(_directory, "FalloutNV.exe", ExecutableFormat.Mz);
        FakeInstall.Master(_directory, @"Data\FalloutNV.esm", BethesdaGame.FalloutNewVegas);

        var plan = ExploreSourcePlanner.Create(program, TestContext.Current.CancellationToken);

        Assert.Equal(GameSourceKind.Install, plan.Resolution?.Kind);
        Assert.False(ExploreSourceNotice.OpensNothing(plan));
    }

    /// <summary>
    ///     A text file named like a program, a folder with no game and an unknown file open as before (the archive
    ///     plan, the folder's files). The near miss is a rule keyed on the archive plan or on an Unknown resolution.
    /// </summary>
    [Fact]
    public void NotAProgram_Opens()
    {
        var text = Path.Combine(_directory, "FalloutNV.exe");
        File.WriteAllText(text, "hello");
        var unknown = Path.Combine(_directory, "notes.bin");
        File.WriteAllBytes(unknown, new byte[64]);
        var empty = Directory.CreateDirectory(Path.Combine(_directory, "empty")).FullName;
        var token = TestContext.Current.CancellationToken;

        Assert.False(ExploreSourceNotice.OpensNothing(ExploreSourcePlanner.Create(text, token)));
        Assert.False(ExploreSourceNotice.OpensNothing(ExploreSourcePlanner.Create(unknown, token)));
        var folder = ExploreSourcePlanner.Create(empty, token);
        Assert.Equal(GameSourceKind.Unknown, folder.Resolution?.Kind);
        Assert.False(ExploreSourceNotice.OpensNothing(folder));
    }

    public void Dispose() => Directory.Delete(_directory, recursive: true);
}
