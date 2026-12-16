namespace BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;

/// <summary>
///     Dresses a Fallout 4 actor as the game does (BipedAnim::InitNaked and SetBipedPart, 1.10.155): first the naked
///     body, then every worn armature in outfit order, each on the body slots of its record. A piece takes off what
///     it covers, but the slot keeps the skin texture set it was given last, so clothes show the wearer's own skin.
/// </summary>
internal sealed class Fallout4BodySlots
{
    private const int SlotCount = 32;
    private readonly Slot[] _slots = new Slot[SlotCount];

    /// <summary>
    ///     The armor records of an outfit that stay on. The game equips them in order, and each one takes off every
    ///     earlier one that shares a slot with it (Actor::AddWornItem).
    /// </summary>
    /// <param name="outfit">The outfit's armor records in stored order.</param>
    /// <param name="armorSlots">The body slots of a record; 0 when they are not known.</param>
    internal static IReadOnlyList<uint> StayOn(IEnumerable<uint> outfit, Func<uint, uint> armorSlots)
    {
        var worn = new List<uint>();
        foreach (var armor in outfit)
        {
            var slots = armorSlots(armor);
            worn.RemoveAll(earlier => earlier == armor || (armorSlots(earlier) & slots) != 0);
            worn.Add(armor);
        }
        return worn;
    }

    /// <summary>The pieces that are drawn, each with the skin texture set of its slot: the clothes, then the body.</summary>
    internal static IReadOnlyList<EquippedItem> Dress(IReadOnlyList<EquippedItem> body, IReadOnlyList<EquippedItem> clothes)
    {
        var slots = new Fallout4BodySlots();
        foreach (var piece in body.Concat(clothes))
        {
            slots.PutOn(piece);
        }
        // A piece is drawn once, from the first slot that its armor record has too.
        var skin = slots._slots.Where(static slot => slot is { Piece: not null, IsDrawn: true })
            .ToDictionary(static slot => slot.Piece!, static slot => slot.Skin);
        return clothes.Concat(body).Where(skin.ContainsKey).Select(piece => WithSkin(piece, skin[piece])).ToArray();
    }

    /// <summary>The piece with the skin texture set of another armature; the same piece when that is null.</summary>
    internal static EquippedItem WithSkin(EquippedItem piece, FalloutActorArmature? skin)
    {
        var own = piece.FalloutArmature!;
        if (skin is null || skin.TextureSetFormId == own.TextureSetFormId)
        {
            return piece;
        }
        var dressed = new EquippedItem
        {
            MeshPath = piece.MeshPath,
            BipedFlags = piece.BipedFlags,
            IsPowerArmor = piece.IsPowerArmor,
            AttachmentMode = piece.AttachmentMode,
            FalloutArmature = own with { TextureSetFormId = skin.TextureSetFormId, TextureSet = skin.TextureSet }
        };
        dressed.AssetOwners.AddRange(piece.AssetOwners);
        return dressed;
    }

    private static bool Has(uint flags, int slot) => (flags & (1u << slot)) != 0;

    private void PutOn(EquippedItem piece)
    {
        var armature = piece.FalloutArmature!;
        TakeOffCovered(piece, armature);
        var drawn = false;
        for (var index = 0; index < SlotCount; index++)
        {
            ref var slot = ref _slots[index];
            if (!Has(piece.BipedFlags, index) || slot.Piece is not null && Keeps(slot, armature, drawn))
            {
                continue;
            }
            var draws = !drawn && Has(armature.ArmorBipedFlags, index);
            drawn |= draws;
            slot = slot with { Piece = piece, IsDrawn = draws, Skin = armature.TextureSet is null ? slot.Skin : armature };
        }
    }

    /// <summary>Whether a slot that is still taken keeps its piece. Equal priorities leave the earlier one on.</summary>
    private static bool Keeps(Slot slot, FalloutActorArmature armature, bool drawn)
    {
        var priority = slot.Piece!.FalloutArmature!.Priority;
        return !slot.IsDrawn || drawn ? priority >= armature.Priority : priority == armature.Priority;
    }

    private void TakeOffCovered(EquippedItem piece, FalloutActorArmature armature)
    {
        for (var index = 0; index < SlotCount; index++)
        {
            if (!Has(armature.ArmorBipedFlags, index) || _slots[index] is not { Piece: { } earlier } slot ||
                ReferenceEquals(earlier, piece))
            {
                continue;
            }
            if (!slot.IsDrawn)
            {
                if (armature.Priority > earlier.FalloutArmature!.Priority)
                {
                    _slots[index] = new Slot { Skin = slot.Skin };
                }
            }
            else if (earlier.FalloutArmature!.ArmorFormId != armature.ArmorFormId)
            {
                for (var other = 0; other < SlotCount; other++)
                {
                    if (ReferenceEquals(_slots[other].Piece, earlier))
                    {
                        _slots[other] = new Slot { Skin = _slots[other].Skin };
                    }
                }
            }
        }
    }

    /// <summary>One body slot.</summary>
    private readonly record struct Slot
    {
        /// <summary>The piece on the slot.</summary>
        public EquippedItem? Piece { get; init; }

        /// <summary>Whether the piece is drawn from this slot; a piece lies on its other slots without being drawn.</summary>
        public bool IsDrawn { get; init; }

        /// <summary>The armature that gave the slot its skin texture set; taking a piece off leaves it.</summary>
        public FalloutActorArmature? Skin { get; init; }
    }
}
