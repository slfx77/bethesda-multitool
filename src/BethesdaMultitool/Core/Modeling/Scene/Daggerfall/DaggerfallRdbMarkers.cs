using BethesdaMultitool.Core.Formats.Daggerfall;

namespace BethesdaMultitool.Core.Modeling.Scene.Daggerfall;

/// <summary>
///     FALL.EXE's handling of the TEXTURE.199 flats of an RDB dungeon block, the "Editor Requred Flats" set (B5, read from
///     FALL.EXE 1.07 and the 1.0 CD and independently verified, 2026-10-09: <see cref="Evidence" />): the scene keeps them as
///     marker rows with their roles (<see cref="DaggerfallRdbMarkerRole" />) and never builds a billboard for them, as the RMB
///     scene keeps its own TEXTURE.199 flats.
/// </summary>
/// <remarks>
///     <para>
///         What the game does: every TEXTURE.199 flat becomes a kind-0x22 object, except record 10 outside the dungeon slot
///         whose grid entry carries the start flag, where no object exists (<see cref="IsCreated" />). Kind 0x22 is drawn only
///         while the marker byte is set (the <c>marker</c> option, or the automap while it runs), so in the default state no
///         dungeon TEXTURE.199 flat is drawn. At run time, once a marker's cell is activated near the player, records 15 and
///         16 become monsters, record 19 a drawn treasure pile and record 20 a TEXTURE.206 record that stays a marker; the
///         scene shows the load state and says so.
///     </para>
///     <para>
///         A block read alone has no grid entry, so whether its record-10 flat exists depends on the dungeon slot it fills:
///         the scene keeps it as a start marker and says why (<see cref="AloneStartNote" />).
///     </para>
/// </remarks>
internal static class DaggerfallRdbMarkers
{
    /// <summary>The TEXTURE set of the markers.</summary>
    public const int Archive = DaggerfallSceneFlats.EditorArchive;

    /// <summary>The marker rule.</summary>
    public const string RuleId = "bmt.daggerfall.rdb.markers/1";

    /// <summary>The kind FALL.EXE gives a created marker object.</summary>
    public const int ObjectKind = 0x22;

    /// <summary>The flag of a MAPS.BSA grid entry's block word that marks the dungeon's start block.</summary>
    public const int StartFlag = 0x400;

    /// <summary>The evidence of <see cref="RuleId" />: load, draw gate and roles.</summary>
    public const string Evidence =
        "read from FALL.EXE 1.07 (the 1.0 CD identical but for stack slots) and independently verified (B5, 2026-10-09, " +
        "TestOutput/fall-exe-dungeon-199-person-flats-re-20261009 and -verify): rdb_parse_objects (0x36233) turns every " +
        "TEXTURE.199 flat into a kind-0x22 object through sub_844fb, dispatching r = (texture word & 0x1F) - 2 unsigned " +
        "(0x36420..0x3642A), except record 10 (r = 8), which it creates only when the slot's grid entry carries the start " +
        "flag 0x400 (0x3656C..0x3657E; emulated: created at (1, 0) with the flag, not at (0, 0) without it); kind 0x22 " +
        "reaches a draw only through sub_830c7 (0x83716) and the automap's object drawer sub_83edf (0x840C9), both " +
        "skipping while the marker byte [0x1A5C25] is 0, which only the args.c option marker (0x82C10) and the automap " +
        "sub_26904 (set while it runs, restored on exit) write; measured 0 in the Privateer's Hold and city captures, so " +
        "by default no dungeon TEXTURE.199 flat is drawn; retail placements over 4,232 dungeons: #8 775, #10 11,476 " +
        "(4,232 in start blocks, 7,244 elsewhere with no object), #11 10,415, #15 288,467, #16 3,794, #17 4,780, " +
        "#18 10,334, #19 54,573, #20 53,893";

    /// <summary>The evidence of the roles' payloads and run-time replacements.</summary>
    public const string RoleEvidence =
        "read (B5, verified): #15 copies word +2 to payload +0x13 (1 + rand() % 6 when it is 0, sub_7d6ae(1, 6)), byte +5 " +
        "to +0x17 and byte +0xA to +0x24 (0x364B1..0x36516); #16 copies byte +4, the monster id, to +0x13, byte +5 to " +
        "+0x17, byte +2 to +0x23 and byte +0xA to +0x24 (0x36456..0x364AC); #11 and #18 take counter B, every other created " +
        "marker counter A (sub_844fb 0x8458E..0x845D3); once a marker's cell is activated near the player, sub_7d819 " +
        "(0x7DA5A..0x7DB53) makes #15 and #16 kind-0x12 monsters (sub_2599f), drops #19 to the floor as a drawn kind-0x21 " +
        "TEXTURE.216 pile of a random record of a 20-entry table (sub_85992), and drops #20 to the floor with a TEXTURE.206 " +
        "record seeded by srand(serial & 0xFFFF) while it stays kind 0x22 (sub_8591a); the scene shows the load state";

