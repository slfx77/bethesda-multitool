using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Morrowind;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Npc.Morrowind;

/// <summary>
///     The shape selection Morrowind.exe applies to a part NIF (read: MW-ACTORS-READS A R2.1 to R2.7, confirmed and
///     emulated by A-verify, out/emu_find.txt), on 4.0.0.2 trees written by <see cref="MorrowindNif4002Fixture" />.
///     Each near miss is the first design's rule (ACTORS-MW-BODYPARTS 6.1: "when any shape names a slot, only those
///     naming the slot", any digit suffix, a forward walk from the root).
/// </summary>
public sealed class MorrowindPartNifTreeTests
{
    private static readonly string[] KeptChest = ["Tri Chest", "Tri Chest 0", "Tri Chest 2"];

    /// <summary>
    ///     A R2.5, R2.7: under "Bip01" the walk takes "Tri Chest", then " 0", " 1", " 2" and stops at the missing " 3":
    ///     it keeps "Tri Chest", "Tri Chest 0" and "Tri Chest 2"; "Tri Chest 1" is found but unskinned, so not kept,
    ///     and "Tri Chest 4" lies past the gap. Near misses: any digit suffix (keeps " 4"); unskinned shapes kept ("
    ///     1").
    /// </summary>
    [Fact]
    public void SuffixWalkStopsAtTheFirstMissingNumberAndKeepsSkinnedOnly()
    {
        var (tree, names) = Tree(MorrowindNif4002Fixture.SkinnedPart(("Tri Chest", true), ("Tri Chest 0", true),
            ("Tri Chest 1", false), ("Tri Chest 2", true), ("Tri Chest 4", true)));
        var start = tree.FindObject(MorrowindPartNifTree.SearchRootName);

        var kept = tree.SelectSkinnedShapes(start, "Tri Chest").Select(block => names[block]).ToArray();

        Assert.Equal(KeptChest, kept);
        Assert.True(tree.HasSkinnedGeometry);
    }

    /// <summary>
    ///     A R2.4 (emulated by A-verify on the same tree): children are walked from the LAST to the first, depth first,
    ///     and a shape whose name lacks "Tri " is compared without it: under "Bip01" [A "Tri Chest", a node holding
    ///     "tri chest", C "Chest"], "Tri Chest" finds C; [A "Tri Chest", a node holding "tri chest"] finds the nested
    ///     one. Near miss: a forward walk finds A both times.
    /// </summary>
    [Fact]
    public void ShapeSearchWalksChildrenLastToFirstAndDropsTheTriPrefix()
    {
        var nif = new MorrowindNif4002Fixture();
        var root = nif.Node("Root");
        var bip01 = nif.Node("Bip01");
        var first = nif.Shape("Tri Chest", skinBone: bip01);
        var holder = nif.Node("Holder");
        var nested = nif.Shape("tri chest", skinBone: bip01);
        var last = nif.Shape("Chest", skinBone: bip01);
        nif.Attach(root, bip01);
        nif.Attach(bip01, first, holder, last);
        nif.Attach(holder, nested);
        var (tree, _) = Tree(nif.Build(root));

        Assert.Equal(last, tree.FindShape(bip01, "Tri Chest"));
        Assert.NotEqual(first, tree.FindShape(bip01, "Tri Chest"));

        var nif2 = new MorrowindNif4002Fixture();
        var root2 = nif2.Node("Root");
        var bip2 = nif2.Node("Bip01");
        var first2 = nif2.Shape("Tri Chest", skinBone: bip2);
        var holder2 = nif2.Node("Holder");
        var nested2 = nif2.Shape("tri chest", skinBone: bip2);
        nif2.Attach(root2, bip2);
        nif2.Attach(bip2, first2, holder2);
        nif2.Attach(holder2, nested2);
        var (tree2, _) = Tree(nif2.Build(root2));

        Assert.Equal(nested2, tree2.FindShape(bip2, "Tri Chest"));
    }

    /// <summary>
    ///     A R2.6: the search starts at the part's "Bip01" object (found by its own name first, then its children in
    ///     order, ignoring case), so a skinned "Tri Chest" hanging beside "Bip01" under the root is not found. Near
    ///     miss: a search from the root finds it.
    /// </summary>
    [Fact]
    public void TheSearchStartsAtBip01()
    {
        var nif = new MorrowindNif4002Fixture();
        var root = nif.Node("Root");
        var bip01 = nif.Node("BIP01", new Vector3(0, 0, 1));
        var beside = nif.Shape("Tri Chest", skinBone: bip01);
        nif.Attach(root, bip01, beside);
        var (tree, _) = Tree(nif.Build(root));

        var start = tree.FindObject("Bip01");

        Assert.Equal(bip01, start);
        Assert.Empty(tree.SelectSkinnedShapes(start, "Tri Chest"));
        Assert.Equal(beside, tree.FindShape(root, "Tri Chest"));
    }

    /// <summary>
    ///     A R2.1, R2.2, R1.3: a NIF without a skin instance anywhere is not skinned (it draws whole, no name test); a
    ///     root that is a shape is not a node and reads as unskinned. Near miss: the first design's switch on shape
    ///     names (this unskinned part's "Tri Chest" would have made it a slot-named NIF).
    /// </summary>
    [Fact]
    public void UnskinnedAndShapeRootedNifsAreNotSkinned()
    {
        var (rigid, _) = Tree(MorrowindNif4002Fixture.SkinnedPart(("Tri Chest", false)));
        var (rootShape, _) = Tree(MorrowindNif4002Fixture.RootShapePart());

        Assert.False(rigid.HasSkinnedGeometry);
        Assert.True(rigid.RootIsNode);
        Assert.False(rootShape.HasSkinnedGeometry);
        Assert.False(rootShape.RootIsNode);
        Assert.Equal(0, rootShape.Root);
    }

    private static (MorrowindPartNifTree Tree, Dictionary<int, string> Names) Tree(byte[] data)
    {
        var nif = Assert.IsType<NifInfo>(NifParser.Parse(data));
        var tree = new MorrowindPartNifTree(data, nif);
        var names = new Dictionary<int, string>();
        for (var index = 0; index < nif.Blocks.Count; index++)
        {
            if (tree.Name(index) is { } name)
            {
                names[index] = name;
            }
        }

        return (tree, names);
    }
}
