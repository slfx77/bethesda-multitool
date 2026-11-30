namespace BethesdaMultitool.Core.Formats.Classic;

/// <summary>One clip of a Daggerfall creature archive (<see cref="DaggerfallCreatureRecordGroups" />).</summary>
/// <param name="FirstRecord">The group's first record.</param>
/// <param name="RecordCount">Its records, each one view: 5, or 1 for a record after the last whole run.</param>
internal readonly record struct DaggerfallCreatureRecordGroup(int FirstRecord, int RecordCount);
