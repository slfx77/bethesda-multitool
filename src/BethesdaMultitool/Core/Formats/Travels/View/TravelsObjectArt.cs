using System.Collections.Immutable;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Formats.Travels.View;

/// <summary>One picture copy of an object draw: a frame of a picture at a point of the view area.</summary>
/// <param name="Picture">The picture's file name.</param>
/// <param name="Frame">The frame shown, 0 to <paramref name="FrameCount" /> - 1.</param>
/// <param name="FrameCount">The equal-width frames the picture is cut into (1 for a whole picture).</param>
/// <param name="X">The top-left corner's screen column (see <paramref name="OffsetByWidth" />).</param>
/// <param name="Y">The top-left corner's screen row.</param>
/// <param name="Mirrored">Whether the frame is drawn mirrored left to right inside its own rectangle.</param>
/// <param name="OffsetByWidth">Whether the picture's whole width is added to <paramref name="X" /> when drawn.</param>
internal readonly record struct TravelsObjectPart(
    string Picture,
    int Frame,
    int FrameCount,
    int X,
    int Y,
    bool Mirrored,
    bool OffsetByWidth);

/// <summary>
///     The pictures, frames and points with which Stormhold and Dawnstar draw a chest, a monster or a person in a view
///     slot, from the games' own picture tables.
/// </summary>
/// <remarks>
///     <para>
///         <b>Source.</b> Read from both games' classes with <c>javap</c> as a behavior oracle and written down as a
///         specification (TRAVELS-3D S6-slots-dawnstar 5 to 7, S6-slots-stormhold 5 to 7); clean room: nothing is
///         transliterated. Every point is a picture's top-left corner in the view area.
///     </para>
///     <para>
///         <b>Dawnstar.</b> PNG pictures from <c>imgfiles.lmp</c>. Chests and the mid and far monsters and people are
///         whole pictures; a near monster is composed of a body frame, a head frame and up to three parts, by the type's
///         row (bandits 1 to 5, thieves 6 to 10, trolls 11 to 25, ice warriors 26 to 40) and its frame and part tables;
///         types 41 and 42 take a frame of the Gehenoth body. Types 11 to 40 are not drawn at any distance: the game's
///         picture loader loads the troll and ice bands crosswise to the drawing, and whether the game has the picture
///         loaded is not settled (S6-slots-dawnstar 11.1); the champions are not drawn for the same kind of reason
///         (11.2).
///     </para>
///     <para>
///         <b>Stormhold.</b> <c>.cus</c> pictures, loose. A near monster is composed of a body, a head (families 0 and
///         1) and up to four parts; the family's picture table has no picture for five entries, and a near type that
///         flags one of them (36, 37 and 40) ends the game's monster layer at that part (S6-slots-stormhold 6.4). Type
///         41 is the Warden: the left half of his body, the same half mirrored beside it, and a head frame.
///     </para>
/// </remarks>
internal sealed class TravelsObjectArt
{
    /// <summary>Why Dawnstar's monster types 11 to 40 are named and not drawn.</summary>
    public const string CrosswiseBandsReason =
        "the game's picture loader loads the troll and ice pictures crosswise to the drawing " +
        "(S6-slots-dawnstar 11.1), so whether the game draws this type is not settled";

    /// <summary>Why Dawnstar's champions are named and not drawn.</summary>
    public const string ChampionReason =
        "a champion's pictures are loaded only with a monster of the same band (S6-slots-dawnstar 11.2), so whether " +
        "the game draws them is not settled";

    /// <summary>Why Stormhold's near types 36, 37 and 40 end after their body.</summary>
    public const string MissingPartReason =
        "the game's picture table holds no picture for its next part, so the game ends its monster layer there " +
        "(S6-slots-stormhold 6.4; not compared with a capture)";

    /// <summary>The Warden's type in Stormhold, drawn by his own composition (S6-slots-stormhold 6.3).</summary>
    private const int WardenType = 41;

