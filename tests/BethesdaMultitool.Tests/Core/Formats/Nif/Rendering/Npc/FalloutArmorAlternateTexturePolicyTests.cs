using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Assembly;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Textures;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Npc;

/// <summary>
///     The Fallout 3 / New Vegas worn-armor alternate-texture rule, which is OURS (the engine's
///     TESModelTextureSwap::SwapTexturesRecurse is not read), on a hand-laid BS 34 model whose block order, child
///     order and shape names all disagree: blocks 0 NiNode "Root" [2, 1], 1 NiTriShape "Arms", 2 NiNode "Torso"
///     [3, 4], 3 and 4 NiTriShape "PipBoyOn". Child-array depth-first geometry order is 3, 4, 1.
/// </summary>
public sealed class FalloutArmorAlternateTexturePolicyTests
{
    /// <summary>Depth-first through child arrays: ordinal 0 is block 3, 1 is block 4, 2 is block 1.</summary>
    private static readonly (int BlockIndex, string Name)[] ExpectedGeometryOrder =
    [
        (3, "PipBoyOn"),
        (4, "PipBoyOn"),
        (1, "Arms")
    ];

    /// <summary>The outcome of each of the seven entries of the mixed list, in stored order.</summary>
    private static readonly FalloutAlternateTextureMatch[] ExpectedMixedMatches =
    [
        FalloutAlternateTextureMatch.IndexAndName,
        FalloutAlternateTextureMatch.UniqueName,
        FalloutAlternateTextureMatch.AmbiguousName,
        FalloutAlternateTextureMatch.NoGeometryWithName,
        FalloutAlternateTextureMatch.TextureSetZero,
        FalloutAlternateTextureMatch.TextureSetUnavailable,
        FalloutAlternateTextureMatch.TextureSetEmpty
    ];

    /// <summary>The re-textured block of each entry of the mixed list, or -1.</summary>
    private static readonly int[] ExpectedMixedBlocks = [4, 1, -1, -1, -1, -1, -1];

    /// <summary>The blocks the mixed list re-textures.</summary>
    private static readonly int[] ExpectedMixedKeys = [1, 4];

    /// <summary>
    ///     The walk follows child arrays depth-first from the footer root. Near misses: block order would give
    ///     1, 3, 4; breadth-first would give 1 before 3 and 4.
    /// </summary>
    [Fact]
    public void TryGeometryOrder_WalksChildArraysDepthFirst()
    {
        var (data, info) = Fixture();

        var order = FalloutArmorAlternateTexturePolicy.TryGeometryOrder(data, info);

        Assert.NotNull(order);
        Assert.Equal(ExpectedGeometryOrder, order);
    }

    /// <summary>
    ///     Index and name, then the unique name; ambiguous names, missing names and unusable TXSTs are counted and
    ///     not applied. Near misses: name only (block 3 would become a key through e1 and e3); index only (e2 would
    ///     re-texture block 3, e4 block 1 under the name "UpperBody"); case-sensitive names (e2 not applied).
    /// </summary>
    [Fact]
    public void Resolve_AppliesIndexAndNameThenUniqueNameAndCountsTheRest()
    {
        var (data, info) = Fixture();
        var t1 = new TextureSetRecord
        {
            FormId = 0x100,
            DiffuseTexture = @"Armor\T1.dds",
            NormalTexture = @"Armor\T1_n.dds"
        };
        var t2 = new TextureSetRecord
        {
            FormId = 0x200,
            DiffuseTexture = @"Armor\T2.dds"
        };
        var empty = new TextureSetRecord { FormId = 0x100 };
        KeyValuePair<AlternateTextureEntry, TextureSetRecord?>[] entries =
        [
            Entry("PipBoyOn", 0x100, 1, t1),
            Entry("arms", 0x100, 0, t1),
            Entry("PipBoyOn", 0x200, 9, t2),
            Entry("UpperBody", 0x100, 2, t1),
            Entry("Arms", 0, 2, null),
            Entry("Arms", 0x300, 2, null),
            Entry("PipBoyOn", 0x100, 2, empty)
        ];

        var swap = FalloutArmorAlternateTexturePolicy.Resolve(data, info, entries);

        Assert.Equal(ExpectedMixedMatches, swap.Outcomes.Select(outcome => outcome.Match));
        Assert.Equal(ExpectedMixedBlocks, swap.Outcomes.Select(outcome => outcome.BlockIndex));
        Assert.Equal(ExpectedMixedKeys, swap.OverridesByBlock.Keys.Order());
        Assert.Equal(
            new ShapeTextureOverride(@"textures\armor\t1.dds", @"textures\armor\t1_n.dds", 0x100, 1),
            swap.OverridesByBlock[4]);
        Assert.Equal(
            new ShapeTextureOverride(@"textures\armor\t1.dds", @"textures\armor\t1_n.dds", 0x100, 0),
            swap.OverridesByBlock[1]);
    }

    /// <summary>
    ///     A shape that carries the entry's name only with a trailing ":0" is counted apart and NOT applied (exact
    ///     names: the main session's ruling on OD1). Near miss: silently stripping the suffix.
    /// </summary>
    [Fact]
    public void Resolve_SplitSuffixIsCountedApartAndNotApplied()
    {
        var builder = new NifTestFileBuilder(false, 34);
        var root = builder.AddString("Root");
        var upperBody = builder.AddString("UpperBody:0");
        builder.AddBlock("NiNode", writer => NifTestBlockLayouts.Node(writer, 34, root, [1]));
        builder.AddBlock("NiTriShape", writer => NifTestBlockLayouts.GeometryShape(writer, 34, upperBody, -1));
        var data = builder.Build();
        var info = Assert.IsType<NifInfo>(NifParser.Parse(data));

        var swap = FalloutArmorAlternateTexturePolicy.Resolve(data, info, [Entry("UpperBody", 0x100, 0, T1())]);

        var outcome = Assert.Single(swap.Outcomes);
        Assert.Equal(FalloutAlternateTextureMatch.NameOnlyWithSplitSuffix, outcome.Match);
        Assert.Equal(-1, outcome.BlockIndex);
        Assert.Empty(swap.OverridesByBlock);
    }

