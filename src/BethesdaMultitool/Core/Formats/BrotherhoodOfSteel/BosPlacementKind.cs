namespace BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;

/// <summary>
///     What one entry of a level's placement list names (docs/formats/bos-level-worlds.md section 14.3): the engine
///     widens the name to UTF-16, name-hashes it and looks it up in the LEVEL <c>.DDF</c> only, after handling a fixed
///     set of special names before the class dispatch.
/// </summary>
internal enum BosPlacementKind
{
    /// <summary>
    ///     A special name the engine handles before the class dispatch and places at the entry's position:
    ///     <c>Player1</c>, <c>waypoint</c>, <c>routepoint</c>, <c>Trigger</c> or <c>poketrigger</c>.
    /// </summary>
    Special,

    /// <summary>
    ///     <c>charAmbient_Light</c>, <c>charDirectional_Light</c> or <c>charDirectional_LightD</c>: special names whose
    ///     x, y, z are a color or a direction, not a position (spec 14.3).
    /// </summary>
    Light,

    /// <summary>A name whose name hash keys a record of the level <c>.DDF</c> (spec 14.3: classes 1, 0, 6, 3, 13, 2, ...).</summary>
    Record,

    /// <summary>A name no record of the level <c>.DDF</c> keys: the engine ignores the entry (spec 14.3: 328 retail entries).</summary>
    Unresolved,

    /// <summary>A negative name offset: the entry names nothing (none on retail).</summary>
    Unnamed
}
