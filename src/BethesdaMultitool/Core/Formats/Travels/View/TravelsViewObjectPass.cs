using System.Collections.Immutable;
using System.Globalization;
using BethesdaMultitool.Core.Formats.Travels.Generation;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Formats.Travels.View;

/// <summary>The kind of an object a view slot can show.</summary>
internal enum TravelsSlotKind
{
    /// <summary>A monster (a 28-byte record).</summary>
    Monster,

    /// <summary>A chest (an 8-byte record).</summary>
    Chest,

    /// <summary>A person the game's code places (a hub person or a Dawnstar champion).</summary>
    Person
}

/// <summary>An object of the viewer's map as the view sees it.</summary>
/// <param name="Kind">The kind.</param>
/// <param name="X">The cell's column.</param>
/// <param name="Y">The cell's row.</param>
/// <param name="Type">A monster's type; 0 for a chest or a person.</param>
/// <param name="Label">A monster's <c>monstersin.dat</c> name, "chest", or a person's name.</param>
/// <param name="Row">A monster's room, a chest's position, or a person's people-table row.</param>
internal sealed record TravelsSlotObject(TravelsSlotKind Kind, int X, int Y, int Type, string Label, int Row);

/// <summary>One object the view draws, or names and does not draw, in the game's drawing order.</summary>
/// <param name="Slot">The slot, or <see cref="AheadSlot" /> for the person straight ahead.</param>
/// <param name="Object">The object.</param>
/// <param name="Parts">The picture copies, in order; empty when nothing of it is drawn.</param>
/// <param name="NotDrawn">Why the object, or the rest of it after <paramref name="Parts" />, is not drawn; or null.</param>
internal sealed record TravelsObjectDraw(
    int Slot,
    TravelsSlotObject Object,
    ImmutableArray<TravelsObjectPart> Parts,
    string? NotDrawn)
{
    /// <summary>The slot value of the person straight ahead, whom the game draws outside the slots.</summary>
    public const int AheadSlot = -1;
}

/// <summary>What one frame's object layer draws: the view, the viewer map's objects and the draws in order.</summary>
/// <param name="Game">The game.</param>
/// <param name="ViewerMapId">The map the player stands in.</param>
/// <param name="X">The player's column.</param>
/// <param name="Y">The player's row.</param>
/// <param name="Facing">The facing, 1 to 4.</param>
/// <param name="Objects">The viewer map's objects.</param>
/// <param name="Draws">The draws, in the game's drawing order.</param>
internal sealed record TravelsViewObjectPlan(
    TravelsViewGame Game,
    int ViewerMapId,
    int X,
    int Y,
    int Facing,
    TravelsMapObjects Objects,
    ImmutableArray<TravelsObjectDraw> Draws)
{
    /// <summary>Every picture the draws copy from, each once, in the order of first use (ordinal names).</summary>
    public ImmutableArray<string> PictureNames { get; } = DistinctPictures(Draws);

    /// <summary>The distinct pictures of the draws, in the order of first use.</summary>
    private static ImmutableArray<string> DistinctPictures(ImmutableArray<TravelsObjectDraw> draws)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var names = ImmutableArray.CreateBuilder<string>();
        foreach (var draw in draws)
        {
            foreach (var part in draw.Parts)
            {
                if (seen.Add(part.Picture))
                {
                    names.Add(part.Picture);
                }
            }
        }

        return names.ToImmutable();
    }
}

/// <summary>A frame with its object layer drawn over the walls.</summary>
/// <param name="Walls">The frame of the wall pass, unchanged.</param>
/// <param name="Plan">The object layer drawn.</param>
/// <param name="Rgba">The 176 x 156 RGBA pixels with the objects, row-major, alpha 255 everywhere.</param>
internal sealed record TravelsViewObjectFrame(
    TravelsViewFrame Walls,
    TravelsViewObjectPlan Plan,
    ReadOnlyMemory<byte> Rgba);

