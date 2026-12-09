using System.Buffers.Binary;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Semantic.LoadOrder;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Semantic.LoadOrder;

/// <summary>
///     Which games an explicit load order opens for: Fallout 3 and New Vegas for every command, and Oblivion and Skyrim
///     too for actor details. Every other game is refused by both.
/// </summary>
public sealed class PluginLoadOrderGameGateTests
{
    [Theory]
    [InlineData("FalloutNV.esm", BethesdaGame.FalloutNewVegas, true, true)]
    [InlineData("Skyrim.esm", BethesdaGame.Skyrim, false, true)]
    [InlineData("Fallout4.esm", BethesdaGame.Fallout4, false, false)]
    public void ATes4PluginOpensAsItsGameAllows(string name, BethesdaGame game, bool opens, bool opensForActorDetails)
    {
        using var directory = CliExeRunner.CreateTempDirectory();
        var path = LoadOrderRecordIndexTests.WritePlugin(directory.Path, name, []);

        Assert.Equal(game, GameDetector.DetectFromFile(path).Game);
        AssertOpens(opens, () => PluginLoadOrder.Open([path]));
        AssertOpens(opensForActorDetails, () => PluginLoadOrder.OpenForActorDetails([path], false));
    }

    /// <summary>A plugin with Oblivion's 20-byte record header opens for actor details only.</summary>
    [Fact]
    public void AnOblivionPluginOpensForActorDetailsOnly()
    {
        using var directory = CliExeRunner.CreateTempDirectory();
        var path = Path.Combine(directory.Path, "Oblivion.esm");
        File.WriteAllBytes(path, OblivionHeader());

        Assert.Equal(BethesdaGame.Oblivion, GameDetector.DetectFromFile(path).Game);
        AssertOpens(false, () => PluginLoadOrder.Open([path]));
        AssertOpens(true, () => PluginLoadOrder.OpenForActorDetails([path], false));
    }

    private static void AssertOpens(bool opens, Func<PluginLoadOrder> open)
    {
        if (opens)
        {
            Assert.Single(open().Entries);
        }
        else
        {
            Assert.Throws<NotSupportedException>(() => open());
        }
    }

    /// <summary>TES4 with the master flag and HEDR (version 1.0, no records), framed by a 20-byte record header.</summary>
    private static byte[] OblivionHeader()
    {
        var bytes = new byte[38];
        "TES4"u8.CopyTo(bytes);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(4), 18);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(8), 1);
        "HEDR"u8.CopyTo(bytes.AsSpan(20));
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(24), 12);
        BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(26), 1.0f);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(34), 0x800);
        return bytes;
    }
}