    // S6-slots-dawnstar 5.2: the picture table o[0..25] by band.
    private static readonly ImmutableArray<string> DawnstarPictures =
    [
        "ban_male_body.png", "ban_male_heads.png", "ban_male_gloves.png", "ban_male_neck.png", "ban_male_mask.png",
        "ban_male_mid.png", "ban_male_far.png", "ban_fem_body.png", "ban_fem_heads.png", "ban_fem_gloves.png",
        "ban_fem_mask.png", "ban_fem_knife.png", "ban_fem_mid.png", "ban_fem_far.png", "icebody.png", "icepole.png",
        "icebreastplate.png", "iceshield.png", "ice_mid.png", "ice_far.png", "trollbody.png", "trollmid.png",
        "trollfar.png", "wardenbody.png", "wardenmid.png", "wardenfar.png"
    ];

    // S6-slots-stormhold 5.1: the picture table q[0..32]; the loader skips 4, 11, 18, 23 and 30 (null).
    private static readonly ImmutableArray<string?> StormholdPictures =
    [
        "trainer_male_bodyf1.cus", "trainer_male_heads.cus", "trainer_male_belt.cus", "trainer_male_shirt.cus", null,
        "trainer_male_mid.cus", "trainer_male_far.cus", "trainerfembodf1.cus", "trainerfemheads.cus",
        "trainerfembelt1.cus", "trainerfemneck.cus", null, "trainerfemmid.cus", "trainerfemfar.cus",
        "overseerbodyf3lc.cus", "overseeraxe.cus", "overseerclub.cus", "overseerhelmet.cus", null, "overseermidcf.cus",
        "overseerfar.cus", "undeadbodyf3.cus", "undeadleftarm1.cus", null, "undeadrightarm1.cus",
        "undeadrightarm2.cus", "undeadmid.cus", "undeadfar.cus", "wardenbody2f2half.cus", "wardenheads4bit.cus", null,
        "wardenmid.cus", "wardenfar.cus"
    ];

    // S6-slots-dawnstar 5.4: chest near (slot 1), mid (4, 5, 6) and far (8 to 12) top-left corners.
    private static readonly ImmutableArray<(int X, int Y)> DawnstarChestPoints =
    [
        (60, 110), (14, 97), (68, 97), (125, 97), (10, 87), (46, 87), (84, 87), (120, 87), (156, 87)
    ];

    // S6-slots-stormhold 5.2: the same slots.
    private static readonly ImmutableArray<(int X, int Y)> StormholdChestPoints =
    [
        (60, 94), (14, 97), (68, 97), (122, 97), (10, 87), (44, 87), (79, 87), (112, 87), (146, 87)
    ];

    // S6-slots-dawnstar 5.4 and S6-slots-stormhold 5.3 (equal): a whole monster or person picture, mid then far
    // (slot 1 is composed instead; its entry is unused).
    private static readonly ImmutableArray<(int X, int Y)> MonsterPoints =
    [
        (0, 0), (10, 38), (62, 38), (112, 38), (10, 44), (44, 44), (79, 44), (112, 44), (146, 44)
    ];

    private static readonly TravelsObjectPart StormholdWardenHead = new(StormholdPictures[29]!, 2, 3, 60, 10, false, false);

    /// <summary>Returns the portrait count supplied by the Stormhold character layout for this sheet.</summary>
    internal static int StormholdPortraitCount(string fileName)
    {
        if (string.Equals(fileName, StormholdWardenHead.Picture, StringComparison.OrdinalIgnoreCase))
        {
            return StormholdWardenHead.FrameCount;
        }

        foreach (var layout in StormholdNear)
        {
            if (layout.Head >= 0 && string.Equals(fileName, StormholdPictures[layout.Head], StringComparison.OrdinalIgnoreCase))
            {
                return layout.HeadFrames;
            }
        }

        return 1;
    }