/// <summary>
///     The object layer of the Stormhold and Dawnstar view: which of the viewer map's monsters, chests and people the
///     view slots show, with which pictures, drawn over the frame of the wall pass.
/// </summary>
/// <remarks>
///     <para>
///         <b>Source.</b> Read from both games' classes with <c>javap</c> as a behavior oracle and written down as a
///         specification (TRAVELS-3D S6-slots-dawnstar 2 to 7, S6-slots-stormhold 2 to 7); clean room: nothing is
///         transliterated. Only the viewer map's own objects are offered (an object of a neighbor map is never drawn,
///         though the walls may show that map).
///     </para>
///     <para>
///         <b>Dawnstar.</b> After the hiding pass the monsters (record order), the chests and the people (map 1: the
///         town's five; maps 3, 12, 21, 30: the champion) are offered; an object is stored only while its slot is still
///         empty, so the first offer wins. One pass draws slots 8 to 12, 4 to 6, then 1: chests and the mid and far
///         monsters and people whole, the near monster composed; a person in slot 1 is not drawn by that pass. Then
///         the person straight ahead, when the cell ahead has bit 32, composed as a fixed type with its own head
///         frame. Monster types 11 to 40 and the champions are named and not drawn (their pictures' loading is not
///         settled). In the game an exception inside the object pass ends it at that slot; this port draws the later
///         slots, and the report says that the game may draw none of them (S6-slots-dawnstar 4 step 3, not settled).
///     </para>
///     <para>
///         <b>Stormhold.</b> The chests, then the monsters are offered (no bag or crystal exists at the start, and the
///         Warden is not visiting); an object is written when none of its slot's guard slots is blocked, replacing what
///         the slot held. The chests are drawn in the slot order, then, in the camp, the person straight ahead when the
///         cell ahead has bit 32, then the monsters in the slot order; a near type 36, 37 or 40 ends after its body.
///     </para>
///     <para>
///         <b>Pure.</b> <see cref="Plan" /> reads only its arguments; <see cref="Draw" /> copies the wall frame's pixels
///         and copies each part's frame over them, transparent pixels left out, with
///         <see cref="TravelsPictureCopy.CopyColumns" />: a frame f of w columns at (x, y) is the run of picture columns
///         f w to f w + w - 1 at x, every row from y, which is the game's clip of (x, y, w, the picture's height) over
///         the picture drawn at x - f w (Inferred from S6-slots-dawnstar 6.1 and S6-slots-stormhold 6.1).
///     </para>
/// </remarks>
internal static class TravelsViewObjectPass
{
    /// <summary>Why a monster or person whose type the game's picture tables do not name is not drawn.</summary>
    public const string NoPictureReason =
        "the game's picture tables name no picture for it (S6-slots-dawnstar 5.3, S6-slots-stormhold 5.1), so the " +
        "game's draw fails there";

    /// <summary>Plans one frame's object layer (see the type remarks).</summary>
    /// <param name="game">The game.</param>
    /// <param name="objects">The objects of the viewer's map.</param>
    /// <param name="sample">The cell read of the viewer's map, as the wall pass reads it.</param>
    /// <param name="viewerMapId">The 1-based id of the map the player stands in.</param>
    /// <param name="x">The player's column.</param>
    /// <param name="y">The player's row.</param>
    /// <param name="facing">The facing: 1 north, 2 east, 3 south, 4 west.</param>
    /// <returns>The plan.</returns>
    /// <exception cref="ArgumentNullException">The game, the objects or the cell read is null.</exception>
    /// <exception cref="ArgumentException">The objects are not the viewer map's.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The facing is not 1 to 4.</exception>
    public static TravelsViewObjectPlan Plan(TravelsViewGame game, TravelsMapObjects objects,
        Func<int, int, TravelsCellBits> sample, int viewerMapId, int x, int y, int facing)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(objects);
        ArgumentNullException.ThrowIfNull(sample);
        if (objects.MapId != viewerMapId)
        {
            throw new ArgumentException(string.Create(CultureInfo.InvariantCulture,
                $"The objects are map {objects.MapId}'s; the player stands in map {viewerMapId}."), nameof(objects));
        }

