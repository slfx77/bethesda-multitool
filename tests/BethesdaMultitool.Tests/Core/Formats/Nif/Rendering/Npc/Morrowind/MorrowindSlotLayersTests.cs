using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Morrowind;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Npc.Morrowind;

/// <summary>
///     The program's slot table (<see cref="MorrowindSlotLayers" />; read, A R3.1 to R3.5, R3.9, R3.10, A rule 6).
///     The robe and skirt sets below are copied from the reads' text (A R3.9, R3.10), not from the class.
/// </summary>
public sealed class MorrowindSlotLayersTests
{
    /// <summary>A R3.9: the robe covers these slots in layers 0 and 2.</summary>
    private static readonly int[] RobeSkinAndArmor = [3, 4, 11, 12, 13, 14, 19, 20, 21, 22];

    /// <summary>A R3.9: the robe covers these slots in layer 1 (and empties slot 3 there).</summary>
    private static readonly int[] RobeClothing = [4, 5, 11, 12, 13, 14, 19, 20, 21, 22];

    /// <summary>A R3.10: the skirt covers these slots in layers 0 and 2.</summary>
    private static readonly int[] SkirtSkinAndArmor = [4, 21, 22];

    /// <summary>A R3.10: the skirt covers these slots in layer 1 (and empties slot 4 there).</summary>
    private static readonly int[] SkirtClothing = [21, 22];

    private static readonly MorrowindSlotEntry Part =
        new(MorrowindSlotEntryState.BodyPart, "body", 3, @"c\body.nif", MorrowindPartSource.Clothing, "item");

    /// <summary>
    ///     The part writer drops a part on a Covered entry (false) and keeps the cover; the unconditional writer
    ///     replaces it. Near miss: a writer that replaces Covered (a robe would not bare its slots).
    /// </summary>
    [Fact]
    public void PlaceBodyPartRespectsCoverAndSetDoesNot()
    {
        var layers = new MorrowindSlotLayers();
        layers.Set(MorrowindPartLayer.Clothing, MorrowindPartSlot.Chest, MorrowindSlotEntry.Covered);

        var placed = layers.PlaceBodyPart(MorrowindPartLayer.Clothing, MorrowindPartSlot.Chest, Part);
        var covered = layers.Get(MorrowindPartLayer.Clothing, MorrowindPartSlot.Chest).State;
        layers.Set(MorrowindPartLayer.Clothing, MorrowindPartSlot.Chest, Part);

        Assert.False(placed);
        Assert.Equal(MorrowindSlotEntryState.Covered, covered);
        Assert.Equal(Part, layers.Get(MorrowindPartLayer.Clothing, MorrowindPartSlot.Chest));
        Assert.True(layers.PlaceBodyPart(MorrowindPartLayer.Skin, MorrowindPartSlot.Chest, Part));
    }

    /// <summary>
    ///     The robe's pre-cover over a table whose layer 1 holds a part on every slot: exactly the A R3.9 sets are
    ///     Covered, layer 1 slot 3 is Empty, every other entry is as before. Near miss: the skin-and-armor set used
    ///     for layer 1 (slot 3 Covered, slot 5 not).
    /// </summary>
    [Fact]
    public void RobePreCoverIsTheReadSets()
    {
        var layers = Filled();

        layers.PreCover(4);

        AssertLayers(layers, RobeSkinAndArmor, RobeClothing, 3);
    }

    /// <summary>
    ///     The skirt's pre-cover: exactly the A R3.10 sets, layer 1 slot 4 Empty. Near miss: the robe's sets.
    /// </summary>
    [Fact]
    public void SkirtPreCoverIsTheReadSets()
    {
        var layers = Filled();

        layers.PreCover(7);

        AssertLayers(layers, SkirtSkinAndArmor, SkirtClothing, 4);
    }

    /// <summary>A shirt (CLOT 2) pre-covers nothing. Near miss: every clothing type pre-covering.</summary>
    [Fact]
    public void OtherClothingPreCoversNothing()
    {
        var layers = Filled();

        layers.PreCover(2);

        AssertLayers(layers, [], [], -1);
    }

    /// <summary>
    ///     A Covered layer 2 above a layer-1 part draws the part (Clothing); a Covered layer 1 above a layer-0 part
    ///     draws the skin. Near miss: a cover hiding the layers below it.
    /// </summary>
    [Fact]
    public void ACoverHidesNothingBelowIt()
    {
        var layers = new MorrowindSlotLayers();
        layers.Set(MorrowindPartLayer.Armor, MorrowindPartSlot.Chest, MorrowindSlotEntry.Covered);
        layers.Set(MorrowindPartLayer.Clothing, MorrowindPartSlot.Chest, Part);
        layers.Set(MorrowindPartLayer.Clothing, MorrowindPartSlot.Groin, MorrowindSlotEntry.Covered);
        layers.Set(MorrowindPartLayer.Skin, MorrowindPartSlot.Groin, Part);

        Assert.Equal(MorrowindPartLayer.Clothing, layers.DrawnLayer(MorrowindPartSlot.Chest));
        Assert.Equal(MorrowindPartLayer.Skin, layers.DrawnLayer(MorrowindPartSlot.Groin));
        Assert.Null(layers.DrawnLayer(MorrowindPartSlot.Neck));
    }

    /// <summary>A table whose three layers hold <see cref="Part" /> on every slot.</summary>
    private static MorrowindSlotLayers Filled()
    {
        var layers = new MorrowindSlotLayers();
        for (var layer = 0; layer < 3; layer++)
        {
            for (var slot = 0; slot < MorrowindSlotTable.SlotCount; slot++)
            {
                layers.Set((MorrowindPartLayer)layer, (MorrowindPartSlot)slot, Part);
            }
        }

        return layers;
    }

    private static void AssertLayers(MorrowindSlotLayers layers, int[] skinAndArmor, int[] clothing,
        int clearedClothing)
    {
        for (var slot = 0; slot < MorrowindSlotTable.SlotCount; slot++)
        {
            var outer = skinAndArmor.Contains(slot)
                ? MorrowindSlotEntryState.Covered
                : MorrowindSlotEntryState.BodyPart;
            var middle = (slot == clearedClothing, clothing.Contains(slot)) switch
            {
                (true, _) => MorrowindSlotEntryState.Empty,
                (false, true) => MorrowindSlotEntryState.Covered,
                _ => MorrowindSlotEntryState.BodyPart
            };
            Assert.Equal(outer, layers.Get(MorrowindPartLayer.Skin, (MorrowindPartSlot)slot).State);
            Assert.Equal(middle, layers.Get(MorrowindPartLayer.Clothing, (MorrowindPartSlot)slot).State);
            Assert.Equal(outer, layers.Get(MorrowindPartLayer.Armor, (MorrowindPartSlot)slot).State);
        }
    }
}
