using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Morrowind;
using BethesdaMultitool.Core.Formats.Tes3;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Npc.Morrowind;

/// <summary>
///     Morrowind.exe's slot tables (<see cref="MorrowindSlotTable" />, values read as program data) pinned against
///     two independent sources: the slot nodes of the skeletons base_anim.nif and base_animKnA.nif (the
///     ACTORS-MW-BODYPARTS design's skeletons_mw.json, measured: M14) and xEdit's INDX labels
///     (<see cref="Tes3RecordLabels.BodyPart" />).
/// </summary>
public sealed class MorrowindSlotTableTests
{
    /// <summary>
    ///     The slot nodes of the skeletons (skeletons_mw.json: every NiNode of base_anim.nif that carries a "Tri"
    ///     placeholder, plus Weapon Bone and Shield Bone, and base_animKnA.nif's Tail), sorted.
    /// </summary>
    private static readonly string[] SkeletonSlotNodes =
    [
        "Chest",
        "Groin",
        "Head",
        "Left Ankle",
        "Left Clavicle",
        "Left Foot",
        "Left Forearm",
        "Left Hand",
        "Left Knee",
        "Left Upper Arm",
        "Left Upper Leg",
        "Left Wrist",
        "Neck",
        "Right Ankle",
        "Right Clavicle",
        "Right Foot",
        "Right Forearm",
        "Right Hand",
        "Right Knee",
        "Right Upper Arm",
        "Right Upper Leg",
        "Right Wrist",
        "Shield Bone",
        "Tail",
        "Weapon Bone"
    ];

    private static readonly int[] SkinParts = [2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 14];

    private static readonly MorrowindPartSlot[] HandSlots = [MorrowindPartSlot.RightHand, MorrowindPartSlot.LeftHand];

    /// <summary>
    ///     Every slot's node is one of the 25 names, and the 25 names are the skeletons' slot nodes. Near miss: a
    ///     pauldron mapped to a "Right Pauldron" node (no skeleton has one).
    /// </summary>
    [Fact]
    public void SlotNodesMatchTheSkeletonsSlotNodeNames()
    {
        Assert.Equal(SkeletonSlotNodes, MorrowindSlotTable.NodeNames.Order(StringComparer.Ordinal));
        for (var slot = 0; slot < MorrowindSlotTable.SlotCount; slot++)
        {
            Assert.Contains(MorrowindSlotTable.NodeName((MorrowindPartSlot)slot), SkeletonSlotNodes);
        }
    }

    /// <summary>
    ///     The slot enum follows xEdit's INDX labels, value for value, and the composed map gives the named nodes.
    ///     Near miss: an off-by-one slot index (Shield at 9 would give "Left Wrist" for slot 9's label).
    /// </summary>
    [Fact]
    public void SlotOrderMatchesXEditLabels()
    {
        Assert.Equal(27, Enum.GetValues<MorrowindPartSlot>().Length);
        for (var value = 0; value < MorrowindSlotTable.SlotCount; value++)
        {
            Assert.Equal(Tes3RecordLabels.BodyPart(value).Replace(" ", "", StringComparison.Ordinal),
                ((MorrowindPartSlot)value).ToString());
        }

        Assert.Equal("Chest", MorrowindSlotTable.NodeName(MorrowindPartSlot.Chest));
        Assert.Equal("Groin", MorrowindSlotTable.NodeName(MorrowindPartSlot.Skirt));
        Assert.Equal("Head", MorrowindSlotTable.NodeName(MorrowindPartSlot.Hair));
        Assert.Equal("Shield Bone", MorrowindSlotTable.NodeName(MorrowindPartSlot.Shield));
        Assert.Equal("Left Clavicle", MorrowindSlotTable.NodeName(MorrowindPartSlot.LeftPauldron));
        Assert.Equal("Right Clavicle", MorrowindSlotTable.NodeName(MorrowindPartSlot.RightPauldron));
        Assert.Equal("Weapon Bone", MorrowindSlotTable.NodeName(MorrowindPartSlot.Weapon));
        Assert.Equal("Tail", MorrowindSlotTable.NodeName(MorrowindPartSlot.Tail));
        Assert.Equal("Left Forearm", MorrowindSlotTable.NodeName(MorrowindPartSlot.LeftForearm));
    }