        var art = TravelsObjectArt.For(game.Game);
        var window = TravelsViewWindow.Fill(sample, x, y, facing);
        var states = TravelsViewSlots.Hide(window);
        var slots = new Offer?[TravelsViewSlots.Count];
        var dawnstar = game.Game == BethesdaGame.Dawnstar;
        var draws = ImmutableArray.CreateBuilder<TravelsObjectDraw>();
        if (dawnstar)
        {
            // S6-slots-dawnstar 2.2 and 2.3: monsters, chests, people; the first offer of a slot wins.
            foreach (var monster in objects.Monsters)
            {
                OfferFirst(slots, states, x, y, facing, MonsterOffer(monster));
            }

            foreach (var chest in objects.Chests)
            {
                OfferFirst(slots, states, x, y, facing, ChestOffer(chest));
            }

            foreach (var person in objects.People)
            {
                OfferFirst(slots, states, x, y, facing, PersonOffer(person));
            }

            // S6-slots-dawnstar 4 steps 3 and 4: one pass over the slots, then the person ahead.
            foreach (var slot in TravelsViewSlots.DrawOrder)
            {
                if (slots[slot] is { } offer && DawnstarDraw(art, slot, offer) is { } draw)
                {
                    draws.Add(draw);
                }
            }

            AddPersonAhead(draws, art, objects, window, x, y, facing);
        }
        else
        {
            // S6-slots-stormhold 2.2: chests, then monsters; a guarded write replaces.
            foreach (var chest in objects.Chests)
            {
                OfferGuarded(slots, states, x, y, facing, ChestOffer(chest));
            }

            foreach (var monster in objects.Monsters)
            {
                OfferGuarded(slots, states, x, y, facing, MonsterOffer(monster));
            }

            // S6-slots-stormhold 4.1: floor objects, the person ahead (the camp only, 7.1), then the monsters.
            foreach (var slot in TravelsViewSlots.DrawOrder)
            {
                if (slots[slot] is { Object.Kind: TravelsSlotKind.Chest } offer)
                {
                    draws.Add(ChestDraw(art, slot, offer.Object));
                }
            }

            if (viewerMapId == TravelsDungeonLayout.HubId)
            {
                AddPersonAhead(draws, art, objects, window, x, y, facing);
            }

            foreach (var slot in TravelsViewSlots.DrawOrder)
            {
                if (slots[slot] is { Object.Kind: TravelsSlotKind.Monster } offer)
                {
                    draws.Add(MonsterDraw(art, slot, offer.Object));
                }
            }
        }