    // S6-slots-dawnstar 6.3: the near rows; 0 types 1-5, 1 types 6-10, 2 types 26-40, 3 types 11-25. Each part is the
    // body point plus the stored offset, written here as its resulting point; parts in the order A, B, C.
    private static readonly ImmutableArray<NearLayout> DawnstarNear =
    [
        new(0, 2, 43, 48, 1, 3, 66, 55, [new(2, 43, 112), new(3, 61, 75), new(4, 67, 67)]),
        new(7, 2, 43, 49, 8, 3, 61, 57, [new(11, 46, 133), new(10, 60, 73), new(9, 43, 129)]),
        new(14, 3, 40, 50, -1, 0, 0, 0, [new(16, 49, 79), new(15, 51, 50), new(17, 81, 91)]),
        new(20, 3, 37, 50, -1, 0, 0, 0, [])
    ];

    // S6-slots-stormhold 6.1 "Resulting destinations": families 0 to 3; the body is frame 0 of 1, the head 4 frames;
    // parts in the order A, B, C, D.
    private static readonly ImmutableArray<NearLayout> StormholdNear =
    [
        new(0, 1, 31, 53, 1, 4, 71, 14, [new(3, 44, 51), new(4, 37, 124), new(2, 61, 117), new(0, 31, 53)]),
        new(7, 1, 31, 53, 8, 4, 58, 18, [new(11, 32, 122), new(9, 58, 119), new(10, 64, 63), new(0, 31, 53)]),
        new(14, 1, 31, 20, -1, 0, 0, 0, [new(15, 33, 45), new(16, 112, 28), new(17, 40, 20), new(18, 91, 77)]),
        new(21, 1, 31, 32, -1, 0, 0, 0, [new(22, 74, 76), new(23, 81, 57), new(24, -5, 41), new(25, 6, 76)])
    ];

    // S6-slots-dawnstar 6.4: the body frame by type 1 to 41.
    private static readonly ImmutableArray<int> DawnstarBodyFrames =
    [
        0, 1, 0, 1, 0, 0, 1, 0, 1, 0, 0, 1, 0, 1, 0, 2, 0, 2, 0, 2, 1, 2, 1, 2, 2, 0, 1, 0, 1, 0, 2, 0, 2, 0, 2, 1, 2,
        1, 2, 1, 0
    ];

    // S6-slots-dawnstar 6.4: the head frame by type 1 to 10 (the rows of the other types have no head).
    private static readonly ImmutableArray<int> DawnstarHeadFrames = [0, 0, 1, 2, 2, 1, 1, 2, 2, 2];

    // S6-slots-dawnstar 6.5: the part flags by type 1 to 41, bit 0 part A, bit 1 B, bit 2 C.
    private static readonly ImmutableArray<int> DawnstarPartFlags =
    [
        0, 3, 4, 1, 7, 0, 1, 4, 2, 3, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 5, 5, 5, 5, 5, 5, 5, 5, 3, 3, 3, 3,
        3, 3, 3, 0
    ];

    // S6-slots-stormhold 6.2: the head frame by type 1 to 41 (families 0 and 1 only have a head).
    private static readonly ImmutableArray<int> StormholdHeadFrames =
    [
        0, 0, 3, 3, 3, 2, 2, 3, 3, 3, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0
    ];

    // S6-slots-stormhold 6.2: the part flags by type 1 to 41, bit 0 part A, bit 1 B, bit 2 C, bit 3 D.
    private static readonly ImmutableArray<int> StormholdPartFlags =
    [
        0, 1, 0, 4, 5, 0, 0, 2, 4, 6, 1, 2, 5, 6, 7, 1, 2, 5, 6, 7, 3, 3, 3, 7, 7, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 10,
        10, 9, 5, 6, 0
    ];

    // S6-slots-dawnstar 7.2: the person ahead of rows 0 to 4, composed as (type, head frame).
    private static readonly ImmutableArray<(int Type, int Head)> DawnstarPeopleAhead =
        [(1, 2), (4, 1), (7, 0), (6, 2), (8, 1)];

