namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Morrowind;

/// <summary>
///     The program's slot table of an NPC (read, A R3.1): three layers (skin, clothing, armor: the BODY's BYDT type)
///     x 27 slots, each entry Empty, Covered (the program's -1), a BODY part or a light. Two writers (read, A R3.3 to
///     R3.5): <see cref="Set" /> writes unconditionally (0x472ea0 with flag 1); <see cref="PlaceBodyPart" /> drops
///     the part when the entry is Covered and replaces anything else (0x473cb0). Per slot the highest layer holding
///     a part or a light is drawn (read, A R3.2, B R9-1, A rule 6). Read for the Steam executable only.
/// </summary>
internal sealed class MorrowindSlotLayers
{
    /// <summary>The robe's pre-cover of layers 0 and 2 (read, A R3.9).</summary>
    internal static readonly int[] RobeCoverSkinAndArmor = [3, 4, 11, 12, 13, 14, 19, 20, 21, 22];

    /// <summary>The robe's pre-cover of layer 1 (read, A R3.9).</summary>
    internal static readonly int[] RobeCoverClothing = [4, 11, 12, 13, 14, 19, 20, 21, 22, 5];

    /// <summary>The skirt's pre-cover of layers 0 and 2 (read, A R3.10).</summary>
    internal static readonly int[] SkirtCoverSkinAndArmor = [4, 21, 22];

    /// <summary>The skirt's pre-cover of layer 1 (read, A R3.10).</summary>
    internal static readonly int[] SkirtCoverClothing = [21, 22];

    /// <summary>The layer-1 slot the robe empties (read, A R3.9).</summary>
    internal const int RobeClearClothing = 3;

    /// <summary>The layer-1 slot the skirt empties (read, A R3.10).</summary>
    internal const int SkirtClearClothing = 4;

    private const int LayerCount = 3;
    private const int RobeClothingType = 4;
    private const int SkirtClothingType = 7;
    private const int GreavesArmorType = 4;

    private static readonly MorrowindPartLayer[] SkinAndArmorLayers =
        [MorrowindPartLayer.Skin, MorrowindPartLayer.Armor];

    private readonly MorrowindSlotEntry[,] _entries =
        new MorrowindSlotEntry[LayerCount, MorrowindSlotTable.SlotCount];

    /// <summary>A table with every entry Empty.</summary>
    internal MorrowindSlotLayers()
    {
        for (var layer = 0; layer < LayerCount; layer++)
        {
            ClearLayer((MorrowindPartLayer)layer);
        }
    }

    /// <summary>The entry of one layer of one slot.</summary>
    internal MorrowindSlotEntry Get(MorrowindPartLayer layer, MorrowindPartSlot slot)
    {
        return _entries[(int)layer, (int)slot];
    }

    /// <summary>
    ///     Every slot of <paramref name="layer" /> Empty (read, A R5.5 for layer 0, A R3.6 for layers 1 and 2).
    /// </summary>
    internal void ClearLayer(MorrowindPartLayer layer)
    {
        for (var slot = 0; slot < MorrowindSlotTable.SlotCount; slot++)
        {
            _entries[(int)layer, slot] = MorrowindSlotEntry.Empty;
        }
    }

    /// <summary>0x472ea0 with flag 1: writes <paramref name="entry" /> whatever the slot holds (A R3.5).</summary>
    internal void Set(MorrowindPartLayer layer, MorrowindPartSlot slot, MorrowindSlotEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        _entries[(int)layer, (int)slot] = entry;
    }

    /// <summary>
    ///     0x473cb0: drops the part (returns false) when the entry is Covered, replaces anything else (read, A R3.3,
    ///     R3.4).
    /// </summary>
    internal bool PlaceBodyPart(MorrowindPartLayer layer, MorrowindPartSlot slot, MorrowindSlotEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        if (_entries[(int)layer, (int)slot].State == MorrowindSlotEntryState.Covered)
        {
            return false;
        }

        _entries[(int)layer, (int)slot] = entry;
        return true;
    }