        return new TravelsViewObjectPlan(game, viewerMapId, x, y, facing, objects, draws.ToImmutable());
    }

    /// <summary>Draws a planned object layer over its wall frame (see the type remarks).</summary>
    /// <param name="walls">The frame of the wall pass.</param>
    /// <param name="plan">The plan of the same game, map, cell and facing.</param>
    /// <param name="pictures">
    ///     The object pictures, holding every name of <see cref="TravelsViewObjectPlan.PictureNames" />.
    /// </param>
    /// <returns>The frame with its objects.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="ArgumentException">The plan is not the frame's.</exception>
    /// <exception cref="KeyNotFoundException">A picture of the plan was not read.</exception>
    public static TravelsViewObjectFrame Draw(TravelsViewFrame walls, TravelsViewObjectPlan plan,
        TravelsObjectPictures pictures)
    {
        ArgumentNullException.ThrowIfNull(walls);
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(pictures);
        if (!ReferenceEquals(walls.Game, plan.Game) || walls.ViewerMapId != plan.ViewerMapId || walls.X != plan.X ||
            walls.Y != plan.Y || walls.Facing != plan.Facing)
        {
            throw new ArgumentException(
                "The object plan was made for another game, map, cell or facing than the frame.", nameof(plan));
        }

        var canvas = walls.Rgba.ToArray();
        foreach (var draw in plan.Draws)
        {
            foreach (var part in draw.Parts)
            {
                var picture = pictures[part.Picture];
                var width = picture.Width / part.FrameCount;
                if (width <= 0)
                {
                    // A clip zero columns wide shows nothing.
                    continue;
                }

                var destination = part.X;
                if (part.OffsetByWidth)
                {
                    destination += picture.Width;
                }

                var start = part.Frame * width;
                if (part.Mirrored)
                {
                    start += width - 1;
                }

                TravelsPictureCopy.CopyColumns(canvas, TravelsViewTable.Width, TravelsViewTable.Height, picture,
                    destination, width, part.Y, start, part.Mirrored);
            }
        }

        return new TravelsViewObjectFrame(walls, plan, canvas);
    }

    /// <summary>Dawnstar's offer: stored only while the slot is still empty (S6-slots-dawnstar 2.3).</summary>
    private static void OfferFirst(Offer?[] slots, TravelsSlotState[] states, int x, int y, int facing, Offer offer)
    {
        if (TravelsViewSlots.SlotOf(x, y, facing, offer.Object.X, offer.Object.Y) is not { } slot ||
            states[slot] != TravelsSlotState.Empty)
        {
            return;
        }

        slots[slot] = offer;
        states[slot] = TravelsSlotState.Object;
    }

    /// <summary>Stormhold's offer: written when the guards pass, replacing (S6-slots-stormhold 2.2, 3.3).</summary>
    private static void OfferGuarded(Offer?[] slots, TravelsSlotState[] states, int x, int y, int facing, Offer offer)
    {
        if (TravelsViewSlots.SlotOf(x, y, facing, offer.Object.X, offer.Object.Y) is not { } slot ||
            !TravelsViewSlots.GuardPasses(slot, states))
        {
            return;
        }

        slots[slot] = offer;
        states[slot] = TravelsSlotState.Object;
    }

    /// <summary>One Dawnstar slot's draw, or null for a person in the near slot (drawn as the person ahead).</summary>
    private static TravelsObjectDraw? DawnstarDraw(TravelsObjectArt art, int slot, Offer offer)
    {
        var item = offer.Object;
        if (item.Kind == TravelsSlotKind.Chest)
        {
            return ChestDraw(art, slot, item);
        }

        if (item.Kind == TravelsSlotKind.Monster)
        {
            return MonsterDraw(art, slot, item);
        }

        if (slot == 1)
        {
            // S6-slots-dawnstar 5.3: the object pass draws nothing for a person's name in the near slot.
            return null;
        }

        if (art.PersonNotDrawnReason(item.Row) is { } reason)
        {
            return new TravelsObjectDraw(slot, item, [], reason);
        }

        if (art.PersonWhole(offer.SlotName ?? item.Label, TravelsViewSlots.Distance(slot) == 2) is not { } picture)
        {
            return new TravelsObjectDraw(slot, item, [], NoPictureReason);
        }

        return new TravelsObjectDraw(slot, item, [Whole(picture, TravelsObjectArt.MonsterPoint(slot))], null);
    }

    /// <summary>A chest's whole picture of its distance at its slot's point.</summary>
    private static TravelsObjectDraw ChestDraw(TravelsObjectArt art, int slot, TravelsSlotObject chest)
    {
        var picture = art.ChestPicture(TravelsViewSlots.Distance(slot));
        return new TravelsObjectDraw(slot, chest, [Whole(picture, art.ChestPoint(slot))], null);
    }

    /// <summary>A monster: composed near, whole at mid and far; named where the game's draw is not settled or fails.</summary>
    private static TravelsObjectDraw MonsterDraw(TravelsObjectArt art, int slot, TravelsSlotObject monster)
    {
        var reason = art.NotDrawnReason(monster.Type, slot);
        if (slot == 1)
        {
            if (art.Game == BethesdaGame.Dawnstar && reason is not null)
            {
                return new TravelsObjectDraw(slot, monster, [], reason);
            }

            var parts = art.NearMonster(monster.Type, -1);
            if (parts.IsEmpty)
            {
                return new TravelsObjectDraw(slot, monster, [], reason ?? NoPictureReason);
            }

            return new TravelsObjectDraw(slot, monster, parts, reason);
        }

        if (reason is not null)
        {
            return new TravelsObjectDraw(slot, monster, [], reason);
        }

        if (art.MonsterWhole(monster.Type, TravelsViewSlots.Distance(slot) == 2) is not { } picture)
        {
            return new TravelsObjectDraw(slot, monster, [], NoPictureReason);
        }

        return new TravelsObjectDraw(slot, monster, [Whole(picture, TravelsObjectArt.MonsterPoint(slot))], null);
    }

    /// <summary>
    ///     The person straight ahead, when the window's cell ahead has bit 32 and a person of the map stands there
    ///     (S6-slots-dawnstar 7.2; S6-slots-stormhold 7.1, 7.2): the first in people-table order.
    /// </summary>
    private static void AddPersonAhead(ImmutableArray<TravelsObjectDraw>.Builder draws, TravelsObjectArt art,
        TravelsMapObjects objects, TravelsViewWindow window, int x, int y, int facing)
    {
        if ((window[0, 1] & TravelsCellBits.Person) == 0)
        {
            return;
        }

        var ahead = TravelsViewWindow.Cell(x, y, facing, 0, 1);
        foreach (var person in objects.People)
        {
            if ((person.X, person.Y) != ahead)
            {
                continue;
            }

            var item = new TravelsSlotObject(TravelsSlotKind.Person, person.X, person.Y, 0, person.Name, person.Row);
            if (art.PersonNotDrawnReason(person.Row) is { } reason)
            {
                draws.Add(new TravelsObjectDraw(TravelsObjectDraw.AheadSlot, item, [], reason));
                return;
            }

            if (art.PersonAhead(person.Row) is not { } composed)
            {
                draws.Add(new TravelsObjectDraw(TravelsObjectDraw.AheadSlot, item, [], NoPictureReason));
                return;
            }

            draws.Add(new TravelsObjectDraw(TravelsObjectDraw.AheadSlot, item,
                art.NearMonster(composed.Type, composed.Head), null));
            return;
        }
    }

    /// <summary>A whole picture, frame 0 of 1, at a point.</summary>
    private static TravelsObjectPart Whole(string picture, (int X, int Y) point)
    {
        return new TravelsObjectPart(picture, 0, 1, point.X, point.Y, false, false);
    }

    /// <summary>A monster record as offered (its cell is record bytes 4 and 5).</summary>
    private static Offer MonsterOffer(TravelsMonsterRecord monster)
    {
        return new Offer(new TravelsSlotObject(TravelsSlotKind.Monster, monster.X, monster.Y, monster.Type,
            monster.TypeName, monster.Room), null);
    }

    /// <summary>A chest record as offered (its cell is record bytes 0 and 1).</summary>
    private static Offer ChestOffer(TravelsChestRecord chest)
    {
        return new Offer(new TravelsSlotObject(TravelsSlotKind.Chest, chest.X, chest.Y, 0, "chest", chest.Position),
            null);
    }

    /// <summary>A person as offered: the string the game offers, at the person's cell (Dawnstar only).</summary>
    private static Offer PersonOffer(TravelsPersonRecord person)
    {
        return new Offer(new TravelsSlotObject(TravelsSlotKind.Person, person.X, person.Y, 0, person.Name, person.Row),
            person.SlotName);
    }

    /// <summary>An object offered to a slot, with the string a person is offered as.</summary>
    private readonly record struct Offer(TravelsSlotObject Object, string? SlotName);
}
