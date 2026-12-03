using System.Text;
using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Tests.Core.Modeling.Scene.Arena;
using BethesdaMultitool.Tests.Core.Worlds.Arena;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Arena;

public sealed class ArenaDialogueInstallTests
{
    [Fact]
    public void LooseTableShadowsTheArchiveInFolderMemberAndDiscSources()
    {
        using var disc = ArenaDiscTestData.Create(arrange: root =>
        {
            File.WriteAllBytes(Path.Combine(root, "GLOBAL.BSA"), ArenaSceneTestData.GlobalBsa(
                ("TAVERN.DAT", Shop("archived tavern")), ("SELLING.DAT", Shop("archived sale"))));
            File.WriteAllBytes(Path.Combine(root, "tavern.dat"), Shop("loose tavern"));
        });
        var token = TestContext.Current.CancellationToken;
        foreach (var path in new[] { disc.Install.Root, Path.Combine(disc.Install.Root, "tavern.dat"), disc.Image })
        {
            var tables = ArenaDialogueInstall.Read(path, token);
            Assert.Collection(tables,
                tavern => Assert.Equal("loose tavern", tavern.ShopLine(4, 4, 2)),
                selling => Assert.Equal("archived sale", selling.ShopLine(0, 0, 0)));
        }
    }

    [Fact]
    public void AbsentTablesAreEmptyAndAMalformedPresentTableIdentifiesItsFile()
    {
        using var install = ArenaWorldTestData.CreateInstall();
        var token = TestContext.Current.CancellationToken;
        Assert.Empty(ArenaDialogueInstall.Read(install.Root, token));
        install.Write("TAVERN.DAT", Shop("valid"));
        install.Write("SELLING.DAT", [65]);
        var error = Assert.Throws<InvalidDataException>(() => ArenaDialogueInstall.Read(install.Root, token));
        Assert.Contains("SELLING.DAT", error.Message, StringComparison.Ordinal);
    }

    private static byte[] Shop(string line) =>
        Encoding.ASCII.GetBytes(string.Concat(Enumerable.Repeat(line + "\0", 75)));
}
