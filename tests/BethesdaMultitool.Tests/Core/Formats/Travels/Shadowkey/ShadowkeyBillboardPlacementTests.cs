using BethesdaMultitool.Core.Formats.Travels.Shadowkey;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Travels.Shadowkey;

/// <summary>
///     How <see cref="ShadowkeyBillboardPlacement.Resolve" /> places a level script's calls, over the synthetic pack of
///     <see cref="ShadowkeySpriteTestData.EffectPack" /> (12 slots: slot 3 16 x 64, slot 7 8 x 8, slot 5 empty, every other
///     slot 4 x 4) and the sprite list 3, 7, 11. Each test names the wrong implementation it catches.
/// </summary>
public sealed class ShadowkeyBillboardPlacementTests
{
    /// <summary>The zone's sprite list: slots 3, 7 and 11, in file order.</summary>
    private static readonly int[] Listed = [3, 7, 11];

    /// <summary>A blob too short for a sprite's header and palette.</summary>
    private static readonly byte[] TooShort = [1, 2, 3];

    /// <summary>
    ///     The slot is a global slot: first 3 is drawn at slot 3's size, (s16(256 x 16) x 16) &gt;&gt; 8 = 256 and
    ///     (s16(40 x 64) x 64) &gt;&gt; 8 = 640, so 512 x 1,280; first 1 is not resident although the list's entry 1 is slot
    ///     7, and its size comes from slot 1's own 4 x 4. Catches an ordinal remap (first 1 would draw at 8 x 8 and first 3
    ///     be refused) and kx applied to the height.
    /// </summary>
    [Fact]
    public void TheSlotIsAGlobalSlot_NotAnOrdinalOfTheList()
    {
        var placements = Resolve(Call(0, 3, 5, 1, 256, 40), Call(1, 1, 1, 1, 8, 8));

        Assert.Equal(ShadowkeyBillboardStatus.Drawn, placements[0].Status);
        Assert.Equal((16, 64, 256, 640, 512, 1280),
            (placements[0].SpriteWidth, placements[0].SpriteHeight, placements[0].HalfWidth, placements[0].HalfHeight,
                placements[0].Width, placements[0].Height));
        Assert.Equal(ShadowkeyBillboardStatus.SlotNotResident, placements[1].Status);
        Assert.Equal((4, 4), (placements[1].SpriteWidth, placements[1].SpriteHeight));
        Assert.Equal("alpha_sprites.txt does not list slot 1, so the game has not loaded it when the effect is created " +
                     "and never draws the effect (whether a slot an earlier zone or the menu loaded stays loaded is not " +
                     "read)", placements[1].Reason);
    }

    /// <summary>A call that does not run keeps its problem as the reason (catches a refused call placed).</summary>
    [Fact]
    public void ACallNotRun_IsNotDrawn()
    {
        var placement = Assert.Single(Resolve(Call(0, 3, 5, 1, 256, 40, ShadowkeyEffectCallStatus.Conditional, "inside")));

        Assert.Equal(ShadowkeyBillboardStatus.CallNotRun, placement.Status);
        Assert.Equal("inside", placement.Reason);
        Assert.False(placement.IsSpriteKnown);
    }

    /// <summary>Slots 12 and -1 lie outside the 12-slot pack (catches an index exception or a wrapped slot).</summary>
    [Fact]
    public void ASlotOutsideThePack_IsNamed()
    {
        var placements = Resolve(Call(0, 12, 12, 1, 8, 8), Call(1, -1, -1, 1, 8, 8));

        Assert.All(placements, static placement =>
            Assert.Equal(ShadowkeyBillboardStatus.SlotOutsidePack, placement.Status));
        Assert.Equal("slot 12 is outside global.spr's 12 slots", placements[0].Reason);
        Assert.Equal("slot -1 is outside global.spr's 12 slots", placements[1].Reason);
    }

    /// <summary>Slot 5 is empty: SlotEmpty, before the residency test (slot 5 is not listed either).</summary>
    [Fact]
    public void AnEmptySlot_IsNamed()
    {
        var placement = Assert.Single(Resolve(Call(0, 5, 5, 1, 8, 8)));

        Assert.Equal(ShadowkeyBillboardStatus.SlotEmpty, placement.Status);
        Assert.Equal("global.spr slot 5 is empty", placement.Reason);
    }

