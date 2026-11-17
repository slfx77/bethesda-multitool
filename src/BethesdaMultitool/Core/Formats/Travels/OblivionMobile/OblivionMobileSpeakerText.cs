using System.Globalization;
using System.Text;

namespace BethesdaMultitool.Core.Formats.Travels.OblivionMobile;

/// <summary>
///     The words of a dialog line's speaker: the name shown, the note of the record form, the core of a listing note,
///     and the listing notes of a script (docs/formats/reference/travels-mobile.md, "Oblivion mobile: conversations").
/// </summary>
internal static class OblivionMobileSpeakerText
{
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    /// <summary>The name shown before a dialog line's text.</summary>
    public static string Shown(OblivionMobileSpeaker speaker)
    {
        switch (speaker.Kind)
        {
            case OblivionMobileSpeakerKind.Named:
                return DisplayName(speaker.Name);
            case OblivionMobileSpeakerKind.PlacedElsewhere:
                return speaker.Name ?? string.Empty;
            case OblivionMobileSpeakerKind.Player:
                return speaker.Name is null ? "(the player)" : DisplayName(speaker.Name);
            case OblivionMobileSpeakerKind.Unnamed:
            case OblivionMobileSpeakerKind.FromText:
                return speaker.Name is null ? "(no name)" : DisplayName(speaker.Name);
            default:
                return "(not known)";
        }
    }

    /// <summary>A placed name for display: escaped, or "an unnamed actor".</summary>
    public static string PlacementName(OblivionMobilePlacement placement)
    {
        return placement.Name is null ? "an unnamed actor" : DisplayName(placement.Name);
    }

    /// <summary>The speaker note of a line of the Lines field (record form).</summary>
    public static string RecordNote(OblivionMobileSpeaker speaker)
    {
        var slot = speaker.Slot ?? 0;
        switch (speaker.Kind)
        {
            case OblivionMobileSpeakerKind.Named:
                var named = speaker.FromLevelStart
                    ? string.Create(Invariant, $"slot {slot} as placed at level start ({Source(speaker)})")
                    : string.Create(Invariant, $"slot {slot} ({Source(speaker)})");
                return named + RecordSuffixes(speaker, true);
            case OblivionMobileSpeakerKind.Player:
                return speaker.Name is null ? "the player; no new-game SPAWN names it in this install" : "the player";
            case OblivionMobileSpeakerKind.Unnamed:
                var unnamed = speaker.FromLevelStart
                    ? string.Create(Invariant,
                        $"slot {slot} holds an unnamed actor as placed at level start ({Source(speaker)})")
                    : string.Create(Invariant, $"slot {slot} holds an unnamed actor ({Source(speaker)})");
                unnamed += speaker.ColonName ? "; the text before its first colon" : "; no colon in the text";
                return unnamed + RecordSuffixes(speaker, true);
            case OblivionMobileSpeakerKind.FromText:
                return speaker.ColonName ? "the text before its first colon" : "SAY with no colon in the text";
            case OblivionMobileSpeakerKind.PlacedElsewhere:
                var placed = new List<string>();
                foreach (var placement in speaker.PlacedBy.Take(OblivionMobileConversations.MaximumChangers))
                {
                    placed.Add(string.Create(Invariant,
                        $"start label {placement.StartLabel} ({placement.Short}), SPAWN at {placement.SpawnOffset}"));
                }

                var text = string.Create(Invariant, $"slot {slot}, empty at level start: placed by ")
                           + string.Join(", or by ", placed);
                if (speaker.PlacedBy.Count > OblivionMobileConversations.MaximumChangers)
                {
                    text += string.Create(Invariant,
                        $", and {speaker.PlacedBy.Count - OblivionMobileConversations.MaximumChangers} more starts");
                }

                return text + " (depends on play)" + RecordSuffixes(speaker, false);
            case OblivionMobileSpeakerKind.Empty:
                if (speaker.SourceMnemonic is not null)
                {
                    return string.Create(Invariant,
                               $"slot {slot}: emptied by {Source(speaker)}, nothing fills it again on this walk ({Fault(speaker.Icon)})")
                           + RecordSuffixes(speaker, false);
                }

                return string.Create(Invariant, $"slot {slot}: nothing on this walk") + AtLevelStart(speaker)
                    + " fills it (" + Fault(speaker.Icon) + ")" + RecordSuffixes(speaker, false);
            case OblivionMobileSpeakerKind.Generated:
                return string.Create(Invariant,
                    $"slot {slot}: whatever the random level of GENLEVEL at {speaker.SourceOffset} placed there (unnamed), or nothing");
            default:
                return string.Create(Invariant, $"slot {slot}: the game faults: slot {slot} is past its 25 slots");
        }
    }