    /// <summary>The evidence of the cell parameters every record-10 flat sets, created or not.</summary>
    public const string CellParametersEvidence =
        "read (B5 verifier, additional finding 1): before the start-flag test every record-10 flat sets [0x1995F8] = word " +
        "+2 when non-zero (default 0x10), [0x1995FC] = -(byte +5 << 3) when byte +5 is non-zero (default 0x2710) and " +
        "[0x1962A1] = byte +4 (0x3651F..0x36567); load_dungeon_block resets them per block (0x35E0A..0x35E20) and copies " +
        "them into each non-empty list's cell at +0x17, +0x19 and +0x13 (0x360A2..0x360EE); their meaning is not " +
        "established (retail: 3,370 of the 7,244 non-start and 1,632 of the 4,232 start records carry non-default values)";

    /// <summary>Why a block read alone keeps its record-10 flat as a start marker.</summary>
    public const string AloneStartNote =
        "a block read alone has no MAPS.BSA grid entry, and FALL.EXE creates the record-10 start marker only in the dungeon " +
        "slot whose grid entry carries the start flag 0x400, so this marker exists in a dungeon only where this block is " +
        "the start block; it is kept here as a start marker";

    /// <summary>Why a record-10 flat outside the start block is no marker.</summary>
    public const string NotCreatedNote =
        "a TEXTURE.199 record-10 flat in a dungeon slot whose grid entry does not carry the start flag 0x400: FALL.EXE " +
        "creates no object for it (rdb_parse_objects 0x3656C..0x3657E; 7,244 retail placements), so it is no marker and " +
        "is not in " + DaggerfallSceneNativeState.MarkersKind + "; its words still set the block's cell parameters";

    /// <summary>Whether a flat is a TEXTURE.199 marker.</summary>
    /// <param name="flat">The flat resource.</param>
    /// <returns>True for archive 199.</returns>
    public static bool IsMarker(DaggerfallRdbFlatResource flat)
    {
        return flat.TextureArchive == Archive;
    }

    /// <summary>The role of a TEXTURE.199 record: the engine's dispatch on (record &amp; 0x1F).</summary>
    /// <param name="record">The record (the texture word &amp; 0x7F).</param>
    /// <returns>The role.</returns>
    public static DaggerfallRdbMarkerRole RoleOf(int record)
    {
        return (record & 0x1F) switch
        {
            10 => DaggerfallRdbMarkerRole.Start,
            11 or 18 => DaggerfallRdbMarkerRole.Quest,
            15 => DaggerfallRdbMarkerRole.RandomMonster,
            16 => DaggerfallRdbMarkerRole.FixedMonster,
            19 => DaggerfallRdbMarkerRole.Treasure,
            20 => DaggerfallRdbMarkerRole.RandomFlat,
            _ => DaggerfallRdbMarkerRole.Plain
        };
    }

    /// <summary>
    ///     Whether FALL.EXE creates a marker's object in a placement: true for every role but a start marker, which exists
    ///     only in the dungeon slot carrying the start flag; null for a start marker of a block read alone (no grid entry).
    /// </summary>
    /// <param name="placed">The placed block.</param>
    /// <param name="flat">A TEXTURE.199 flat of the block.</param>
    /// <returns>True, false, or null when the placement cannot tell.</returns>
    public static bool? IsCreated(DaggerfallScenePlacedBlock placed, DaggerfallRdbFlatResource flat)
    {
        ArgumentNullException.ThrowIfNull(placed);
        if (RoleOf(flat.TextureRecord) != DaggerfallRdbMarkerRole.Start)
        {
            return true;
        }

        return placed.Slot is null ? null : placed.IsStartBlock;
    }

    /// <summary>What the run-time pass does with a role (see <see cref="RoleEvidence" />).</summary>
    /// <param name="role">The role.</param>
    /// <returns>A one-line description.</returns>
    public static string RunTime(DaggerfallRdbMarkerRole role)
    {
        return role switch
        {
            DaggerfallRdbMarkerRole.Start => "the player's start in this dungeon; never replaced",
            DaggerfallRdbMarkerRole.Quest => "a quest marker; never replaced by the activation pass",
            DaggerfallRdbMarkerRole.RandomMonster =>
                "becomes a kind-0x12 monster when its cell activates (sub_2599f), and a marker again when it leaves range",
            DaggerfallRdbMarkerRole.FixedMonster =>
                "becomes a kind-0x12 monster of its monster id when its cell activates (sub_2599f)",
            DaggerfallRdbMarkerRole.Treasure =>
                "becomes a drawn kind-0x21 TEXTURE.216 treasure pile on the floor when its cell activates (sub_85992; the " +
                "record is random, so none is drawn here)",
            DaggerfallRdbMarkerRole.RandomFlat =>
                "takes a TEXTURE.206 record seeded by its serial and drops to the floor when its cell activates " +
                "(sub_8591a), but stays a kind-0x22 marker, drawn only with the marker option",
            _ => "a plain kind-0x22 marker with no handler"
        };
    }

    /// <summary>A role's name as the marker rows spell it.</summary>
    /// <param name="role">The role.</param>
    /// <returns>The name.</returns>
    public static string Name(DaggerfallRdbMarkerRole role)
    {
        return role.ToString();
    }
}