    /// <summary>
    ///     A slot whose blob is too short for a sprite is SlotEmpty with the reader's message, not an exception (a pack of
    ///     two slots: a 4 x 4 sprite of 548 bytes and a 3-byte blob; 8 + 551 = 559 bytes tile at 2 entries only).
    /// </summary>
    [Fact]
    public void ASlotThatDoesNotRead_IsNamed()
    {
        var pack = ShadowkeySpritePack.Parse(
            ShadowkeySpriteTestData.Pack(ShadowkeySpriteTestData.Filled(4, 4), TooShort), "global.spr");
        var placement = Assert.Single(ShadowkeyBillboardPlacement.Resolve(Effects(Call(0, 1, 1, 1, 8, 8)), pack, null,
            Listed, "alpha", TestContext.Current.CancellationToken));

        Assert.Equal(ShadowkeyBillboardStatus.SlotEmpty, placement.Status);
        Assert.StartsWith("global.spr slot 1 does not read: ", placement.Reason, StringComparison.Ordinal);
    }

    /// <summary>Mode 2 draws nothing (catches "any mode but 0 blends"); mode 0 at the same slot is drawn, opaque.</summary>
    [Fact]
    public void AModeOtherThanZeroOrOne_IsNotDrawn()
    {
        var placements = Resolve(Call(0, 7, 7, 2, 8, 8), Call(1, 7, 7, 0, 8, 8));

        Assert.Equal(ShadowkeyBillboardStatus.ModeDrawsNothing, placements[0].Status);
        Assert.Equal("mode 2 is neither 0 (opaque) nor 1 (blend); the game draws nothing for any other mode",
            placements[0].Reason);
        Assert.Equal(ShadowkeyBillboardStatus.Drawn, placements[1].Status);
        Assert.Equal(ShadowkeyBillboardBlend.Opaque, placements[1].Blend);
    }

    /// <summary>
    ///     LevelDrawsNothing cannot arise here: a Level.CreateEffect effect keeps level 0x80, whose step is 2 (half). Its
    ///     sentence is pinned; the step rule itself is ShadowkeyBillboardRulesTests'.
    /// </summary>
    [Fact]
    public void TheCreationLevel_IsHalf()
    {
        var placement = Assert.Single(Resolve(Call(0, 3, 5, 1, 256, 40)));

        Assert.Equal((0x80, ShadowkeyBillboardBlend.Half), (placement.Level, placement.Blend));
        Assert.Equal("blend level 32 gives step (32 + 31) >> 6 = 0, which the game does not draw",
            ShadowkeyBillboardPlacement.LevelReason(32));
    }

    /// <summary>
    ///     kx 2048 on a 16-wide sprite wraps to -2,048: not drawn, with both halves named (catches a negative side drawn
    ///     mirrored or as its absolute value).
    /// </summary>
    [Fact]
    public void ASizeOfZeroOrLess_IsNotDrawn()
    {
        var placement = Assert.Single(Resolve(Call(0, 3, 5, 1, 2048, 40)));

        Assert.Equal(ShadowkeyBillboardStatus.SizeDrawsNothing, placement.Status);
        Assert.Equal("the size rule gives half width -2048 and half height 640; a side of 0 or less is not drawn " +
                     "(factor x size is kept as a signed 16-bit value)", placement.Reason);
    }

    /// <summary>
    ///     The order is the table's: a call that is conditional AND names the empty slot 5 is CallNotRun; the same call
    ///     unconditional is SlotEmpty; naming slot 3 it is Drawn. Catches a wrong order of the refusals.
    /// </summary>
    [Fact]
    public void ThePrecedence_IsTheTablesOrder()
    {
        var placements = Resolve(
            Call(0, 5, 5, 1, 256, 40, ShadowkeyEffectCallStatus.Conditional, "conditional"),
            Call(1, 5, 5, 1, 256, 40),
            Call(2, 3, 5, 1, 256, 40));

        Assert.Equal(ShadowkeyBillboardStatus.CallNotRun, placements[0].Status);
        Assert.Equal(ShadowkeyBillboardStatus.SlotEmpty, placements[1].Status);
        Assert.Equal(ShadowkeyBillboardStatus.Drawn, placements[2].Status);
    }