    /// <summary>
    ///     An item part without a BODY (read, A R3.5): Covered over layers 2, 1, 0 for an ARMO, over 1, 0 for a CLOT,
    ///     and layer 2 too for a robe (CLOT 4). An ARMO of type 4 (greaves) takes the robe branch as well and writes
    ///     layer 2 a second time: no effect.
    /// </summary>
    internal void CoverWithoutBodyPart(MorrowindPartSlot slot, MorrowindEquipmentKind kind, int itemType)
    {
        if (kind == MorrowindEquipmentKind.Armor)
        {
            Set(MorrowindPartLayer.Armor, slot, MorrowindSlotEntry.Covered);
        }

        Set(MorrowindPartLayer.Clothing, slot, MorrowindSlotEntry.Covered);
        Set(MorrowindPartLayer.Skin, slot, MorrowindSlotEntry.Covered);
        var robeBranch = kind == MorrowindEquipmentKind.Clothing
            ? itemType == RobeClothingType
            : kind == MorrowindEquipmentKind.Armor && itemType == GreavesArmorType;
        if (robeBranch)
        {
            Set(MorrowindPartLayer.Armor, slot, MorrowindSlotEntry.Covered);
        }
    }

    /// <summary>
    ///     The pre-cover of a robe (CLOT 4, read A R3.9) or a skirt (CLOT 7, read A R3.10) before its parts are
    ///     placed: Covered over its sets, and one layer-1 slot set Empty. Any other type: nothing.
    /// </summary>
    internal void PreCover(int clothingType)
    {
        switch (clothingType)
        {
            case RobeClothingType:
                Cover(RobeCoverSkinAndArmor, RobeCoverClothing, RobeClearClothing);
                break;
            case SkirtClothingType:
                Cover(SkirtCoverSkinAndArmor, SkirtCoverClothing, SkirtClearClothing);
                break;
        }
    }

    /// <summary>
    ///     The layer the slot draws (read, A R3.2, B R9-1, A rule 6): layer 2 when it holds a BODY part or a light,
    ///     else layer 1 when it holds a BODY part, else layer 0 when it holds one; null when none does. A Covered
    ///     entry hides nothing by itself.
    /// </summary>
    internal MorrowindPartLayer? DrawnLayer(MorrowindPartSlot slot)
    {
        if (Get(MorrowindPartLayer.Armor, slot).State is MorrowindSlotEntryState.BodyPart or
            MorrowindSlotEntryState.Light)
        {
            return MorrowindPartLayer.Armor;
        }

        if (Get(MorrowindPartLayer.Clothing, slot).State == MorrowindSlotEntryState.BodyPart)
        {
            return MorrowindPartLayer.Clothing;
        }

        return Get(MorrowindPartLayer.Skin, slot).State == MorrowindSlotEntryState.BodyPart
            ? MorrowindPartLayer.Skin
            : null;
    }

    /// <summary>The 27 slots in slot order, each with its three layers and its drawn layer.</summary>
    internal IReadOnlyList<MorrowindSlotState> Snapshot()
    {
        var states = new List<MorrowindSlotState>(MorrowindSlotTable.SlotCount);
        for (var index = 0; index < MorrowindSlotTable.SlotCount; index++)
        {
            var slot = (MorrowindPartSlot)index;
            MorrowindSlotEntry[] layers =
            [
                Get(MorrowindPartLayer.Skin, slot),
                Get(MorrowindPartLayer.Clothing, slot),
                Get(MorrowindPartLayer.Armor, slot)
            ];
            states.Add(new MorrowindSlotState(slot, layers, DrawnLayer(slot)));
        }

        return states;
    }

    private void Cover(int[] skinAndArmor, int[] clothing, int clearClothing)
    {
        foreach (var layer in SkinAndArmorLayers)
        {
            foreach (var slot in skinAndArmor)
            {
                Set(layer, (MorrowindPartSlot)slot, MorrowindSlotEntry.Covered);
            }
        }

        foreach (var slot in clothing)
        {
            Set(MorrowindPartLayer.Clothing, (MorrowindPartSlot)slot, MorrowindSlotEntry.Covered);
        }

        Set(MorrowindPartLayer.Clothing, (MorrowindPartSlot)clearClothing, MorrowindSlotEntry.Empty);
    }
}