    /// <summary>Near miss: the sides inverted (left 0, right 1).</summary>
    [Fact]
    public void SidesAreRightZeroLeftOne()
    {
        Assert.Equal(0, MorrowindSlotTable.Side(MorrowindPartSlot.RightHand));
        Assert.Equal(1, MorrowindSlotTable.Side(MorrowindPartSlot.LeftForearm));
        Assert.Equal(1, MorrowindSlotTable.Side(MorrowindPartSlot.LeftPauldron));
        Assert.Equal(-1, MorrowindSlotTable.Side(MorrowindPartSlot.Head));
        Assert.Equal(-1, MorrowindSlotTable.Side(MorrowindPartSlot.Weapon));
        Assert.Equal(0, MorrowindSlotTable.Side(MorrowindPartSlot.Shield));
    }

    /// <summary>
    ///     20 rows over parts 2..12 and 14; the hands fill slots 6 and 7. A sided slot's row carries the side the
    ///     node table gives that slot (0 right, 1 left); the four rows whose node has no side there (-1: neck,
    ///     chest, groin, tail) store 0 in the skin table: measured, two tables of the program with two spellings
    ///     of "no side" (build 14 failed an assertion that they agree on every row). Near miss: a clavicle row
    ///     (part 13: no race has one).
    /// </summary>
    [Fact]
    public void SkinRowsCoverParts2To12And14Only()
    {
        var rows = MorrowindSlotTable.SkinRows;

        Assert.Equal(20, rows.Length);
        Assert.Equal(SkinParts, rows.Select(row => row.BodyPart).Distinct().Order());
        Assert.Equal(HandSlots, rows.Where(row => row.BodyPart == 5).Select(row => row.Slot));
        Assert.All(rows, row => Assert.Equal(Math.Max(0, MorrowindSlotTable.Side(row.Slot)), row.Side));
        Assert.Equal(4, rows.Count(row => MorrowindSlotTable.Side(row.Slot) < 0));
    }

    /// <summary>
    ///     A R2.3: "Tri " + the side of the slot's node + the BODY's part name: the shield slot (Shield Bone, side 0)
    ///     with a part-6 BODY searches "Tri Right Wrist", the hair slot with a hair BODY "Tri Hair", the left pauldron
    ///     (Left Clavicle, side 1) with a part-13 BODY "Tri Left Clavicle"; a part outside 0..14 has no name. B rule
    ///     5: creature shapes "Tri Shadow..." and "Tri Bip..." are hidden, "Tri Bounding Box", "Tri EditorMarker" and
    ///     a null name are not. Near misses: the slot node's name ("Tri Shield Bone", "Tri Head" for the hair);
    ///     MW-ACTORS-PLAN's helper list hiding "Tri Bounding Box".
    /// </summary>
    [Fact]
    public void ShapeNamesMatchWithOrWithoutIndex()
    {
        Assert.Equal("Tri Right Wrist", MorrowindSlotTable.ShapeBaseName(MorrowindPartSlot.Shield, 6));
        Assert.Equal("Tri Hair", MorrowindSlotTable.ShapeBaseName(MorrowindPartSlot.Hair, 1));
        Assert.Equal("Tri Left Hand", MorrowindSlotTable.ShapeBaseName(MorrowindPartSlot.LeftHand, 5));
        Assert.Equal("Tri Chest", MorrowindSlotTable.ShapeBaseName(MorrowindPartSlot.Chest, 3));
        Assert.Equal("Tri Left Clavicle", MorrowindSlotTable.ShapeBaseName(MorrowindPartSlot.LeftPauldron, 13));
        Assert.Equal("", MorrowindSlotTable.ShapeBaseName(MorrowindPartSlot.Head, 15));
        Assert.True(MorrowindSlotTable.IsCreatureShapeHiddenByName("Tri ShadowCavemudcrab"));
        Assert.True(MorrowindSlotTable.IsCreatureShapeHiddenByName("tri bip01"));
        Assert.False(MorrowindSlotTable.IsCreatureShapeHiddenByName("Tri Bounding Box"));
        Assert.False(MorrowindSlotTable.IsCreatureShapeHiddenByName(null));
        Assert.False(MorrowindSlotTable.IsCreatureShapeHiddenByName("Tri EditorMarker"));
    }
}
