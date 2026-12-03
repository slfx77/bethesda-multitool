using BethesdaMultitool.Core.Analysis;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.InstallShield;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Games.Sources;
using BethesdaMultitool.Core.Vfs;
using BethesdaMultitool.Tests.Core.Vfs;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

public sealed class InstallerExploreSourcePlannerTests
{
    private static readonly byte[] TempleMesh = [1, 2];
    private static readonly string[] GotyPluginNames = ["DLCShiveringIsles.esp", "Knights.esp", "Oblivion.esm"];

    [Theory]
    [InlineData("Tribunal.esm")]
    [InlineData("Bloodmoon.esm")]
    public async Task ExpansionWinsOverBundledBaseMasterFromEveryAnchor(string expansion)
    {
        using var disc = new MorrowindInstallerFixture();
        var header = disc.Write(
            ("Data Files/Morrowind.esm", "TES3-base"u8.ToArray()),
            ("Data Files/" + expansion, "TES3-expansion"u8.ToArray()),
            ("Data Files/Morrowind.bsa", MorrowindInstallerFixture.Archive(("meshes/temple.nif", [1, 2]))),
            ("setup/non-game.esp", "TES3-tool"u8.ToArray()));
        var volume = Path.ChangeExtension(header, ".cab");
        var folder = Path.GetDirectoryName(header)!;
        var initialFiles = Directory.GetFileSystemEntries(folder).Order().ToArray();
        string? identity = null;
        foreach (var anchor in new[] { folder, header, volume })
        {
            var plan = ExploreSourcePlanner.Create(anchor, TestContext.Current.CancellationToken);
            Assert.Equal(anchor, plan.SourcePath);
            Assert.Equal(header, plan.AssetPath);
            Assert.Equal(ExploreAssetSourceKind.Archive, plan.AssetKind);
            Assert.Equal(BethesdaGame.Morrowind, plan.Resolution?.Game);
            Assert.Equal(GameSourcePlatform.Pc, plan.Resolution?.Platform);
            Assert.Equal(AnalysisFileType.EsmFile, plan.AnalysisType);
            Assert.Null(plan.AnalysisPath);
            Assert.Empty(plan.RecordCandidates);
            var selected = Assert.IsType<InstallerPluginSource>(plan.MountedPrimary);
            Assert.Equal(expansion, selected.Name);
            Assert.Equal(expansion, Path.GetFileName(selected.Identity));
            Assert.False(File.Exists(selected.Identity));
            Assert.Equal(identity ??= selected.Identity, selected.Identity);
            var sibling = Assert.Single(plan.MountedCandidates, member => member.Name == "Morrowind.esm");
            Assert.Equal(2, plan.MountedCandidates.Count);
            using var primaryStream = selected.OpenRead();
            using var siblingStream = sibling.OpenRead();
            Assert.Equal("TES3-expansion"u8.ToArray(), ReadAll(primaryStream));
            Assert.Equal("TES3-base"u8.ToArray(), ReadAll(siblingStream));
        }
        var browsePlan = ExploreSourcePlanner.Create(header, TestContext.Current.CancellationToken);
        await using (var browse = BethesdaBrowseSource.Open(browsePlan, cancellationToken: TestContext.Current.CancellationToken))
        {
            Assert.Equal(TempleMesh, browse.Session.FileSystem.TryReadAllBytes("meshes/temple.nif"));
        }
        Assert.Equal(initialFiles, Directory.GetFileSystemEntries(folder).Order().ToArray());
        using var exclusive = File.Open(volume, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        Assert.True(exclusive.Length > 0);
    }

    [Fact]
    public void GotySecondDiscOffersBothAddOnsAndReopensItsOwnChoices()
    {
        using var disc = new MorrowindInstallerFixture();
        var header = disc.Write(0x01009500,
            ("Data/DLCShiveringIsles.esp", "TES4"u8.ToArray()),
            ("Data/Knights.esp", "TES4-Knights"u8.ToArray()),
            ("Data/Oblivion.esm", "TES4-expanded"u8.ToArray()));
        var initial = ExploreSourcePlanner.Create(header, TestContext.Current.CancellationToken);
        Assert.Equal(BethesdaGame.Oblivion, initial.Resolution?.Game);
        Assert.Equal("Oblivion.esm", initial.MountedPrimary?.Name);
        Assert.Equal(GotyPluginNames, initial.MountedCandidates.Select(member => member.Name));
        var knights = Assert.Single(initial.MountedCandidates, member => member.Name == "Knights.esp");
        var chosen = initial.SelectMountedCandidate(knights);
        var discovered = ExploreSourcePlanner.Create(Path.ChangeExtension(header, ".cab"), TestContext.Current.CancellationToken);
        var reload = ExploreSourcePlanner.PlanReplacement(chosen, discovered);
        Assert.True(reload.PreserveLoadOrder);
        Assert.Same(discovered.FindMountedCandidate(knights.Identity), reload.Plan.MountedPrimary);
        Assert.NotSame(knights, reload.Plan.MountedPrimary);
        Assert.Null(chosen.AnalysisPath);
    }

    [Fact]
    public void SameNamedMastersRemainDistinctAcrossDiscsAndAfterReplacingDiscAtSameMountPoint()
    {
        using var baseDisc = new MorrowindInstallerFixture();
        using var otherDisc = new MorrowindInstallerFixture();
        var baseHeader = baseDisc.Write(0x01009500, ("Data/Oblivion.esm", "TES4-base"u8.ToArray()));
        var otherHeader = otherDisc.Write(0x01009500, ("Data/Oblivion.esm", "TES4-expanded"u8.ToArray()));
        var first = ExploreSourcePlanner.Create(baseHeader, TestContext.Current.CancellationToken);
        var second = ExploreSourcePlanner.Create(otherHeader, TestContext.Current.CancellationToken);
        var original = Assert.IsType<InstallerPluginSource>(first.MountedPrimary);
        var other = Assert.IsType<InstallerPluginSource>(second.MountedPrimary);
        Assert.NotEqual(original.Identity, other.Identity);
        Assert.Null(first.FindMountedCandidate(other.Identity));
        Assert.Throws<ArgumentException>(() => first.SelectMountedCandidate(other));
        Assert.False(ExploreSourcePlanner.PlanReplacement(first, second).PreserveLoadOrder);

        baseDisc.Write(0x01009500, ("Data/Oblivion.esm", "TES4-expanded"u8.ToArray()));
        var changed = ExploreSourcePlanner.Create(baseHeader, TestContext.Current.CancellationToken);
        Assert.False(ExploreSourcePlanner.PlanReplacement(first, changed).PreserveLoadOrder);
        Assert.Null(changed.FindMountedCandidate(original.Identity));
        Assert.Throws<InvalidDataException>(() => original.OpenRead());
        using var stream = Assert.IsType<InstallerPluginSource>(changed.MountedPrimary).OpenRead();
        Assert.Equal("TES4-expanded"u8.ToArray(), ReadAll(stream));
    }

    [Fact]
    public void ReloadAfterOnlyTheCabinetVolumeChangesDropsOldSelections()
    {
        using var disc = new MorrowindInstallerFixture();
        var header = disc.Write(0x01009500,
            ("Data/Oblivion.esm", "TES4-master"u8.ToArray()), ("Data/Knights.esp", "TES4-addon"u8.ToArray()));
        var initial = ExploreSourcePlanner.Create(header, TestContext.Current.CancellationToken);
        var knights = Assert.Single(initial.MountedCandidates, member => member.Name == "Knights.esp");
        var chosen = initial.SelectMountedCandidate(knights);
        var volume = Path.ChangeExtension(header, ".cab");
        File.SetLastWriteTimeUtc(volume, File.GetLastWriteTimeUtc(volume).AddMinutes(-10));

        var reload = ExploreSourcePlanner.Create(header, TestContext.Current.CancellationToken);
        var transition = ExploreSourcePlanner.PlanReplacement(chosen, reload);
        Assert.False(transition.PreserveLoadOrder);
        Assert.Equal("Oblivion.esm", transition.Plan.MountedPrimary?.Name);
        Assert.Null(transition.Plan.FindMountedCandidate(knights.Identity));
        var changed = Assert.Throws<InstallerVolumeException>(() => knights.OpenRead());
        Assert.Equal(InstallerVolumeFailure.Replaced, changed.Failure);
        Assert.Equal(volume, changed.VolumePath);
    }

    [Fact]
    public void ConstructionSetHeaderNeverUsesItsParentDiscPlugin()
    {
        using var game = new MorrowindInstallerFixture();
        using var tools = new MorrowindInstallerFixture();
        var gameHeader = game.Write(("Data Files/Morrowind.esm", "TES3"u8.ToArray()));
        var toolsHeader = tools.Write(("Setup/tool.esp", "TES3"u8.ToArray()));
        var directory = Directory.CreateDirectory(Path.Combine(Path.GetDirectoryName(gameHeader)!, "CSInstall")).FullName;
        var header = Path.Combine(directory, "data1.hdr");
        File.Copy(toolsHeader, header);
        File.Copy(Path.ChangeExtension(toolsHeader, ".cab"), Path.ChangeExtension(header, ".cab"));
        var plan = ExploreSourcePlanner.Create(header, TestContext.Current.CancellationToken);
        Assert.Equal(header, plan.AssetPath);
        Assert.Equal(ExploreAssetSourceKind.Archive, plan.AssetKind);
        Assert.Empty(plan.MountedCandidates);
        Assert.Null(plan.MountedPrimary);
        Assert.Null(plan.AnalysisPath);
    }

    [Fact]
    public void MissingVolumeRemainsAnErrorOnTheSelectedPlugin()
    {
        using var disc = new MorrowindInstallerFixture();
        var header = disc.Write(("Data Files/Morrowind.esm", "TES3"u8.ToArray()));
        var volume = Path.ChangeExtension(header, ".cab");
        File.Delete(volume);
        var plan = ExploreSourcePlanner.Create(header, TestContext.Current.CancellationToken);
        var plugin = Assert.IsType<InstallerPluginSource>(plan.MountedPrimary);
        var failure = Assert.Throws<InstallerVolumeException>(() => plugin.OpenRead());
        Assert.Equal(InstallerVolumeFailure.Missing, failure.Failure);
        Assert.Equal(volume, failure.VolumePath);
    }

    [Fact]
    public async Task OblivionDataMountDefersItsSiblingDirectoryUntilAssetsRequestsTheTree()
    {
        using var disc = new MorrowindInstallerFixture();
        var header = disc.Write(0x01009500,
            ("Data/Oblivion.esm", "TES4"u8.ToArray()),
            ("Data/Morrowind.esm", "TES4-addon"u8.ToArray()),
            ("Data/Oblivion - Meshes.bsa", "Bad archive"u8.ToArray()));
        var plan = ExploreSourcePlanner.Create(header, TestContext.Current.CancellationToken);
        Assert.Equal("Oblivion.esm", plan.MountedPrimary?.Name);
        await using var browse = BethesdaBrowseSource.Open(plan, sniffContent: true,
            cancellationToken: TestContext.Current.CancellationToken, deferDataTree: true);
        Assert.False(browse.Session.IsTreePrepared);
        var error = await Assert.ThrowsAsync<InvalidDataException>(
            () => browse.Session.EnsureTreeAsync(TestContext.Current.CancellationToken));
        Assert.Contains("Oblivion - Meshes.bsa", error.Message, StringComparison.Ordinal);
    }

    private static byte[] ReadAll(Stream stream)
    {
        using var output = new MemoryStream();
        stream.CopyTo(output);
        return output.ToArray();
    }
}