    /// <summary>
    ///     A model that cannot be walked (two footer roots, a node that lists itself as a child, user version 12)
    ///     refuses every entry. Near miss: a partial walk that applies part of the list.
    /// </summary>
    [Theory]
    [InlineData("two-roots")]
    [InlineData("self-child")]
    [InlineData("user-version-12")]
    public void Resolve_UnwalkableModel_RefusesEveryEntry(string mutation)
    {
        var (data, info) = Fixture(mutation);

        Assert.Null(FalloutArmorAlternateTexturePolicy.TryGeometryOrder(data, info));
        var swap = FalloutArmorAlternateTexturePolicy.Resolve(data, info,
            [Entry("PipBoyOn", 0x100, 1, T1()), Entry("Arms", 0x100, 2, T1())]);
        Assert.All(swap.Outcomes,
            outcome => Assert.Equal(FalloutAlternateTextureMatch.GeometryOrderUnavailable, outcome.Match));
        Assert.Equal(2, swap.Outcomes.Count);
        Assert.Empty(swap.OverridesByBlock);
    }

    /// <summary>
    ///     Only the re-textured block changes, and an empty TXST slot keeps the model's path. Near misses: clearing
    ///     the normal when the slot is empty; matching by shape name (both submeshes are named "a").
    /// </summary>
    [Fact]
    public void Apply_ReplacesOnlyTheReTexturedBlockAndKeepsAnEmptySlot()
    {
        var swapped = Submesh(4);
        var untouched = Submesh(3);
        var swap = new FalloutArmorTextureSwap(
            new Dictionary<int, ShapeTextureOverride> { [4] = new ShapeTextureOverride(@"textures\t.dds", null) },
            []);

        FalloutArmorAlternateTexturePolicy.Apply(swapped, swap);
        FalloutArmorAlternateTexturePolicy.Apply(untouched, swap);

        Assert.Equal(@"textures\t.dds", swapped.DiffuseTexturePath);
        Assert.Equal(@"textures\x_n.dds", swapped.NormalMapTexturePath);
        Assert.Equal(@"textures\x.dds", untouched.DiffuseTexturePath);
        Assert.Equal(@"textures\x_n.dds", untouched.NormalMapTexturePath);
    }

    /// <summary>
    ///     An item without a list (every game but Fallout 3 and New Vegas, and a model with no list) takes no swap
    ///     and reads no geometry.
    /// </summary>
    [Fact]
    public void Resolve_ItemWithoutList_IsNone()
    {
        var (data, info) = Fixture();
        var item = new EquippedItem { MeshPath = @"meshes\m.nif" };

        Assert.Same(FalloutArmorTextureSwap.None, FalloutArmorAlternateTexturePolicy.Resolve(data, info, item));
    }

    private static KeyValuePair<AlternateTextureEntry, TextureSetRecord?> Entry(string name, uint textureSet,
        int index, TextureSetRecord? texture) =>
        new(new AlternateTextureEntry(name, textureSet, index), texture);

    private static TextureSetRecord T1() => new()
    {
        FormId = 0x100,
        DiffuseTexture = @"Armor\T1.dds",
        NormalTexture = @"Armor\T1_n.dds"
    };

    private static RenderableSubmesh Submesh(int block) => new()
    {
        ShapeName = "a",
        Positions = [0, 0, 0, 1, 0, 0, 0, 1, 0],
        Triangles = [0, 1, 2],
        SourceBlockIndex = block,
        DiffuseTexturePath = @"textures\x.dds",
        NormalMapTexturePath = @"textures\x_n.dds"
    };

    /// <summary>Writes the five-block fixture, optionally with one unwalkable mutation.</summary>
    private static (byte[] Data, NifInfo Info) Fixture(string? mutation = null)
    {
        var builder = new NifTestFileBuilder(false, 34, mutation == "user-version-12" ? 12u : 11u);
        var root = builder.AddString("Root");
        var arms = builder.AddString("Arms");
        var torso = builder.AddString("Torso");
        var pipBoyOn = builder.AddString("PipBoyOn");
        builder.AddBlock("NiNode", writer => NifTestBlockLayouts.Node(writer, 34, root, [2, 1]));
        builder.AddBlock("NiTriShape", writer => NifTestBlockLayouts.GeometryShape(writer, 34, arms, -1));
        builder.AddBlock("NiNode",
            writer => NifTestBlockLayouts.Node(writer, 34, torso, mutation == "self-child" ? [2] : [3, 4]));
        builder.AddBlock("NiTriShape", writer => NifTestBlockLayouts.GeometryShape(writer, 34, pipBoyOn, -1));
        builder.AddBlock("NiTriShape", writer => NifTestBlockLayouts.GeometryShape(writer, 34, pipBoyOn, -1));
        if (mutation == "two-roots")
        {
            builder.WithFooterRootsOverride(0, 2);
        }

        var data = builder.Build();
        return (data, Assert.IsType<NifInfo>(NifParser.Parse(data)));
    }
}
