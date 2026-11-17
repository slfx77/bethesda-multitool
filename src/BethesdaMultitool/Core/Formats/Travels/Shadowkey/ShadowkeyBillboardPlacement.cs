using System.Globalization;

namespace BethesdaMultitool.Core.Formats.Travels.Shadowkey;

/// <summary>Whether an effect created at load is drawn, and if not, why (the first that applies, in this order).</summary>
internal enum ShadowkeyBillboardStatus
{
    /// <summary>Drawn: the call runs, its creation slot is a loaded sprite, its blend draws and its size is positive.</summary>
    Drawn,

    /// <summary>The call is not placed or its values are not known (<see cref="ShadowkeyEffectCall.Problem" />).</summary>
    CallNotRun,

    /// <summary>The install holds no <c>global.spr</c>, or it does not read.</summary>
    NoSpritePack,

    /// <summary>The creation slot lies outside the pack.</summary>
    SlotOutsidePack,

    /// <summary>The creation slot is empty, or its sprite does not read.</summary>
    SlotEmpty,

    /// <summary>The zone's sprite list does not load the creation slot (or the zone has no list).</summary>
    SlotNotResident,

    /// <summary>A mode other than 0 and 1: the game draws nothing.</summary>
    ModeDrawsNothing,

    /// <summary>Mode 1 at a level whose step is 0: the game draws nothing.</summary>
    LevelDrawsNothing,

    /// <summary>The size rule gives a side of 0 or less.</summary>
    SizeDrawsNothing
}