    /// <summary>" or at level start" for a slot taken from the level start, else nothing.</summary>
    public static string AtLevelStart(OblivionMobileSpeaker speaker)
    {
        return speaker.FromLevelStart ? " or at level start" : string.Empty;
    }

    /// <summary>
    ///     The listing note of every live SAY and SAYAT, by offset, and the dialog lines no start
    ///     reaches, one string per label.
    /// </summary>
    /// <param name="script">The parsed script.</param>
    /// <param name="text">A lang id to the text in force for the script.</param>
    /// <param name="speakers">Every (start, offset, reach, speaker) of the conversations.</param>
    /// <returns>The notes and the unreached lines.</returns>
    public static (Dictionary<int, string> Notes, List<string> Unreached) ListingNotes(OblivionMobileScript script,
        Func<int, string?> text, List<(byte Start, int Offset, int Reach, OblivionMobileSpeaker Speaker)> speakers)
    {
        var byOffset = speakers.GroupBy(static entry => entry.Offset)
            .ToDictionary(static group => group.Key, static group => group.OrderBy(static entry => entry.Start)
                .ThenBy(static entry => entry.Reach).ToList());
        var notes = new Dictionary<int, string>();
        var unreached = new List<string>();
        foreach (var chunk in script.Chunks)
        {
            var deadFrom = chunk.DeadByteCount > 0
                ? chunk.Offset + chunk.Length - chunk.DeadByteCount
                : int.MaxValue;
            var missed = new List<string>();
            foreach (var instruction in chunk.Instructions)
            {
                if (instruction.Offset >= deadFrom
                    || instruction.Opcode is not (OblivionMobileConversationWalk.Say or OblivionMobileConversationWalk.SayAt))
                {
                    continue;
                }

                if (byOffset.TryGetValue(instruction.Offset, out var entries))
                {
                    notes[instruction.Offset] = Note(entries);
                    continue;
                }

                missed.Add(string.Create(Invariant, $"{instruction.Mnemonic} at {instruction.Offset}"));
                if (instruction.Opcode == OblivionMobileConversationWalk.SayAt)
                {
                    notes[instruction.Offset] = "speaker: not known: no start of this script reaches this line";
                    continue;
                }

                var (_, said) = OblivionMobileConversationWalk.TextOf(instruction.Operands[0], text);
                var colon = OblivionMobileConversationWalk.ColonName(said);
                var core = colon is null
                    ? "none (SAY, and the text has no colon)"
                    : DisplayName(colon) + " (the text before its first colon)";
                notes[instruction.Offset] = "speaker: " + core + "; no start of this script reaches this line";
            }

            if (missed.Count == 0)
            {
                continue;
            }

            var named = string.Join(", ", missed.Take(OblivionMobileConversations.MaximumUnreachedLines));
            if (missed.Count > OblivionMobileConversations.MaximumUnreachedLines)
            {
                named += string.Create(Invariant,
                    $", and {missed.Count - OblivionMobileConversations.MaximumUnreachedLines} more");
            }

            unreached.Add(string.Create(Invariant, $"label {chunk.Label}: ") + named);
        }

        return (notes, unreached);
    }

    private static string DisplayName(string? name)
    {
        if (name is null)
        {
            return string.Empty;
        }

        return name.Length == 0 ? "\"\"" : OblivionMobileScriptListing.Escape(name);
    }

    private static string Fault(int? icon)
    {
        return icon is > 4
            ? string.Create(Invariant, $"with icon {icon} the game keeps the name and camera of before, Inferred")
            : "the game would fault here, Inferred";
    }

    private static string Source(OblivionMobileSpeaker speaker)
    {
        return string.Create(Invariant, $"{speaker.SourceMnemonic} at {speaker.SourceOffset}");
    }

