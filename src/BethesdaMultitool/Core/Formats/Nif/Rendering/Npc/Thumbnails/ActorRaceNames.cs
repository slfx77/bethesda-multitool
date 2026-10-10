using BethesdaMultitool.Core.Formats.Esm.Models;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Thumbnails;

/// <summary>
///     Race display names for actor captions, read from the record collection the Actors tab currently browses: a race's
///     FULL name, else its Editor ID. The table is rebuilt only when the collection instance changes (a new analysis, a
///     load-order switch, the semantic parse finishing after the list was published), so each caption read is one lookup.
///     Used on the UI thread only.
/// </summary>
internal sealed class ActorRaceNames
{
    private readonly Func<RecordCollection?> _records;
    private Dictionary<uint, string> _names = [];
    private RecordCollection? _source;

    /// <summary>Reads the current collection on each lookup; a null collection names nothing.</summary>
    /// <param name="records">The record collection the actor list was built from, read when a caption asks.</param>
    internal ActorRaceNames(Func<RecordCollection?> records)
    {
        ArgumentNullException.ThrowIfNull(records);
        _records = records;
    }

    /// <summary>The race's display name, or null when the collection is absent or does not name it.</summary>
    /// <param name="raceFormId">The race FormID a list row carries.</param>
    /// <returns>The FULL name, else the Editor ID, else null.</returns>
    internal string? Resolve(uint raceFormId)
    {
        var records = _records();
        if (records is null)
        {
            return null;
        }

        if (!ReferenceEquals(records, _source))
        {
            _names = Build(records);
            _source = records;
        }

        return _names.GetValueOrDefault(raceFormId);
    }

    /// <summary>Indexes every race that has a FULL name or Editor ID; a later record of one FormID wins.</summary>
    /// <param name="records">The record collection.</param>
    /// <returns>Race FormID to display name.</returns>
    internal static Dictionary<uint, string> Build(RecordCollection records)
    {
        ArgumentNullException.ThrowIfNull(records);
        var names = new Dictionary<uint, string>();
        foreach (var race in records.Races)
        {
            if (!string.IsNullOrWhiteSpace(race.FullName))
            {
                names[race.FormId] = race.FullName;
            }
            else if (!string.IsNullOrWhiteSpace(race.EditorId))
            {
                names[race.FormId] = race.EditorId;
            }
        }

        return names;
    }
}
