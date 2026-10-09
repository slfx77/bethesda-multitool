namespace BethesdaMultitool.Core.Modeling.Scene.Daggerfall;

/// <summary>
///     What FALL.EXE makes of one TEXTURE.199 flat of an RDB dungeon block, by its record (<see cref="DaggerfallRdbMarkers" />):
///     rdb_parse_objects computes r = (texture word &amp; 0x1F) - 2 and dispatches on it unsigned (1.07 0x36418..0x36595),
///     and the run-time pass sub_7d819 replaces some of the resulting kind-0x22 markers once their cell is activated near the
///     player (0x7DA5A..0x7DB53). TEXTURE.199 has 23 records, so masking with 0x1F equals masking with 0x7F on retail data.
/// </summary>
internal enum DaggerfallRdbMarkerRole
{
    /// <summary>
    ///     Record 10 (r = 8): the start marker. FALL.EXE creates it only in the dungeon slot whose grid entry carries the
    ///     start flag (0x400); elsewhere no object exists, though its words still set the block's cell parameters.
    /// </summary>
    Start,

    /// <summary>Records 11 and 18 (r = 9 and 16): quest markers, the only ones whose serials come from counter B (0xFA00 up).</summary>
    Quest,

    /// <summary>
    ///     Record 15 (r = 13): a random monster. Its creature payload takes the flat's word +2 (the level word; 0 draws
    ///     1 + rand() % 6 at load) and becomes a kind-0x12 monster when the cell activates.
    /// </summary>
    RandomMonster,

    /// <summary>Record 16 (r = 14): a fixed monster. Its creature payload takes the flat's byte +4, the monster id.</summary>
    FixedMonster,

    /// <summary>
    ///     Record 19 (r = 17): a treasure marker. At activation sub_85992 drops it to the floor and turns it into a drawn
    ///     kind-0x21 TEXTURE.216 pile (a random record of a 20-entry table).
    /// </summary>
    Treasure,

    /// <summary>
    ///     Record 20 (r = 18): a random flat. At activation sub_8591a drops it to the floor and gives it a TEXTURE.206 record
    ///     seeded by its serial, but leaves it kind 0x22, so it is drawn only with the marker option.
    /// </summary>
    RandomFlat,

    /// <summary>Any other record (8, 17, and 0 and 1 through the unsigned wrap): a plain kind-0x22 marker with no handler.</summary>
    Plain
}