    /// <summary>
    ///     Without a sprite list no slot is resident (catches a missing list read as "everything resident"); without a pack
    ///     the reason is the caller's. With both the same call is drawn.
    /// </summary>
    [Fact]
    public void NoList_IsNotResident_AndNoPack_SaysWhy()
    {
        var call = Call(0, 3, 5, 1, 256, 40);
        var effects = Effects(call);
        var token = TestContext.Current.CancellationToken;

        var noList = Assert.Single(ShadowkeyBillboardPlacement.Resolve(effects, Pack(), null, null, "alpha", token));
        var noPack = Assert.Single(ShadowkeyBillboardPlacement.Resolve(effects, null, "the install holds no global.spr",
            Listed, "alpha", token));

        Assert.Equal(ShadowkeyBillboardStatus.SlotNotResident, noList.Status);
        Assert.Equal("the install holds no alpha_sprites.txt, so no sprite is loaded for the zone", noList.Reason);
        Assert.Equal(ShadowkeyBillboardStatus.NoSpritePack, noPack.Status);
        Assert.Equal("the install holds no global.spr", noPack.Reason);
        Assert.Equal(ShadowkeyBillboardStatus.Drawn, Assert.Single(Resolve(call)).Status);
    }

    /// <summary>
    ///     Frames (3, 5) are 3 and (5, 3) one (Inferred from C50); life 0 is immortal, life 4 lives 60 dt units; rate 128
    ///     steps 1,920 (catches the factor 15 dropped, which gives 128).
    /// </summary>
    [Fact]
    public void FramesAndTimes()
    {
        var placements = Resolve(Call(0, 3, 5, 1, 256, 40), Call(1, 5, 3, 1, 8, 8, life: 4));

        Assert.Equal((3, true, 0, 1920), (placements[0].FrameCount, placements[0].Immortal, placements[0].LifetimeDt,
            placements[0].TickRate));
        Assert.Equal((1, false, 60), (placements[1].FrameCount, placements[1].Immortal, placements[1].LifetimeDt));
    }

    /// <summary>z -1152 and a height of 1,280 put the top at 128 (crypt1's first effect); a 64-unit drop would give 64.</summary>
    [Fact]
    public void TheTop_HasNoDrop()
    {
        var placement = Assert.Single(Resolve(Call(0, 3, 5, 1, 512, 40, z: -1152)));

        Assert.Equal((512, 640, 1280), (placement.HalfWidth, placement.HalfHeight, placement.Height));
        Assert.Equal(128, placement.Top);
    }

    private static ShadowkeyBillboardPlacement[] Resolve(params ShadowkeyEffectCall[] calls)
    {
        return ShadowkeyBillboardPlacement.Resolve(Effects(calls), Pack(), null, Listed, "alpha",
            TestContext.Current.CancellationToken);
    }

    private static ShadowkeyLevelEffects Effects(params ShadowkeyEffectCall[] calls)
    {
        return new ShadowkeyLevelEffects("alpha.s", null, false, calls, []);
    }

    private static ShadowkeySpritePack Pack()
    {
        return ShadowkeySpritePack.Parse(ShadowkeySpriteTestData.EffectPack(), "global.spr");
    }

    /// <summary>A call at (384, 640, z), rate 128, with the given frames, mode, factors, life and status.</summary>
    private static ShadowkeyEffectCall Call(int ordinal, int first, int last, short mode, int factorX, int factorY,
        ShadowkeyEffectCallStatus status = ShadowkeyEffectCallStatus.Read, string? problem = null, short z = 64,
        int life = 0)
    {
        return new ShadowkeyEffectCall(ordinal, 16 + ordinal, "Level.CreateEffect(...)", status, problem, first, last,
            mode, 384, 640, z, 128, life, factorX, factorY, true, true, 0);
    }
}
