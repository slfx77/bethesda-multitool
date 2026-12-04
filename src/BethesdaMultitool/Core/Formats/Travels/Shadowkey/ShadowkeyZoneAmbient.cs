using System.Globalization;

namespace BethesdaMultitool.Core.Formats.Travels.Shadowkey;

/// <summary>Describes the ambient requests written in a zone's Init and joins each to that zone's sound list.</summary>
internal static class ShadowkeyZoneAmbient
{
    /// <summary>Returns the authored requests in source order, or null when the selected Init contains none.</summary>
    public static string? Describe(ShadowkeySimkinScript? script, string path, ShadowkeySoundList? sounds)
    {
        if (script is null)
        {
            return null;
        }

        var index = ShadowkeyMenuReader.FirstMethodIndex(script, "Init");
        if (index < 0)
        {
            return null;
        }

        var requests = new List<string>();
        var includeListedOgg = false;
        foreach (var call in script.Methods[index].Calls)
        {
            if (call.Receiver is not ("" or "self" or "Level") ||
                !call.Method.Equals("PlayAmbient", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var target = call.Arguments is [{ Kind: ShadowkeySimkinArgumentKind.Integer } slot, ..]
                ? sounds?.Find(slot.Value) : null;
            var selected = call.Arguments.Count switch
            {
                0 or > 3 => "unsupported argument count",
                _ when call.Arguments[0].Kind != ShadowkeySimkinArgumentKind.Integer => "slot is an expression",
                _ when sounds is null => "sound list unavailable",
                _ => target switch
                {
                    null => "slot outside sound list",
                    { IsEmpty: true } row => row.Name + " (empty slot)",
                    { } row => row.Name
                }
            };
            includeListedOgg |= call.Arguments.Count is >= 1 and <= 3 && target is not { IsMusic: true };
            var conditional = call.IsConditional ? " (conditional)" : string.Empty;
            requests.Add(string.Create(CultureInfo.InvariantCulture,
                $"{selected} | {call.Describe()}{conditional} | {path}:{call.Line}"));
        }

        if (includeListedOgg && sounds is not null)
        {
            var listed = sounds.Slots.Where(static row => row.IsMusic).Select(static row =>
                string.Create(CultureInfo.InvariantCulture, $"{row.Name} (slot {row.Slot})")).ToArray();
            if (listed.Length > 0)
            {
                requests.Add("Listed Ogg: " + string.Join(", ", listed));
            }
        }

        return requests.Count == 0 ? null : string.Join("\n", requests);
    }
}
