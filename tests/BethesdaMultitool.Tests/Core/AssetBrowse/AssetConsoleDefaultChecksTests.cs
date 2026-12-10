using BethesdaMultitool.Core.AssetBrowse;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     Pins the source's default console checks (<see cref="AssetConsoleDefaultChecks.Decide" />): every console model
///     and DDX texture of the whole source in tree order, and nothing for a PC source, while anything is checked, or
///     once any check changed since the source was attached.
/// </summary>
public sealed class AssetConsoleDefaultChecksTests
{
    /// <summary>
    ///     An untouched source with nothing checked gets its console models and DDX textures of every kind, in the
    ///     candidates' tree order; PC-form, unrecognized and unread files stay unchecked.
    /// </summary>
    [Fact]
    public void Decide_ChecksTheWholeConsoleSetInTreeOrder()
    {
        var pzo = Texture("a.ddx");
        var console = Model("b.nif");
        var pc = Model("c.nif");
        var unknown = Model("d.nif");
        var unread = Model("e.nif");
        var ps3 = Model("f.nif");
        var xdr = Texture("g.ddx");
        var xdo = Texture("h.ddx");
        var census = new AssetConsoleFormatCensus([pzo, console, pc, unknown, unread, ps3, xdr, xdo],
            new Dictionary<AssetNode, AssetConsoleFormat>
            {
                [pzo] = AssetConsoleFormat.Ddx3Pzo,
                [console] = AssetConsoleFormat.ConsoleBigEndian,
                [pc] = AssetConsoleFormat.PcForm,
                [unknown] = AssetConsoleFormat.Unrecognized,
                [ps3] = AssetConsoleFormat.PlayStation3,
                [xdr] = AssetConsoleFormat.Ddx3Xdr,
                [xdo] = AssetConsoleFormat.Ddx3Xdo
            });

        var defaults = AssetConsoleDefaultChecks.Decide(census, census.Candidates, 0, false);

        Assert.Equal(new[] { pzo, console, ps3, xdr, xdo }, defaults);
    }

    /// <summary>A PC source has no console file: nothing is checked, so no setting changes either.</summary>
    [Fact]
    public void Decide_OfAPcSourceIsEmpty()
    {
        var first = Model("first.nif");
        var second = Model("second.nif");
        var census = new AssetConsoleFormatCensus([first, second], new Dictionary<AssetNode, AssetConsoleFormat>
        {
            [first] = AssetConsoleFormat.PcForm,
            [second] = AssetConsoleFormat.PcForm
        });

        Assert.Empty(AssetConsoleDefaultChecks.Decide(census, census.Candidates, 0, false));
    }

    /// <summary>
    ///     The person has had a say: a file is checked (even one that is no console file), or a check changed since
    ///     the attach (even back to none). Near miss: the default run over a selection the person made.
    /// </summary>
    [Theory]
    [InlineData(1, false)]
    [InlineData(250, false)]
    [InlineData(0, true)]
    [InlineData(3, true)]
    public void Decide_IsEmptyOnceThePersonHasChecked(int selectedCount, bool touched)
    {
        var console = Model("console.nif");
        var census = new AssetConsoleFormatCensus([console], new Dictionary<AssetNode, AssetConsoleFormat>
        {
            [console] = AssetConsoleFormat.ConsoleBigEndian
        });

        Assert.Empty(AssetConsoleDefaultChecks.Decide(census, census.Candidates, selectedCount, touched));
    }

    /// <summary>A source with no candidate (its census read nothing) gives nothing.</summary>
    [Fact]
    public void Decide_OfAnEmptyCensusIsEmpty()
    {
        var census = new AssetConsoleFormatCensus([], new Dictionary<AssetNode, AssetConsoleFormat>());

        Assert.Empty(AssetConsoleDefaultChecks.Decide(census, census.Candidates, 0, false));
    }

    /// <summary>A model node under meshes.</summary>
    private static AssetNode Model(string name) => new(name, @"meshes\" + name, AssetNodeKind.Model, 60);

    /// <summary>A texture node under textures.</summary>
    private static AssetNode Texture(string name) => new(name, @"textures\" + name, AssetNodeKind.Texture, 60);
}
