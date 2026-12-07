using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Npc;

public sealed class DumpActorMasterTests
{
    [Fact]
    public void SelectedRetailMasterWinsOverAnotherBuildBesideAPlugin()
    {
        using var directory = new CliExeRunner.TempDirectory();
        var retail = MakeFile(directory.Path, "retail", "FalloutNV.esm");
        var plugin = MakeFile(directory.Path, "alternate", "DeadMoney.esm");
        var alternate = MakeFile(directory.Path, "alternate", "FalloutNV.esm");

        Assert.Equal(retail, DumpActorMaster.Find(null, [retail, plugin]));
        Assert.Equal(alternate, DumpActorMaster.Find(null, [plugin]));
        Assert.Equal(alternate, DumpActorMaster.Find(Path.GetDirectoryName(plugin), [retail]));
        Assert.Null(DumpActorMaster.Find(null, []));
    }

    [Fact]
    public void ConfiguredFolderWithoutTheMasterStillUsesTheSelectedNewVegasBuild()
    {
        using var directory = new CliExeRunner.TempDirectory();
        var configured = Directory.CreateDirectory(Path.Combine(directory.Path, "manual")).FullName;
        var retail = MakeFile(directory.Path, "retail", "FalloutNV.esm");

        Assert.Equal(retail, DumpActorMaster.Find(configured, [retail]));
        var alternate = MakeFile(directory.Path, "manual", "Prototype.esm");
        Assert.Equal(retail, DumpActorMaster.Find(configured, [retail]));
        Assert.Equal(alternate, DumpActorMaster.Find(configured, []));
    }

    [Fact]
    public void AnUnrelatedSelectedMasterCannotSupplyTheDumpAppearanceRecords()
    {
        using var directory = new CliExeRunner.TempDirectory();
        var unrelated = MakeFile(directory.Path, "other", "Skyrim.esm");

        Assert.Null(DumpActorMaster.Find(null, [unrelated]));
    }

    private static string MakeFile(string root, string build, string name)
    {
        var folder = Directory.CreateDirectory(Path.Combine(root, build));
        var path = Path.Combine(folder.FullName, name);
        File.WriteAllBytes(path, []);
        return path;
    }
}
