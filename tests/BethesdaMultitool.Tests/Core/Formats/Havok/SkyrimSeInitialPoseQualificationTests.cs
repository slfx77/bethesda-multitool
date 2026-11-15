// SPDX-License-Identifier: 0BSD
using BethesdaMultitool.Core.Formats.Havok;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Havok;

/// <summary>Distinguishes readable x64 data from the exact selected-source actor startup admission.</summary>
public sealed class SkyrimSeInitialPoseQualificationTests
{
    /// <summary>Neither the selected hand context nor a familiar path admits an unrelated readable x64 project.</summary>
    /// <param name="rightHand">Requested neutral right-hand input.</param>
    /// <param name="leftHand">Requested neutral left-hand input.</param>
    [Theory]
    [InlineData(1, 10)]
    [InlineData(0, 0)]
    [InlineData(1, 0)]
    [InlineData(2, 10)]
    public void UnqualifiedX64ProjectFailsBeforeAnyReferencedSourceRead(int rightHand, int leftHand)
    {
        var project = UnqualifiedProject();
        var reads = 0;
        var error = Assert.Throws<NotSupportedException>(() => OriginalSkyrimInitialPosePreparation.Prepare(
            project, _ => { reads++; return project.ProjectFile; }, .25f, rightHand, leftHand,
            TestContext.Current.CancellationToken));
        Assert.Contains("64-bit Havok packfiles", error.Message, StringComparison.Ordinal);
        Assert.Equal(0, reads);
    }

    /// <summary>Cancellation is observed before identity hashing or any referenced-source acquisition.</summary>
    [Fact]
    public void CanceledSseStartupDoesNotReadReferencedSources()
    {
        var project = UnqualifiedProject();
        var reads = 0;
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        Assert.Throws<OperationCanceledException>(() => OriginalSkyrimInitialPosePreparation.Prepare(
            project, _ => { reads++; return project.ProjectFile; }, .25f, 1, 10, cancellation.Token));
        Assert.Equal(0, reads);
    }

    /// <summary>The selected actor slice never admits x64 private weapon behavior.</summary>
    [Fact]
    public void PrivateX64StartupRemainsUnsupported()
    {
        var project = UnqualifiedProject();
        var reads = 0;
        Assert.Throws<NotSupportedException>(() => OriginalSkyrimInitialPosePreparation.PreparePrivate(
            project, _ => { reads++; return project.ProjectFile; }, TestContext.Current.CancellationToken));
        Assert.Equal(0, reads);
    }

    /// <summary>Uses the independently hand-laid structural fixture under genuine-looking authored paths.</summary>
    /// <returns>An owned readable x64 project that has not passed original-source qualification.</returns>
    private static Havok2010CharacterProject UnqualifiedProject()
    {
        var file = Havok2010PackfileReader.Read(Havok2010X64BehaviorFixture.Create().Bytes,
            TestContext.Current.CancellationToken);
        return new("meshes/actors/character/defaultfemale.hkx",
            "meshes/actors/character/characters female/defaultfemale.hkx",
            "meshes/actors/character/character assets female/skeleton_female.hkx",
            "meshes/actors/character/behaviors/0_master.hkx", file, file, [], []);
    }
}
