// SPDX-License-Identifier: 0BSD
using BethesdaMultitool.Core.Formats.Havok;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Havok;

/// <summary>Which files of Special Edition the start pose takes: any of its own, none of the first edition's.</summary>
public sealed class SkyrimSeInitialPoseSourceTests
{
    /// <summary>A character file with another pointer size than its project stops before any further file is read.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void FilesOfBothEditionsDoNotMix(bool projectIs64Bit)
    {
        var token = TestContext.Current.CancellationToken;
        var wide = Havok2010PackfileReader.Read(Havok2010X64BehaviorFixture.Create().Bytes, token);
        var narrow = Havok2010PackfileReader.Read(Havok2010BehaviorFixture.Create().Bytes, token);
        Assert.True(wide.Is64Bit);
        Assert.False(narrow.Is64Bit);
        var project = Project(projectIs64Bit ? wide : narrow, projectIs64Bit ? narrow : wide);
        var reads = 0;
        var error = Assert.Throws<NotSupportedException>(() => OriginalSkyrimInitialPosePreparation.Prepare(
            project, _ => { reads++; return project.ProjectFile; }, .25f, 0, 0, token));
        Assert.Contains("other edition", error.Message, StringComparison.Ordinal);
        Assert.Equal(0, reads);
    }

    /// <summary>A cancelled preparation reads nothing.</summary>
    [Fact]
    public void ACancelledPreparationReadsNothing()
    {
        var file = Havok2010PackfileReader.Read(Havok2010X64BehaviorFixture.Create().Bytes, TestContext.Current.CancellationToken);
        var project = Project(file, file);
        var reads = 0;
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        Assert.Throws<OperationCanceledException>(() => OriginalSkyrimInitialPosePreparation.Prepare(
            project, _ => { reads++; return project.ProjectFile; }, .25f, 1, 10, cancellation.Token));
        Assert.Equal(0, reads);
    }

    private static Havok2010CharacterProject Project(Havok2010Packfile project, Havok2010Packfile character) => new(
        "meshes/actors/character/defaultfemale.hkx", "meshes/actors/character/characters female/defaultfemale.hkx",
        "meshes/actors/character/character assets female/skeleton_female.hkx",
        "meshes/actors/character/behaviors/0_master.hkx", project, character, [], []);
}