    // S6-slots-stormhold 7.2: the person ahead of rows 0 to 5.
    private static readonly ImmutableArray<(int Type, int Head)> StormholdPeopleAhead =
        [(1, 1), (6, 1), (7, 1), (2, 1), (3, 2), (8, 0)];

    // S6-slots-dawnstar 5.3: the names offered for people that take the male bandit pictures (any other the female).
    private static readonly ImmutableArray<string> DawnstarMalePeople =
        ["C", "D", "Weapon Peddler", "Heavy Armor Peddler"];

    private readonly ImmutableArray<string> _chests;

    private TravelsObjectArt(BethesdaGame game, string extension)
    {
        Game = game;
        Extension = extension;
        _chests = ["chestnearclosed" + extension, "chestmidclosed" + extension, "chestfarclosed" + extension];
        var names = ImmutableArray.CreateBuilder<string>();
        if (game == BethesdaGame.Dawnstar)
        {
            names.AddRange(DawnstarPictures);
        }
        else
        {
            foreach (var name in StormholdPictures)
            {
                if (name is not null)
                {
                    names.Add(name);
                }
            }
        }

        names.AddRange(_chests);
        PictureNames = names.ToImmutable();
    }

    /// <summary>Dawnstar's pictures (PNG, members of <c>imgfiles.lmp</c>).</summary>
    public static TravelsObjectArt Dawnstar { get; } = new(BethesdaGame.Dawnstar, ".png");

    /// <summary>Stormhold's pictures (<c>.cus</c>, loose).</summary>
    public static TravelsObjectArt Stormhold { get; } = new(BethesdaGame.Stormhold, ".cus");

    /// <summary>The game.</summary>
    public BethesdaGame Game { get; }

    /// <summary>The pictures' extension: <c>.png</c> or <c>.cus</c>.</summary>
    public string Extension { get; }

    /// <summary>
    ///     Every picture of the game's monster picture table that names a file, then the three chest pictures: 29 for
    ///     Dawnstar, 31 for Stormhold.
    /// </summary>
    public ImmutableArray<string> PictureNames { get; }

    /// <summary>The art of a game.</summary>
    /// <param name="game">Stormhold or Dawnstar.</param>
    /// <returns>The art.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Another game.</exception>
    public static TravelsObjectArt For(BethesdaGame game)
    {
        return game switch
        {
            BethesdaGame.Stormhold => Stormhold,
            BethesdaGame.Dawnstar => Dawnstar,
            _ => throw new ArgumentOutOfRangeException(nameof(game), game,
                "Only Stormhold and Dawnstar share this view.")
        };
    }

