using BethesdaMultitool.Core.AssetBrowse;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     Pins what Select console files picks from a census (<see cref="AssetConsoleSelection.Pick" />): big-endian and
///     PlayStation 3 NIFs and all three DDX kinds, in the order the rows are given; PC-form, unrecognized and unread files
///     are left out, and the two flags say which conversions the picks need.
/// </summary>
public sealed class AssetConsoleSelectionTests
{
    /// <summary>
    ///     Every format in one listing: the five that need converting are picked in row order, which is not the census's
    ///     tree order, and a row the census never read (no candidate, or a head that did not come back) is left out.
    /// </summary>
    [Fact]
    public void Pick_TakesConsoleNifsAndDdxKindsInRowOrder()
    {
        var console = Model("console.nif");
        var ps3 = Model("ps3.nif");
        var pc = Model("pc.nif");
        var unknown = Model("unknown.nif");
        var unread = Model("unread.nif");
        var xdo = Texture("xdo.ddx");
        var xdr = Texture("xdr.ddx");
        var pzo = Texture("pzo.ddx");
        var dds = Texture("plain.dds");
        var census = new AssetConsoleFormatCensus([console, ps3, pc, unknown, unread, xdo, xdr, pzo],
            new Dictionary<AssetNode, AssetConsoleFormat>
            {
                [console] = AssetConsoleFormat.ConsoleBigEndian,
                [ps3] = AssetConsoleFormat.PlayStation3,
                [pc] = AssetConsoleFormat.PcForm,
                [unknown] = AssetConsoleFormat.Unrecognized,
                [xdo] = AssetConsoleFormat.Ddx3Xdo,
                [xdr] = AssetConsoleFormat.Ddx3Xdr,
                [pzo] = AssetConsoleFormat.Ddx3Pzo
            });

        var picked = AssetConsoleSelection.Pick([pzo, dds, unread, pc, ps3, xdo, unknown, console, xdr], census);

        Assert.Equal(new[] { pzo, ps3, xdo, console, xdr }, picked.Picks);
        Assert.True(picked.AnyNif);
        Assert.True(picked.AnyDdx);
    }

    /// <summary>The flags follow the picks only: DDX textures alone need no mesh conversion, console NIFs alone no texture one.</summary>
    [Fact]
    public void Pick_FlagsNameOnlyWhatIsPicked()
    {
        var console = Model("console.nif");
        var pc = Model("pc.nif");
        var xdr = Texture("xdr.ddx");
        var census = new AssetConsoleFormatCensus([console, pc, xdr], new Dictionary<AssetNode, AssetConsoleFormat>
        {
            [console] = AssetConsoleFormat.ConsoleBigEndian,
            [pc] = AssetConsoleFormat.PcForm,
            [xdr] = AssetConsoleFormat.Ddx3Xdr
        });

        var textures = AssetConsoleSelection.Pick([pc, xdr], census);
        Assert.Equal(new[] { xdr }, textures.Picks);
        Assert.False(textures.AnyNif);
        Assert.True(textures.AnyDdx);

        var models = AssetConsoleSelection.Pick([console, pc], census);
        Assert.Equal(new[] { console }, models.Picks);
        Assert.True(models.AnyNif);
        Assert.False(models.AnyDdx);
    }

    /// <summary>A PC source's rows give nothing to pick and neither flag; no rows give the same.</summary>
    [Fact]
    public void Pick_OfPcFormRowsIsEmpty()
    {
        var first = Model("first.nif");
        var second = Model("second.nif");
        var census = new AssetConsoleFormatCensus([first, second], new Dictionary<AssetNode, AssetConsoleFormat>
        {
            [first] = AssetConsoleFormat.PcForm,
            [second] = AssetConsoleFormat.PcForm
        });

        foreach (var picked in new[] { AssetConsoleSelection.Pick([first, second], census),
                     AssetConsoleSelection.Pick([], census) })
        {
            Assert.Empty(picked.Picks);
            Assert.False(picked.AnyNif);
            Assert.False(picked.AnyDdx);
        }
    }

    /// <summary>The census is keyed by node object: a second node with the same path is a different row and is not picked.</summary>
    [Fact]
    public void Pick_MatchesNodesByReferenceNotPath()
    {
        var listed = Model("rock.nif");
        var twin = Model("rock.nif");
        var census = new AssetConsoleFormatCensus([listed], new Dictionary<AssetNode, AssetConsoleFormat>
        {
            [listed] = AssetConsoleFormat.ConsoleBigEndian
        });

        Assert.Empty(AssetConsoleSelection.Pick([twin], census).Picks);
        Assert.Same(listed, Assert.Single(AssetConsoleSelection.Pick([listed], census).Picks));
    }

    /// <summary>A model node under meshes.</summary>
    private static AssetNode Model(string name) => new(name, @"meshes\" + name, AssetNodeKind.Model, 60);

    /// <summary>A texture node under textures.</summary>
    private static AssetNode Texture(string name) => new(name, @"textures\" + name, AssetNodeKind.Texture, 60);
}