    /// <summary>The changing starts a note names: for a placed speaker, those that do not place it.</summary>
    private static List<OblivionMobileStartReference> Changers(OblivionMobileSpeaker speaker)
    {
        if (speaker.Kind != OblivionMobileSpeakerKind.PlacedElsewhere)
        {
            return [.. speaker.ChangedBy];
        }

        var placers = speaker.PlacedBy.Select(static placement => placement.StartLabel).ToHashSet();
        return [.. speaker.ChangedBy.Where(changer => !placers.Contains(changer.Label))];
    }

    private static string RecordSuffixes(OblivionMobileSpeaker speaker, bool replaced)
    {
        var slot = speaker.Slot ?? 0;
        var maximum = OblivionMobileConversations.MaximumChangers;
        var text = new StringBuilder();
        var changers = Changers(speaker);
        foreach (var changer in changers.Take(maximum))
        {
            text.Append(string.Create(Invariant,
                $"; start label {changer.Label} ({changer.Short}) also changes slot {slot} (depends on play)"));
        }

        if (changers.Count > maximum)
        {
            text.Append(string.Create(Invariant,
                $"; and {changers.Count - maximum} more starts also change slot {slot} (depends on play)"));
        }

        if (speaker.ChangedAfterState0 is { } after)
        {
            text.Append(string.Create(Invariant,
                $"; the level start changes slot {slot} after STATE0 at {after} (depends on play)"));
        }

        if (speaker.SeedStoppedAt is { } stopped)
        {
            text.Append(string.Create(Invariant, $"; the level start's walk stopped at {stopped}"));
        }

        if (replaced)
        {
            foreach (var placement in speaker.PlacedBy.Take(maximum))
            {
                text.Append("; or ").Append(PlacementName(placement)).Append(string.Create(Invariant,
                    $" (placed by start label {placement.StartLabel}; depends on play)"));
            }

            if (speaker.PlacedBy.Count > maximum)
            {
                text.Append(string.Create(Invariant,
                    $"; and {speaker.PlacedBy.Count - maximum} more starts place an actor there (depends on play)"));
            }
        }

        if (speaker.ReplacedName is { } name)
        {
            text.Append("; 2007-9-10 shows ").Append(name).Append(" in place of Akatosh (Inferred)");
        }

        return text.ToString();
    }

    /// <summary>The core of a listing note for one reach of a line (the short form).</summary>
    private static string ListingCore(OblivionMobileSpeaker speaker)
    {
        var slot = speaker.Slot ?? 0;
        switch (speaker.Kind)
        {
            case OblivionMobileSpeakerKind.FromText:
                return speaker.Name is null
                    ? "none (SAY, and the text has no colon)"
                    : DisplayName(speaker.Name) + " (the text before its first colon)";
            case OblivionMobileSpeakerKind.Named:
                var named = DisplayName(speaker.Name) + " (" + Source(speaker);
                if (speaker.FromLevelStart)
                {
                    named += ", as placed at level start";
                }

                return named + ListingSuffixes(speaker, true) + ")";
            case OblivionMobileSpeakerKind.Player:
                return speaker.Name is null
                    ? "the player (no new-game SPAWN names it in this install)"
                    : DisplayName(speaker.Name) + " (the player)";
            case OblivionMobileSpeakerKind.Unnamed:
                var unnamed = (speaker.Name is null ? "none" : DisplayName(speaker.Name))
                              + string.Create(Invariant, $" (slot {slot} holds an unnamed actor");
                if (speaker.FromLevelStart)
                {
                    unnamed += " placed at level start";
                }

                unnamed += speaker.ColonName ? "; the text before its first colon" : "; the text has no colon";
                return unnamed + ListingSuffixes(speaker, true) + ")";
            case OblivionMobileSpeakerKind.PlacedElsewhere:
                var labels = speaker.PlacedBy.Select(static placement => placement.StartLabel).Distinct().ToList();
                var placedBy = labels.Count == 1
                    ? string.Create(Invariant, $"placed by start label {labels[0]}")
                    : "placed by start labels " + LabelList(labels);
                return (speaker.Name ?? string.Empty) + " (" + placedBy + "; depends on play"
                       + ListingSuffixes(speaker, false) + ")";
            case OblivionMobileSpeakerKind.Empty:
                if (speaker.SourceMnemonic is not null)
                {
                    return string.Create(Invariant,
                               $"none known: {Source(speaker)} emptied slot {slot} ({Fault(speaker.Icon)}")
                           + ListingSuffixes(speaker, false) + ")";
                }

                return "none known: nothing on its walk" + AtLevelStart(speaker)
                       + string.Create(Invariant, $" fills slot {slot} ({Fault(speaker.Icon)}")
                       + ListingSuffixes(speaker, false) + ")";
            case OblivionMobileSpeakerKind.Generated:
                return string.Create(Invariant,
                    $"not known: slot {slot} holds whatever the random level of GENLEVEL at {speaker.SourceOffset} placed (unnamed), or nothing");
            default:
                return string.Create(Invariant, $"none: the game faults: slot {slot} is past its 25 slots");
        }
    }

