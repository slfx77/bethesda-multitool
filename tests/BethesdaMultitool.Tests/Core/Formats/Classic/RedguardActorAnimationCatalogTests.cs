using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Redguard;
using BethesdaMultitool.Tests.Core.Worlds.Redguard;
using Xunit;
using static BethesdaMultitool.Tests.Helpers.RedguardAnimationTestData;

namespace BethesdaMultitool.Tests.Core.Formats.Classic;

public sealed class RedguardActorAnimationCatalogTests
{
    private static readonly RedguardActorModel Actor = new("ISLAND", "AvIk", "rest", 0, null);

    [Theory]
    [InlineData("", 12)]
    [InlineData("rEdGuArD/", 19)]
    public void ReadsOnlyTheSelectedMapActorAndItsInstallClock(string folder, int expectedRate)
    {
        using var install = new RedguardWorldTestData.Install();
        install.Write(folder + "wOrLd.iNi", []);
        install.Write(folder + "MaPs/iSlAnD.rGm", Map());
        install.Write(folder + "MaPs/other.rgm", [0]);
        if (folder.Length != 0)
        {
            install.Write("SYSTEM.INI", "[system]\nnormal_frame_rate=7"u8.ToArray());
            install.Write(folder + "sYsTeM.iNi", "[screen]\nnormal_frame_rate=3\n[system]\nnormal_frame_rate=19"u8.ToArray());
        }

        var catalog = RedguardActorAnimationCatalog.Load(install.Root, Actor, TestContext.Current.CancellationToken);
        Assert.Equal(expectedRate, catalog.TicksPerSecond);
        var group = Assert.Single(catalog.Groups);
        Assert.Equal((ushort)4, group.GroupId);
        Assert.Equal(2, group.TicksPerFrame);
        Assert.Null(group.LoopStartFrame);
        Assert.Equal(new RedguardRgmRestFrame(1, "walk", 1, 3), Assert.Single(group.Frames));
    }

    [Fact]
    public void AChangedLabelOrAnInvalidInstallClockCannotSelectAnotherAnimation()
    {
        using var install = new RedguardWorldTestData.Install();
        install.Write("WORLD.INI", []);
        install.Write("maps/ISLAND.RGM", Map());
        var token = TestContext.Current.CancellationToken;
        Assert.Contains("AVIK", Assert.Throws<InvalidDataException>(() =>
            RedguardActorAnimationCatalog.Load(install.Root, Actor with { Label = "AVIK" }, token)).Message,
            StringComparison.Ordinal);
        install.Write("SYSTEM.INI", "[system]\nnormal_frame_rate=-1"u8.ToArray());
        Assert.Contains("normal_frame_rate", Assert.Throws<InvalidDataException>(() =>
            RedguardActorAnimationCatalog.Load(install.Root, Actor, token)).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void CanceledSelectionSkipsSourceResolution()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        var exception = Assert.Throws<OperationCanceledException>(() =>
            RedguardActorAnimationCatalog.Load(string.Empty, Actor, cancellation.Token));
        Assert.Equal(cancellation.Token, exception.CancellationToken);
    }

    private static byte[] Map() => Rgm([
        new AnimatedObject("Other", [("other.3d", 1)], [new Group(0, 1, [Entry(0, 0), Entry(1, 0)])]),
        new AnimatedObject("AvIk", [("rest.3d", 2), ("walk.3d", 3)], [new Group(4, 2, [Entry(0, 3), Entry(1, 0)])])
    ], ("MPOB", [0])); // Unrelated placement data is never decoded by the group browser.
}
