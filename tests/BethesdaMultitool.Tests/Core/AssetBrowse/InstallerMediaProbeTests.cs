using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.InstallShield;
using BethesdaMultitool.Core.Vfs;
using BethesdaMultitool.Tests.Core.Vfs;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

public sealed class InstallerMediaProbeTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SelectedHeaderLossIsTypedForPluginAndLinkedArchiveAndReadsRecover(bool moveDirectory)
    {
        using var fixture = new MorrowindInstallerFixture();
        var payload = "mesh"u8.ToArray();
        var header = fixture.Write(("Data Files/Morrowind.esm", "TES3"u8.ToArray()),
            ("Data Files/Morrowind.bsa", MorrowindInstallerFixture.Archive(("meshes/body.nif", payload))));
        var selected = Assert.IsType<InstallerPluginSource>(ExploreSourcePlanner.Create(header,
            TestContext.Current.CancellationToken).MountedPrimary);
        using var assets = selected.OpenAssets();
        var folder = Path.GetDirectoryName(header)!;
        var saved = (moveDirectory ? folder : header) + ".removed";
        if (moveDirectory)
        {
            Directory.Move(folder, saved);
        }
        else
        {
            File.Move(header, saved);
        }
        try
        {
            AssertMissingHeader(Assert.Throws<InstallerVolumeException>(() => selected.OpenRead()), header);
            AssertMissingHeader(Assert.Throws<InstallerVolumeException>(() => selected.OpenAssets()), header);
            AssertMissingHeader(Assert.Throws<InstallerVolumeException>(
                () => assets.TryReadAllBytes("meshes/body.nif")), header);
        }
        finally
        {
            if (moveDirectory)
            {
                Directory.Move(saved, folder);
            }
            else
            {
                File.Move(saved, header);
            }
        }
        using var stream = selected.OpenRead();
        Assert.Equal((int)'T', stream.ReadByte());
        Assert.Equal(payload, assets.TryReadAllBytes("meshes/body.nif"));
    }

    [Fact]
    public void SelectedHeaderReplacedByDirectoryReportsInaccessibleHeader()
    {
        using var fixture = new MorrowindInstallerFixture();
        var header = fixture.Write(("Data Files/Morrowind.esm", "TES3"u8.ToArray()));
        var selected = Assert.Single(InstallerPluginSource.Discover(header));
        File.Delete(header);
        Directory.CreateDirectory(header);
        var failure = Assert.Throws<InstallerVolumeException>(() => selected.OpenRead());
        Assert.True(failure.IsHeader);
        Assert.Equal(header, failure.VolumePath);
        Assert.Equal(InstallerVolumeFailure.Unavailable, failure.Failure);
        Assert.True(failure.InnerException is IOException or UnauthorizedAccessException);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ForeignSetWithAbsentOrTruncatedCabinetKeepsOrdinaryPlans(bool omitCabinet)
    {
        using var fixture = new MorrowindInstallerFixture();
        var header = fixture.Write(0x01009500, ("Tools/Data/Oblivion.esm", "TES4"u8.ToArray()));
        var volume = Path.ChangeExtension(header, ".cab");
        if (omitCabinet)
        {
            File.Delete(volume);
        }
        else
        {
            File.WriteAllBytes(volume, "short"u8.ToArray());
            AssertOrdinaryPlan(volume);
        }
        AssertOrdinaryPlan(header);
        AssertOrdinaryPlan(Path.GetDirectoryName(header)!);
    }

    [Fact]
    public void OrphanCabinetAndMalformedHeaderKeepOrdinaryPlans()
    {
        using var fixture = new MorrowindInstallerFixture();
        var header = fixture.Write(("Data Files/Morrowind.esm", "TES3"u8.ToArray()));
        var volume = Path.ChangeExtension(header, ".cab");
        File.Delete(header);
        AssertOrdinaryPlan(volume);
        var brokenHeader = File.ReadAllBytes(volume)[..20];
        File.WriteAllBytes(header, brokenHeader);
        AssertOrdinaryPlan(volume);
        AssertOrdinaryPlan(header);
        AssertOrdinaryPlan(Path.GetDirectoryName(header)!);
    }

    [Fact]
    public void SelectedCabinetContainingAnotherSetsHeaderStillReportsTheReplacedVolume()
    {
        using var game = new MorrowindInstallerFixture();
        using var other = new MorrowindInstallerFixture();
        var header = game.Write(("Data Files/Morrowind.esm", "TES3"u8.ToArray()));
        var otherHeader = other.Write(0x01009500, ("Tools/Editor.esp", "TES4"u8.ToArray()));
        var volume = Path.ChangeExtension(header, ".cab");
        File.Copy(otherHeader, volume, overwrite: true);

        var error = Assert.Throws<InstallerVolumeException>(() =>
            ExploreSourcePlanner.Create(volume, TestContext.Current.CancellationToken));
        Assert.False(error.IsHeader);
        Assert.Equal(1, error.VolumeNumber);
        Assert.Equal(volume, error.VolumePath);
        Assert.Equal(InstallerVolumeFailure.Replaced, error.Failure);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ConfirmedGameKeepsNamedCabinetErrors(bool omitCabinet)
    {
        using var fixture = new MorrowindInstallerFixture();
        var header = fixture.Write(("Data Files/Morrowind.esm", "TES3"u8.ToArray()));
        var volume = Path.ChangeExtension(header, ".cab");
        InstallerVolumeException error;
        if (omitCabinet)
        {
            File.Delete(volume);
            var selected = Assert.IsType<InstallerPluginSource>(ExploreSourcePlanner.Create(
                Path.GetDirectoryName(header)!, TestContext.Current.CancellationToken).MountedPrimary);
            error = Assert.Throws<InstallerVolumeException>(() => selected.OpenRead());
        }
        else
        {
            File.WriteAllBytes(volume, "short"u8.ToArray());
            error = Assert.Throws<InstallerVolumeException>(() =>
                ExploreSourcePlanner.Create(volume, TestContext.Current.CancellationToken));
        }
        Assert.False(error.IsHeader);
        Assert.Equal(1, error.VolumeNumber);
        Assert.Equal(volume, error.VolumePath);
        Assert.Equal(omitCabinet ? InstallerVolumeFailure.Missing : InstallerVolumeFailure.Truncated, error.Failure);
    }

    private static void AssertMissingHeader(InstallerVolumeException error, string header)
    {
        Assert.True(error.IsHeader);
        Assert.Equal(0, error.VolumeNumber);
        Assert.Equal(header, error.VolumePath);
        Assert.Equal(InstallerVolumeFailure.Missing, error.Failure);
        Assert.True(error.InnerException is FileNotFoundException or DirectoryNotFoundException);
        Assert.Contains("header", error.Message, StringComparison.OrdinalIgnoreCase);
    }

    private static void AssertOrdinaryPlan(string anchor)
    {
        var plan = ExploreSourcePlanner.Create(anchor, TestContext.Current.CancellationToken);
        Assert.Equal(Directory.Exists(anchor) ? ExploreAssetSourceKind.Folder : ExploreAssetSourceKind.Archive, plan.AssetKind);
        Assert.Equal(anchor, plan.AssetPath);
        Assert.Empty(plan.MountedCandidates);
        Assert.Null(plan.MountedPrimary);
    }
}