    private static string ListingSuffixes(OblivionMobileSpeaker speaker, bool replaced)
    {
        var slot = speaker.Slot ?? 0;
        var maximum = OblivionMobileConversations.MaximumChangers;
        var text = new StringBuilder();
        var changers = Changers(speaker).Select(static changer => changer.Label).ToList();
        if (changers.Count == 1)
        {
            text.Append(string.Create(Invariant,
                $"; start label {changers[0]} also changes slot {slot}: depends on play"));
        }
        else if (changers.Count > 1)
        {
            text.Append("; start labels ").Append(LabelList(changers))
                .Append(string.Create(Invariant, $" also change slot {slot}: depends on play"));
        }

        if (speaker.ChangedAfterState0 is { } after)
        {
            text.Append(string.Create(Invariant,
                $"; the level start changes slot {slot} after STATE0 at {after}: depends on play"));
        }

        if (speaker.SeedStoppedAt is { } stopped)
        {
            text.Append(string.Create(Invariant, $"; the level start's walk stopped at {stopped}"));
        }

        if (replaced)
        {
            foreach (var placement in speaker.PlacedBy.Take(maximum))
            {
                text.Append("; or ").Append(PlacementName(placement)).Append(string.Create(Invariant,
                    $" (placed by start label {placement.StartLabel}): depends on play"));
            }

            if (speaker.PlacedBy.Count > maximum)
            {
                text.Append(string.Create(Invariant,
                    $"; and {speaker.PlacedBy.Count - maximum} more starts place an actor there: depends on play"));
            }
        }

        if (speaker.ReplacedName is { } name)
        {
            text.Append("; 2007-9-10 shows ").Append(name).Append(" in its place, Inferred");
        }

        return text.ToString();
    }

    /// <summary>Labels joined by ", ", at most <see cref="OblivionMobileConversations.MaximumChangers" />, then ", and N more".</summary>
    private static string LabelList(List<byte> labels)
    {
        var maximum = OblivionMobileConversations.MaximumChangers;
        var text = string.Join(", ", labels.Take(maximum).Select(static label => label.ToString(Invariant)));
        if (labels.Count > maximum)
        {
            text += string.Create(Invariant, $", and {labels.Count - maximum} more");
        }

        return text;
    }

    /// <summary>One listing note: one core, or one entry per start (per reach where a start's cores differ).</summary>
    private static string Note(List<(byte Start, int Offset, int Reach, OblivionMobileSpeaker Speaker)> entries)
    {
        var cores = entries.Select(static entry => (entry.Start, entry.Reach, Core: ListingCore(entry.Speaker)))
            .ToList();
        if (cores.Select(static entry => entry.Core).Distinct(StringComparer.Ordinal).Count() == 1)
        {
            return "speaker: " + cores[0].Core;
        }

        var parts = new List<string>();
        foreach (var group in cores.GroupBy(static entry => entry.Start))
        {
            var mine = group.ToList();
            if (mine.Select(static entry => entry.Core).Distinct(StringComparer.Ordinal).Count() == 1)
            {
                parts.Add(string.Create(Invariant, $"start label {group.Key}: ") + mine[0].Core);
                continue;
            }

            foreach (var entry in mine)
            {
                parts.Add(string.Create(Invariant, $"start label {entry.Start}, reach {entry.Reach}: ") + entry.Core);
            }
        }

        var maximum = OblivionMobileConversations.MaximumSpeakerEntries;
        var text = "speaker by start: " + string.Join("; ", parts.Take(maximum));
        if (parts.Count > maximum)
        {
            text += string.Create(Invariant, $"; and {parts.Count - maximum} more");
        }

        return text;
    }
}
