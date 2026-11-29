namespace BethesdaMultitool.Core.Formats.Travels.OblivionPsp;

/// <summary>What <see cref="OblivionPspTextLookup" /> found for one text key of an Oblivion PSP conversation or quest.</summary>
internal enum OblivionPspTextState
{
    /// <summary>The read string database holds the key; its text is given.</summary>
    Present,

    /// <summary>
    ///     The read string database does not hold the key. Read (the program reading, rule 19, Read by both, 2007-1-31): a
    ///     Line's or Choice's key that is 0 or missing shows "NO STRING" in the game; for any other build not read.
    /// </summary>
    Absent,

    /// <summary>The pack holds no string database that parses, so no key can be looked up.</summary>
    NoDatabase,

    /// <summary>
    ///     No key is stored: a hashed name (a quest's title or description) whose hash is 0 (Measured: some quests store
    ///     their description with hash 0; the census checks a title or description key only when its hash is not 0).
    /// </summary>
    NotStored
}