    /// <summary>The chest picture of a distance, drawn whole.</summary>
    /// <param name="distance">0 near, 1 mid, 2 far.</param>
    /// <returns>The picture's name.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The distance is not 0 to 2.</exception>
    public string ChestPicture(int distance)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(distance);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(distance, 2);
        return _chests[distance];
    }

    /// <summary>The top-left corner of a chest picture in a slot.</summary>
    /// <param name="slot">The slot: 1, 4, 5, 6, 8, 9, 10, 11 or 12.</param>
    /// <returns>The point.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The slot never holds an object.</exception>
    public (int X, int Y) ChestPoint(int slot)
    {
        var points = DawnstarChestPoints;
        if (Game == BethesdaGame.Stormhold)
        {
            points = StormholdChestPoints;
        }

        return points[PointIndex(slot)];
    }

    /// <summary>The whole mid or far picture of a monster type.</summary>
    /// <param name="type">The monster type.</param>
    /// <param name="far">True for the far slots, false for the mid slots.</param>
    /// <returns>The picture's name, or null when the game's table has none for the type.</returns>
    public string? MonsterWhole(int type, bool far)
    {
        if (Game == BethesdaGame.Dawnstar)
        {
            // S6-slots-dawnstar 5.3: the far and mid index by type.
            var index = DawnstarMidIndex(type);
            if (index < 0)
            {
                return null;
            }

            return DawnstarPictures[far ? index + 1 : index];
        }

        // S6-slots-stormhold 5.1: mid 5, 12, 19, 26, 31; far one more.
        var stormhold = StormholdMidIndex(type);
        if (stormhold < 0)
        {
            return null;
        }

        return StormholdPictures[far ? stormhold + 1 : stormhold];
    }

    /// <summary>The top-left corner of a whole monster or person picture in a mid or far slot.</summary>
    /// <param name="slot">The slot: 4, 5, 6, 8, 9, 10, 11 or 12.</param>
    /// <returns>The point.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The slot is not a mid or far slot.</exception>
    public static (int X, int Y) MonsterPoint(int slot)
    {
        var index = PointIndex(slot);
        if (index == 0)
        {
            throw new ArgumentOutOfRangeException(nameof(slot), slot,
                "A near monster is composed of parts, not one whole picture.");
        }

        return MonsterPoints[index];
    }

    /// <summary>
    ///     The parts of a near monster (or of a person drawn as one), in drawing order; a part whose picture the game's
    ///     table lacks ends the list before it (Stormhold's types 36, 37 and 40).
    /// </summary>
    /// <param name="type">The monster type the figure is composed as.</param>
    /// <param name="headOverride">A person's own head frame, or -1 for the type's.</param>
    /// <returns>The parts; empty when the type has no composition.</returns>
    public ImmutableArray<TravelsObjectPart> NearMonster(int type, int headOverride)
    {
        if (Game == BethesdaGame.Dawnstar)
        {
            return DawnstarNearMonster(type, headOverride);
        }

        if (type == WardenType)
        {
            // S6-slots-stormhold 6.3, choice 2 for a type-41 monster: the half body, its mirror beside it, the head.
            var body = StormholdPictures[28]!;
            return
            [
                new TravelsObjectPart(body, 0, 1, 15, 32, false, false),
                new TravelsObjectPart(body, 0, 1, 15, 32, true, true),
                StormholdWardenHead
            ];
        }

        var family = StormholdFamily(type);
        if (family < 0)
        {
            return [];
        }

        var layout = StormholdNear[family];
        var parts = ImmutableArray.CreateBuilder<TravelsObjectPart>();
        parts.Add(new TravelsObjectPart(StormholdPictures[layout.Body]!, 0, layout.BodyFrames, layout.BodyX,
            layout.BodyY, false, false));
        if (layout.Head >= 0)
        {
            var head = headOverride >= 0 ? headOverride : StormholdHeadFrames[type - 1];
            parts.Add(new TravelsObjectPart(StormholdPictures[layout.Head]!, head, layout.HeadFrames, layout.HeadX,
                layout.HeadY, false, false));
        }

        var flags = StormholdPartFlags[type - 1];
        for (var part = 0; part < layout.Parts.Length; part++)
        {
            if ((flags & (1 << part)) == 0)
            {
                continue;
            }

            var spec = layout.Parts[part];
            if (StormholdPictures[spec.Picture] is not { } picture)
            {
                // S6-slots-stormhold 6.4: the draw reads the missing picture's width and throws; nothing after it.
                break;
            }

            parts.Add(new TravelsObjectPart(picture, 0, 1, spec.X, spec.Y, false, false));
        }

        return parts.ToImmutable();
    }

    /// <summary>Why a monster in a slot is named and not drawn (wholly or after some parts), or null.</summary>
    /// <param name="type">The monster type.</param>
    /// <param name="slot">The slot.</param>
    /// <returns>
    ///     Dawnstar: <see cref="CrosswiseBandsReason" /> for types 11 to 40 in any slot. Stormhold:
    ///     <see cref="MissingPartReason" /> in the near slot for a type whose composition meets a missing picture.
    ///     Otherwise null.
    /// </returns>
    public string? NotDrawnReason(int type, int slot)
    {
        if (Game == BethesdaGame.Dawnstar)
        {
            return type is >= 11 and <= 40 ? CrosswiseBandsReason : null;
        }

        return slot == 1 && StormholdNearStops(type) ? MissingPartReason : null;
    }

    /// <summary>The whole mid or far picture of a person offered to a slot (Dawnstar only).</summary>
    /// <param name="slotName">The string the game offers for the person.</param>
    /// <param name="far">True for the far slots, false for the mid slots.</param>
    /// <returns>The picture's name; null for Stormhold, whose people are never in a slot.</returns>
    /// <exception cref="ArgumentNullException">The name is null.</exception>
    public string? PersonWhole(string slotName, bool far)
    {
        ArgumentNullException.ThrowIfNull(slotName);
        if (Game != BethesdaGame.Dawnstar)
        {
            return null;
        }

        // S6-slots-dawnstar 5.3 and 7.1: "W" the Gehenoth (an offer no caller makes), four names the male bandit,
        // every other name the female bandit.
        var mid = 12;
        if (string.Equals(slotName, "W", StringComparison.Ordinal))
        {
            mid = 24;
        }
        else if (DawnstarMalePeople.Contains(slotName, StringComparer.Ordinal))
        {
            mid = 5;
        }

        return DawnstarPictures[far ? mid + 1 : mid];
    }

    /// <summary>How the person of a people-table row is composed when straight ahead.</summary>
    /// <param name="row">The people-table row.</param>
    /// <returns>The type and head frame, or null when the row is not drawn (a Dawnstar champion) or unknown.</returns>
    public (int Type, int Head)? PersonAhead(int row)
    {
        var table = DawnstarPeopleAhead;
        if (Game == BethesdaGame.Stormhold)
        {
            table = StormholdPeopleAhead;
        }

        if (row < 0 || row >= table.Length)
        {
            return null;
        }

        return table[row];
    }

    /// <summary>Why the person of a people-table row is named and not drawn, at any distance, or null.</summary>
    /// <param name="row">The people-table row.</param>
    /// <returns><see cref="ChampionReason" /> for Dawnstar's rows 5 to 8, else null.</returns>
    public string? PersonNotDrawnReason(int row)
    {
        return Game == BethesdaGame.Dawnstar && row is >= 5 and <= 8 ? ChampionReason : null;
    }

    /// <summary>
    ///     The one picture that stands for an object outside the view: the middle-distance picture of the slots two
    ///     cells ahead.
    /// </summary>
    /// <param name="kind">The object's kind.</param>
    /// <param name="type">A monster's type (else not read).</param>
    /// <param name="slotName">A person's slot string (else not read).</param>
    /// <returns>The picture's name, or null when the game has no single picture for it (Stormhold's people).</returns>
    public string? CardPicture(TravelsSlotKind kind, int type, string? slotName)
    {
        return kind switch
        {
            TravelsSlotKind.Monster => MonsterWhole(type, false),
            TravelsSlotKind.Chest => ChestPicture(1),
            TravelsSlotKind.Person when slotName is not null => PersonWhole(slotName, false),
            _ => null
        };
    }

    /// <summary>The index of a slot in the point tables: slot 1, then 4 to 6, then 8 to 12.</summary>
    private static int PointIndex(int slot)
    {
        return slot switch
        {
            1 => 0,
            >= 4 and <= 6 => slot - 3,
            >= 8 and <= 12 => slot - 4,
            _ => throw new ArgumentOutOfRangeException(nameof(slot), slot,
                "Only slots 1, 4, 5, 6, 8, 9, 10, 11 and 12 hold an object.")
        };
    }

    /// <summary>Dawnstar's mid picture index of a type (the far index is one more), or -1.</summary>
    private static int DawnstarMidIndex(int type)
    {
        return type switch
        {
            >= 1 and <= 5 => 5,
            >= 6 and <= 10 => 12,
            >= 11 and <= 25 => 21,
            >= 26 and <= 40 => 18,
            41 or 42 => 24,
            _ => -1
        };
    }

    /// <summary>Stormhold's family of a type (S6-slots-stormhold 5.1), or -1 (type 41 has its own composition).</summary>
    private static int StormholdFamily(int type)
    {
        return type switch
        {
            >= 1 and <= 5 => 0,
            >= 6 and <= 10 => 1,
            >= 11 and <= 25 => 2,
            >= 26 and <= 40 => 3,
            _ => -1
        };
    }

    /// <summary>Stormhold's mid picture index of a type (the far index is one more), or -1.</summary>
    private static int StormholdMidIndex(int type)
    {
        if (type == WardenType)
        {
            return 31;
        }

        var family = StormholdFamily(type);
        return family < 0 ? -1 : 5 + 7 * family;
    }

    /// <summary>Whether a Stormhold near type flags a part whose picture the table lacks.</summary>
    private static bool StormholdNearStops(int type)
    {
        var family = StormholdFamily(type);
        if (family < 0)
        {
            return false;
        }

        var layout = StormholdNear[family];
        var flags = StormholdPartFlags[type - 1];
        for (var part = 0; part < layout.Parts.Length; part++)
        {
            if ((flags & (1 << part)) != 0 && StormholdPictures[layout.Parts[part].Picture] is null)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Dawnstar's near monster (S6-slots-dawnstar 6.1 to 6.5).</summary>
    private static ImmutableArray<TravelsObjectPart> DawnstarNearMonster(int type, int headOverride)
    {
        if (type is 41 or 42)
        {
            // S6-slots-dawnstar 6.3: the Gehenoth body, frame 0 for type 41 and 1 for type 42, of 2.
            return [new TravelsObjectPart(DawnstarPictures[23], type - 41, 2, 33, 48, false, false)];
        }

        var row = type switch
        {
            >= 1 and <= 5 => 0,
            >= 6 and <= 10 => 1,
            >= 26 and <= 40 => 2,
            >= 11 and <= 25 => 3,
            _ => -1
        };
        if (row < 0)
        {
            return [];
        }

        var layout = DawnstarNear[row];
        var parts = ImmutableArray.CreateBuilder<TravelsObjectPart>();
        parts.Add(new TravelsObjectPart(DawnstarPictures[layout.Body], DawnstarBodyFrames[type - 1], layout.BodyFrames,
            layout.BodyX, layout.BodyY, false, false));
        if (layout.Head >= 0)
        {
            var head = headOverride >= 0 ? headOverride : DawnstarHeadFrames[type - 1];
            parts.Add(new TravelsObjectPart(DawnstarPictures[layout.Head], head, layout.HeadFrames, layout.HeadX,
                layout.HeadY, false, false));
        }

        var flags = DawnstarPartFlags[type - 1];
        for (var part = 0; part < layout.Parts.Length; part++)
        {
            if ((flags & (1 << part)) != 0)
            {
                var spec = layout.Parts[part];
                parts.Add(new TravelsObjectPart(DawnstarPictures[spec.Picture], 0, 1, spec.X, spec.Y, false, false));
            }
        }

        return parts.ToImmutable();
    }

    /// <summary>One part of a near layout: the picture table index and the resulting point.</summary>
    private readonly record struct NearPart(int Picture, int X, int Y);

    /// <summary>
    ///     A near layout: the body picture, frame count and point; the head picture (-1 none), frame count and point; the
    ///     parts in flag order.
    /// </summary>
    private readonly record struct NearLayout(
        int Body,
        int BodyFrames,
        int BodyX,
        int BodyY,
        int Head,
        int HeadFrames,
        int HeadX,
        int HeadY,
        ImmutableArray<NearPart> Parts);
}