/// <summary>
///     One effect a level script's Init creates, as the zone holds it before its first tick
///     (docs/formats/reference/shadowkey.md, BILLBOARDS).
/// </summary>
/// <remarks>
///     <para>
///         The rules (the billboard reading's claims, confirmed by its second reader): the call's slot is a
///         <c>global.spr</c> slot used directly, never an ordinal of the zone's <c>&lt;stem&gt;_sprites.txt</c>, which is a
///         load list (C18 to C22, C60); an entity enters the draw list only if its creation slot's sprite was loaded when
///         it was created (C48's addition), and a slot no list loaded is empty (C21; whether a slot an earlier zone or the
///         menu loaded stays loaded is not read); the size comes from the creation slot's own width and height
///         (<see cref="ShadowkeyBillboardRules.HalfExtent" />, C27 to C29); the effect keeps blend level 0x80 (C9) and its
///         mode (C45). Which slot an effect holds right after Level.CreateEffect is not read: the call's first frame is
///         taken (Assumed, the reading's own label). Life 0 makes the effect immortal; any other life counts down from the
///         zone's first tick, so at load every effect stands, at its first frame.
///     </para>
/// </remarks>
/// <param name="Call">The call.</param>
/// <param name="Status">Whether it is drawn, and if not, why.</param>
/// <param name="Reason">Why it is not drawn; null when drawn.</param>
/// <param name="CreationSlot">The call's first frame (Assumed: the slot right after creation is not read).</param>
/// <param name="SpriteWidth">The creation slot's sprite width; 0 when the sprite is not known.</param>
/// <param name="SpriteHeight">The creation slot's sprite height; 0 when the sprite is not known.</param>
/// <param name="HalfWidth">The size rule's half width, as computed (0 or negative possible; 0 when the sprite is not known).</param>
/// <param name="HalfHeight">The size rule's half height, as computed (0 or negative possible; 0 when the sprite is not known).</param>
/// <param name="Level">The blend level, <see cref="ShadowkeyBillboardRules.AnimatedCreationLevel" />.</param>
/// <param name="Blend">The blend of the call's mode at that level.</param>
/// <param name="FrameCount">
///     Last - First + 1; 1 when Last is below First (Inferred from C50: the frame is past last + 1 at once and returns to
///     first).
/// </param>
/// <param name="TickRate">
///     Rate x 15: a tick adds (dt x TickRate) &gt;&gt; 8 to the 8.8 frame, so one frame lasts 65,536 / TickRate dt units.
/// </param>
/// <param name="Immortal">Life is 0.</param>
/// <param name="LifetimeDt">Life x 15, the dt units the effect lives after the zone's first tick.</param>
internal sealed record ShadowkeyBillboardPlacement(
    ShadowkeyEffectCall Call,
    ShadowkeyBillboardStatus Status,
    string? Reason,
    int CreationSlot,
    int SpriteWidth,
    int SpriteHeight,
    int HalfWidth,
    int HalfHeight,
    int Level,
    ShadowkeyBillboardBlend Blend,
    int FrameCount,
    int TickRate,
    bool Immortal,
    int LifetimeDt)
{
    /// <summary>Whether the game draws the effect at load.</summary>
    public bool IsDrawn => Status == ShadowkeyBillboardStatus.Drawn;

    /// <summary>Whether the creation slot's sprite was read (its width, height and the size rule's results are known).</summary>
    public bool IsSpriteKnown => Status is not (ShadowkeyBillboardStatus.CallNotRun or
        ShadowkeyBillboardStatus.NoSpritePack or ShadowkeyBillboardStatus.SlotOutsidePack or
        ShadowkeyBillboardStatus.SlotEmpty);

    /// <summary>The picture's width in zone units: 2 x <see cref="HalfWidth" />.</summary>
    public int Width => 2 * HalfWidth;

    /// <summary>The picture's height in zone units: 2 x <see cref="HalfHeight" />.</summary>
    public int Height => 2 * HalfHeight;

    /// <summary>The picture's top: the call's height plus <see cref="Height" /> (no 64-unit drop: that is the mesh drawer's).</summary>
    public int Top => Call.Z + Height;

    /// <summary>Resolves every call of a level script's Init (the first status that applies, in the enum's order).</summary>
    /// <param name="effects">The level script's effects.</param>
    /// <param name="sprites">The install's <c>global.spr</c>, or null when it has none, it does not read, or it was not asked for.</param>
    /// <param name="spritesUnavailable">Why <paramref name="sprites" /> is null, or null.</param>
    /// <param name="spriteList">The slots the zone's <c>&lt;stem&gt;_sprites.txt</c> loads, or null when the zone has no list.</param>
    /// <param name="zoneStem">The zone's stem, for the texts.</param>
    /// <param name="cancellationToken">Cancels between calls.</param>
    /// <returns>One placement per call, in the calls' order.</returns>
    public static ShadowkeyBillboardPlacement[] Resolve(ShadowkeyLevelEffects effects, ShadowkeySpritePack? sprites,
        string? spritesUnavailable, IReadOnlyList<int>? spriteList, string zoneStem, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(effects);
        ArgumentNullException.ThrowIfNull(zoneStem);
        var resident = spriteList is null ? null : new HashSet<int>(spriteList);
        var placements = new ShadowkeyBillboardPlacement[effects.Calls.Count];
        for (var index = 0; index < placements.Length; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            placements[index] = ResolveOne(effects.Calls[index], sprites, spritesUnavailable, resident, zoneStem);
        }

        return placements;
    }

    /// <summary>Why mode <paramref name="mode" /> draws nothing (any mode other than 0 and 1).</summary>
    /// <param name="mode">The mode.</param>
    /// <returns>The sentence.</returns>
    public static string ModeReason(int mode)
    {
        return string.Create(CultureInfo.InvariantCulture,
            $"mode {mode} is neither 0 (opaque) nor 1 (blend); the game draws nothing for any other mode");
    }

    /// <summary>Why mode 1 at level <paramref name="level" /> draws nothing (its step is 0).</summary>
    /// <param name="level">The level.</param>
    /// <returns>The sentence.</returns>
    public static string LevelReason(int level)
    {
        return string.Create(CultureInfo.InvariantCulture,
            $"blend level {level} gives step ({level} + 31) >> 6 = 0, which the game does not draw");
    }

    private static ShadowkeyBillboardPlacement ResolveOne(ShadowkeyEffectCall call, ShadowkeySpritePack? sprites,
        string? spritesUnavailable, HashSet<int>? resident, string zoneStem)
    {
        var culture = CultureInfo.InvariantCulture;
        var level = ShadowkeyBillboardRules.AnimatedCreationLevel;
        var blend = ShadowkeyBillboardRules.Blend(call.Mode, level);
        var span = (long)call.Last - call.First + 1;
        var frames = span >= 1 ? (int)Math.Min(span, int.MaxValue) : 1;
        var placement = new ShadowkeyBillboardPlacement(call, ShadowkeyBillboardStatus.Drawn, null, call.First, 0, 0, 0,
            0, level, blend, frames, unchecked(call.Rate * ShadowkeyBillboardRules.RateFactor), call.Life == 0,
            unchecked(call.Life * ShadowkeyBillboardRules.RateFactor));
        if (call.Status != ShadowkeyEffectCallStatus.Read)
        {
            return placement with { Status = ShadowkeyBillboardStatus.CallNotRun, Reason = call.Problem };
        }

        if (sprites is null)
        {
            return placement with
            {
                Status = ShadowkeyBillboardStatus.NoSpritePack,
                Reason = spritesUnavailable ?? "the install holds no global.spr"
            };
        }

        var slot = call.First;
        if (slot < 0 || slot >= sprites.Count)
        {
            return placement with
            {
                Status = ShadowkeyBillboardStatus.SlotOutsidePack,
                Reason = string.Create(culture, $"slot {slot} is outside global.spr's {sprites.Count} slots")
            };
        }

        ShadowkeySprite? sprite;
        try
        {
            sprite = sprites.GetSprite(slot);
        }
        catch (InvalidDataException error)
        {
            return placement with
            {
                Status = ShadowkeyBillboardStatus.SlotEmpty,
                Reason = string.Create(culture, $"global.spr slot {slot} does not read: {error.Message}")
            };
        }

        if (sprite is null)
        {
            return placement with
            {
                Status = ShadowkeyBillboardStatus.SlotEmpty,
                Reason = string.Create(culture, $"global.spr slot {slot} is empty")
            };
        }

        placement = placement with
        {
            SpriteWidth = sprite.Width,
            SpriteHeight = sprite.Height,
            HalfWidth = ShadowkeyBillboardRules.HalfExtent(call.FactorX, sprite.Width),
            HalfHeight = ShadowkeyBillboardRules.HalfExtent(call.FactorY, sprite.Height)
        };
        if (resident is null)
        {
            return placement with
            {
                Status = ShadowkeyBillboardStatus.SlotNotResident,
                Reason = "the install holds no " + zoneStem + "_sprites.txt, so no sprite is loaded for the zone"
            };
        }

        if (!resident.Contains(slot))
        {
            return placement with
            {
                Status = ShadowkeyBillboardStatus.SlotNotResident,
                Reason = string.Create(culture,
                    $"{zoneStem}_sprites.txt does not list slot {slot}, so the game has not loaded it when the effect is " +
                    $"created and never draws the effect (whether a slot an earlier zone or the menu loaded stays loaded " +
                    $"is not read)")
            };
        }

        if (blend == ShadowkeyBillboardBlend.NotDrawn)
        {
            return call.Mode == ShadowkeyBillboardRules.BlendMode
                ? placement with { Status = ShadowkeyBillboardStatus.LevelDrawsNothing, Reason = LevelReason(level) }
                : placement with { Status = ShadowkeyBillboardStatus.ModeDrawsNothing, Reason = ModeReason(call.Mode) };
        }

        if (placement.HalfWidth <= 0 || placement.HalfHeight <= 0)
        {
            return placement with
            {
                Status = ShadowkeyBillboardStatus.SizeDrawsNothing,
                Reason = string.Create(culture,
                    $"the size rule gives half width {placement.HalfWidth} and half height {placement.HalfHeight}; a " +
                    $"side of 0 or less is not drawn (factor x size is kept as a signed 16-bit value)")
            };
        }

        return placement;
    }
}
