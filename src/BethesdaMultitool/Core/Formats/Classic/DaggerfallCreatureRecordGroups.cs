namespace BethesdaMultitool.Core.Formats.Classic;

/// <summary>
///     How the actor view groups a Daggerfall creature archive's records into clips: runs of
///     <see cref="ViewsPerGroup" /> from record 0, each run one clip whose records are its views, and the records after
///     the last whole run (fewer than five) a clip each, with one view.
///     <para>
///         Warning: INFERRED from the data, not read from FALL.EXE. Measured on the Steam install's ARENA2
///         (2026-11-30): 41 of the 42 installed creature archives (TEXTURE.255 to .297, .294 absent) hold 15, 20 or 25
///         records; in 40 of the 42 the five records of every whole run have one frame count (not in TEXTURE.285, whose
///         run 1 holds 6, 5, 6, 6 and 6 frames, nor TEXTURE.288, run 0 4, 4, 4, 8, 4); TEXTURE.284 holds 24, its last
///         four (4, 8, 9 and 9 frames) like no run.
///         The actor view uses this grouping only where the install has no monster script (the 1995 demos have no
///         MONSTER.BSA); elsewhere <see cref="BethesdaMultitool.Core.Formats.Daggerfall.DaggerfallMonsterScript" />
///         names each state's records and FALL.EXE's draw gives the views, three of them mirrored. Here a run's
///         records are labeled as views by position, no view is mirrored, and no run is named.
///     </para>
/// </summary>
internal static class DaggerfallCreatureRecordGroups
{
    /// <summary>The records of one whole run.</summary>
    internal const int ViewsPerGroup = 5;

    /// <summary>Groups an archive's records.</summary>
    /// <param name="recordCount">The archive header's record count, 0 or more.</param>
    /// <returns>Each group's first record and record count, in record order.</returns>
    internal static IReadOnlyList<DaggerfallCreatureRecordGroup> For(int recordCount)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(recordCount);
        var groups = new List<DaggerfallCreatureRecordGroup>();
        var first = 0;
        for (; first + ViewsPerGroup <= recordCount; first += ViewsPerGroup)
        {
            groups.Add(new DaggerfallCreatureRecordGroup(first, ViewsPerGroup));
        }

        for (; first < recordCount; first++)
        {
            groups.Add(new DaggerfallCreatureRecordGroup(first, 1));
        }

        return groups;
    }
}
