using BethesdaMultitool.Core.EsmView;
using Xunit;

namespace BethesdaMultitool.Tests.Core.EsmView;

/// <summary>
///     The Records tree as the Records page lists it: families and types in the tree's order, each row known by an
///     identity of its own (a FormID can be listed twice), each type filled once, when the page first reads it.
/// </summary>
public sealed class RecordsPageCatalogTests
{
    private static EsmBrowserNode Node(string name, string? formId = null, int? count = null) =>
        new() { DisplayName = name, FormIdHex = formId, Count = count };

    private static EsmBrowserNode With(EsmBrowserNode parent, params EsmBrowserNode[] children)
    {
        foreach (var child in children)
        {
            parent.Children.Add(child);
        }

        return parent;
    }

    /// <summary>
    ///     A category is a family of its types, in order, with their counts; a category without types is left out. Fails
    ///     a catalog that keys types by their name alone (two categories can share a type name).
    /// </summary>
    [Fact]
    public void Families_follow_the_tree()
    {
        var loaded = new List<string>();
        var catalog = new RecordsPageCatalog(
            [
                With(Node("Items"), Node("Weapons", count: 2), Node("Misc", count: 1)),
                With(Node("Placed References"), Node("Misc", count: 5)),
                Node("Empty")
            ],
            category => loaded.Add(category.DisplayName), _ => { });

        catalog.Load();

        Assert.Equal(["Items", "Placed References", "Empty"], loaded);
        Assert.Equal(["Items", "Placed References"], catalog.Families.Select(family => family.Name));
        Assert.Equal(["Items/Weapons", "Items/Misc"], catalog.Families[0].Types.Select(type => type.Id));
        Assert.Equal(("Placed References/Misc", 5), (catalog.Families[1].Types[0].Id, catalog.Families[1].Types[0].Count));
        Assert.Equal("Items/Weapons", catalog.First!.Id);
    }

    /// <summary>
    ///     A FormID listed twice gets a second identity, a row without a FormID one of its own; each identity finds its
    ///     type and its node again, and a type is filled once however often it is read. Fails a catalog that knows a row
    ///     by its FormID (the second placement would open the first).
    /// </summary>
    [Fact]
    public void Rows_are_known_by_an_identity_of_their_own()
    {
        var first = Node("Doc Mitchell", "0x00000014");
        var second = Node("Doc Mitchell", "0x00000014");
        var gap = Node("Recoverable gap");
        var typeNode = With(Node("REFR", count: 3), first, second, gap);
        var reads = 0;
        var catalog = new RecordsPageCatalog([With(Node("Placed References"), typeNode)], _ => { }, _ => reads++);
        catalog.Load();
        var type = catalog.Families.Single().Types.Single();

        var rows = catalog.Read(type);
        _ = catalog.Read(type);

        Assert.Equal(["0x00000014", "0x00000014#2", "row"], rows.Select(row => row.Id));
        Assert.Equal(1, reads);
        Assert.Same(second, catalog.Node("0x00000014#2"));
        Assert.Same(type, catalog.TypeOf("row"));
        Assert.Null(catalog.TypeOf("0x00000015"));
    }

    /// <summary>
    ///     A record node found by the window's FormID index is located under its type, read on demand; a node of another
    ///     type, or a type the page does not list, is not. Fails a catalog that locates by FormID text.
    /// </summary>
    [Fact]
    public void A_record_node_is_located_under_its_type()
    {
        var doc = Node("Doc Mitchell", "0x00000014");
        var twin = Node("Doc Mitchell", "0x00000014");
        var npcs = With(Node("NPCs", count: 1), doc);
        var placed = With(Node("ACHR", count: 1), twin);
        var catalog = new RecordsPageCatalog([With(Node("Actors"), npcs), With(Node("Placed References"), placed)], _ => { }, _ => { });
        catalog.Load();

        var located = catalog.Locate(placed, twin);

        Assert.Equal(("Placed References/ACHR", "0x00000014"), (located!.Value.Type.Id, located.Value.Id));
        Assert.Null(catalog.Locate(npcs, twin));
        Assert.Null(catalog.Locate(Node("Unlisted"), doc));
    }
}
