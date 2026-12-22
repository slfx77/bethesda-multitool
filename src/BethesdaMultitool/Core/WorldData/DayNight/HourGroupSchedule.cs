namespace BethesdaMultitool.Core.WorldData.DayNight;

/// <summary>
///     The animation groups one script plays on its object over the day, at the resolution of <see cref="HourSchedule" />.
///     New Vegas lights much of its night this way: the casino glows and lit windows are never enabled or disabled, their
///     script plays the model's "on" group (Left, or Forward and then a looping one) in the evening and its "off" group
///     (Right or Backward) in the morning.
///     <para>
///         A slot holds every group whose guard can be true at that hour, in the order written: a sign that warms up
///         and then flickers has both. Which of them the object rests in is the model's to say
///         (<see cref="Formats.Nif.Rendering.Animation.NifHourGroups{T}" />). Every group must be guarded by the hour, and the
///         day must hold more than one state, or there is no schedule: a script that plays a group for another reason
///         says nothing about the time of day.
///     </para>
/// </summary>
internal sealed class HourGroupSchedule
{
    private const float HoursPerSlot = 24f / HourSchedule.SlotsPerDay;

    private readonly string[][] _groups;

    private HourGroupSchedule(string[][] groups)
    {
        _groups = groups;
    }

    /// <summary>The groups the script can be playing at <paramref name="hour" />, in the order written.</summary>
    internal IReadOnlyList<string> GroupsAt(float hour)
    {
        return _groups[HourSchedule.SlotOf(hour)];
    }

    /// <summary>The day of <paramref name="actions" />, or null when they describe none (see the class remarks).</summary>
    internal static HourGroupSchedule? Build(IReadOnlyList<HourGroupAction> actions)
    {
        if (actions.Count == 0 || !actions.All(static action => action.Guard.ContainsHourComparison))
        {
            return null;
        }

        // One array for each state, so a change of state is a change of reference, at midnight too.
        var states = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);
        var groups = new string[HourSchedule.SlotsPerDay][];
        for (var slot = 0; slot < groups.Length; slot++)
        {
            // The slot's centre, as HourSchedule samples it: an authored boundary never lands on a compared value.
            var hour = (slot + 0.5f) * HoursPerSlot;
            var playing = actions.Where(action => action.Guard.Evaluate(hour) != HourTruth.False)
                .Select(static action => action.Group).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            var key = string.Join('|', playing);
            if (!states.TryGetValue(key, out var state))
            {
                states[key] = state = playing;
            }

            groups[slot] = state;
        }

        // A stretch no statement covers keeps playing what came before it, around midnight.
        var first = Array.FindIndex(groups, static slot => slot.Length > 0);
        if (first < 0)
        {
            return null;
        }

        for (var step = 1; step <= groups.Length; step++)
        {
            var slot = (first + step) % groups.Length;
            if (groups[slot].Length == 0)
            {
                groups[slot] = groups[(slot + groups.Length - 1) % groups.Length];
            }
        }

        return Array.TrueForAll(groups, slot => ReferenceEquals(slot, groups[0]))
            ? null
            : new HourGroupSchedule(groups);
    }
}
