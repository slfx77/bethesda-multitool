namespace BethesdaMultitool.Core.Formats.Travels.OblivionPsp;

/// <summary>
///     The texts of an Oblivion PSP pack's conversations and quests, looked up by key in the ONE string database the pack's
///     <see cref="OblivionPspStringDatabases" /> read (<see cref="OblivionPspStringDatabases.Read" />), never in another
///     language's member. The keys are stored little-endian in the resources; the lookup is
///     <see cref="OblivionPspStringDatabase.Find" />.
/// </summary>
/// <remarks>
///     Measured (the conversation layout study's key census of 2026-11-17, key occurrences over every place, checked /
///     present / absent): 579 / 578 / 1 in 2006-11-21, 660 / 613 / 47 in 2007-1-11, 2007-1-31 and 2007-2-1, 760 / 715 / 45
///     in 2007-4-27. Measured: within each later build the six <c>.sdb</c> members are byte-identical, so the language
///     read changes no answer there.
/// </remarks>
internal sealed class OblivionPspTextLookup
{
    /// <summary>Holds the database looked in.</summary>
    /// <param name="database">The read database, or null when the pack holds none that parses.</param>
    public OblivionPspTextLookup(OblivionPspStringDatabase? database)
    {
        Database = database;
    }

    /// <summary>The database looked in, or null.</summary>
    public OblivionPspStringDatabase? Database { get; }

    /// <summary>
    ///     The text of a key: <see cref="OblivionPspTextState.Present" /> with its text,
    ///     <see cref="OblivionPspTextState.Absent" />, or <see cref="OblivionPspTextState.NoDatabase" />. Key 0 is looked up
    ///     as any other key (a Line or Choice stores its key as it is).
    /// </summary>
    /// <param name="key">The stored key.</param>
    /// <returns>The result.</returns>
    public OblivionPspText Find(uint key)
    {
        if (Database is null)
        {
            return new OblivionPspText(OblivionPspTextState.NoDatabase, key, null);
        }

        return Database.Find(key) is { } entry
            ? new OblivionPspText(OblivionPspTextState.Present, key, entry.Text)
            : new OblivionPspText(OblivionPspTextState.Absent, key, null);
    }

    /// <summary>
    ///     The text of a hashed name (a quest's title or description): <see cref="OblivionPspTextState.NotStored" /> when its
    ///     hash is 0, whatever the database holds, else <see cref="Find" /> of the hash.
    /// </summary>
    /// <param name="name">The hashed name.</param>
    /// <returns>The result.</returns>
    public OblivionPspText FindHashed(OblivionPspHashedName name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return name.StoredHash == 0 ? new OblivionPspText(OblivionPspTextState.NotStored, 0, null) : Find(name.StoredHash);
    }
}
