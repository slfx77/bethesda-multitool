using BethesdaMultitool.Core.AssetBrowse;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     The PS3 archive twins an Assets extraction keeps as stored (<see cref="AssetArchiveTwins" />), the old Archive
///     Extractor's rule on the selection: a 3PZO .ddx whose same-folder .dds is selected too.
/// </summary>
public sealed class AssetArchiveTwinsTests
{
    [Fact]
    public void Find_KeepsAPs3PairAndNothingElse()
    {
        var ddx = Texture(@"textures\pipboy3000\pipboyarm01.ddx");
        var dds = Texture(@"textures\pipboy3000\pipboyarm01.dds");
        var other = Texture(@"textures\pipboy3000\pipboyarm02.ddx");

        var kept = AssetArchiveTwins.Find([ddx, dds, other], _ => true);

        var pair = Assert.Single(kept);
        Assert.Same(ddx, pair.Key);
        Assert.Same(dds, pair.Value);
    }

    /// <summary>An Xbox 360 .ddx (3XDO) with a twin is converted as before. Near miss: a pair kept by name alone.</summary>
    [Fact]
    public void Find_ConvertsAnXboxPair()
    {
        var ddx = Texture(@"textures\armor\outfit21f.ddx");
        var dds = Texture(@"textures\armor\outfit21f.dds");

        Assert.Empty(AssetArchiveTwins.Find([ddx, dds], _ => false));
    }

    /// <summary>A 3PZO .ddx without a selected .dds is converted; its head is never read.</summary>
    [Fact]
    public void Find_ConvertsALonePs3DdxWithoutReadingIt()
    {
        var read = 0;

        var kept = AssetArchiveTwins.Find([Texture(@"textures\clutter\chalk.ddx"), Texture(@"textures\clutter\cup.dds")],
            _ => ++read > 0);

        Assert.Empty(kept);
        Assert.Equal(0, read);
    }

    /// <summary>The same name in another folder is no twin. Near miss: pairing by file name.</summary>
    [Fact]
    public void Find_PairsOnlyWithinAFolder()
    {
        var kept = AssetArchiveTwins.Find(
            [Texture(@"textures\pipboy3000\pipboyarm01.ddx"), Texture(@"textures\pipboy\pipboyarm01.dds")], _ => true);

        Assert.Empty(kept);
    }

    /// <summary>Names and separators compare as the archive's paths do, case and slash direction ignored.</summary>
    [Fact]
    public void Find_IgnoresCaseAndSeparators()
    {
        var ddx = Texture(@"Textures\PipBoy3000\PIPBOYARM01_N.DDX");
        var dds = Texture("textures/pipboy3000/pipboyarm01_n.dds");

        var pair = Assert.Single(AssetArchiveTwins.Find([dds, ddx], _ => true));

        Assert.Same(ddx, pair.Key);
        Assert.Same(dds, pair.Value);
    }

    /// <summary>Only a .ddx with a twin has its head read, once.</summary>
    [Fact]
    public void Find_ReadsTheHeadOfPairedDdxOnly()
    {
        var paired = Texture(@"textures\a\one.ddx");
        var asked = new List<AssetNode>();

        _ = AssetArchiveTwins.Find(
            [paired, Texture(@"textures\a\one.dds"), Texture(@"textures\a\two.ddx"), Texture(@"textures\b\one.ddx")],
            node =>
            {
                asked.Add(node);
                return false;
            });

        Assert.Same(paired, Assert.Single(asked));
    }

    /// <summary>An expanded archive's members follow the same rule by path.</summary>
    [Fact]
    public void FindMembers_KeepsAPs3PairByPath()
    {
        var kept = AssetArchiveTwins.FindMembers(
            ["textures/pipboy3000/pipboyarm01.ddx", "textures/pipboy3000/pipboyarm01.dds", "textures/x.ddx"],
            path => path.EndsWith("pipboyarm01.ddx", StringComparison.Ordinal));

        var pair = Assert.Single(kept);
        Assert.Equal("textures/pipboy3000/pipboyarm01.ddx", pair.Key);
        Assert.Equal("textures/pipboy3000/pipboyarm01.dds", pair.Value);
    }

    private static AssetNode Texture(string path) =>
        new(Path.GetFileName(path.Replace('/', '\\')), path, AssetNodeKind.Texture, 64);
}
