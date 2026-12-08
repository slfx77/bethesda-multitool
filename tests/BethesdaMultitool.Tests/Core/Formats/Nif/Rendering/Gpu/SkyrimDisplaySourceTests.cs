using BethesdaMultitool.Core.Games;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Gpu;

public sealed class SkyrimDisplaySourceTests
{
    [Fact]
    public void ResolvesTheSelectedRecordInstallAndRejectsMixedEvidence()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var special = Path.Combine(root.FullName, "special");
            var original = Path.Combine(root.FullName, "original");
            var specialData = Directory.CreateDirectory(Path.Combine(special, "Data")).FullName;
            var originalData = Directory.CreateDirectory(Path.Combine(original, "Data")).FullName;
            var plugin = Path.Combine(specialData, "Selection.esp");
            File.WriteAllText(plugin, "");
            File.WriteAllText(Path.Combine(specialData, "Skyrim.esm"), "");
            File.WriteAllText(Path.Combine(originalData, "Skyrim.esm"), "");
            Assert.False(SkyrimDisplaySource.UsesSpecialEdition(plugin, []));
            File.WriteAllText(Path.Combine(special, "SkyrimSE.exe"), "");
            Assert.True(SkyrimDisplaySource.UsesSpecialEdition(plugin, []));
            Assert.True(SkyrimDisplaySource.UsesSpecialEdition(null, [plugin]));
            File.WriteAllText(Path.Combine(original, "TESV.exe"), "");
            Assert.False(SkyrimDisplaySource.UsesSpecialEdition(plugin, [originalData]));
            Assert.False(SkyrimDisplaySource.UsesSpecialEdition(originalData, [plugin]));
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }
}
