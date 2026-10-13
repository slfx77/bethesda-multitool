using System.Numerics;
using Slfx77.Multitool.Core.Models;
using Xunit;
using static BethesdaMultitool.Tests.Core.Modeling.Scene.BrotherhoodOfSteel.BosLevelSceneTestSupport;
using Fixture = BethesdaMultitool.Tests.Core.Modeling.Scene.BrotherhoodOfSteel.BosLevelSceneFixture;

namespace BethesdaMultitool.Tests.Core.Modeling.Scene.BrotherhoodOfSteel;

/// <summary>
///     The BoS level basis after V-HAND (2026-10-12, investigator and independent verifier): the game displays its stored
///     frame right-handed (x East, y North by its compass, z up), so the scene declares a right-handed +Z-up basis with
///     reverse-engineered provenance. Shared's writers rotate an unknown and a right-handed basis identically and reflect
///     only a left-handed one, so the declaration moves no coordinate; a left-handed declaration would mirror every level.
/// </summary>
public sealed class BosLevelSceneBasisTests
{
    [Fact]
    public void TheLevelDeclaresTheRightHandedZUpFrameTheGameDisplays()
    {
        var basis = Read(Fixture.Files()).Document.SourceBasis;

        Assert.NotNull(basis);
        Assert.Equal(Vector3.UnitZ, basis.Up);
        Assert.Equal(Vector3.UnitY, basis.Forward);
        // The rival readings V-HAND ruled out: still unknown (before 2026-10-12) and left-handed (the mirror image).
        Assert.Equal(SceneHandedness.RightHanded, basis.Handedness);
        Assert.Equal(SceneValueProvenance.ReverseEngineered, basis.Provenance);
        Assert.False(basis.NormalizedByReader);
    }
}
