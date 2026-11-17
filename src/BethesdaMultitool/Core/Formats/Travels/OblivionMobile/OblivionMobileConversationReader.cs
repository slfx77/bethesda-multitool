using System.Globalization;
using System.Text;

namespace BethesdaMultitool.Core.Formats.Travels.OblivionMobile;

/// <summary>
///     The rules of docs/formats/reference/travels-mobile.md, "Oblivion mobile: conversations", over one script: the
///     level start's walk, every start an executed operand names (each walked once, from the level
///     start's end state), the speakers finished with what other starts change, the conversations, the listing notes
///     and the defects.
/// </summary>
internal sealed class OblivionMobileConversationReader
{
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    private readonly OblivionMobileConversationArmings _armings = new();
    private readonly OblivionMobileListingContext _context;
    private readonly List<string> _labelOneDefects = [];
    private readonly Queue<byte> _queue = new();
    private readonly HashSet<byte> _queued = [];
    private readonly OblivionMobileScript _script;
    private readonly List<string> _scriptDefects = [];
    private readonly HashSet<string> _seenDefects = new(StringComparer.Ordinal);
    private readonly SortedDictionary<byte, OblivionMobileConversationWalk> _walks = new();
    private OblivionMobileConversationWalk? _level;

    public OblivionMobileConversationReader(OblivionMobileScript script, OblivionMobileListingContext context)
    {
        _script = script;
        _context = context;
    }

    private bool NoState0 => _level is { FirstState0: null };

    public OblivionMobileScriptConversations Run()
    {
        var seed = OblivionMobileConversationWalk.EmptyTable();
        if (_script.FindChunk(1) is { } first)
        {
            _armings.AddLevelStart();
            _level = OblivionMobileConversationWalk.Run(_script, first, seed, true, _context.Text,
                _context.Interpreter, _context.PlayerName);
            _walks[1] = _level;
            seed = [.. _level.Slots.Select(static state => state with { FromSeed = true })];
            Register(_level);
        }

        // Bound: each label 2 to 255 enters the queue at most once.
        while (_queue.Count > 0)
        {
            var label = _queue.Dequeue();
            var walk = OblivionMobileConversationWalk.Run(_script, _script.FindChunk(label)!, seed, false,
                _context.Text, _context.Interpreter, _context.PlayerName);
            _walks[label] = walk;
            Register(walk);
        }

        _armings.ClassifyAll(_walks, AddScriptDefect);
        var placements = Placements();
        var changers = ChangersBySlot();
        var conversations = new List<OblivionMobileConversation>();
        var speakers = new List<(byte Start, int Offset, int Reach, OblivionMobileSpeaker Speaker)>();
        foreach (var (label, walk) in _walks)
        {
            var conversation = Finish(label, walk, placements, changers);
            if (conversation.DialogLineCount == 0)
            {
                foreach (var defect in conversation.Defects)
                {
                    AddScriptDefect(string.Create(Invariant, $"start label {label} ({_armings.Short(label)}): ")
                                    + defect);
                }

                continue;
            }

            conversations.Add(conversation);
            foreach (var line in conversation.Lines)
            {
                if (line.Speaker is { } speaker)
                {
                    speakers.Add((label, line.Offset, line.Reach, speaker));
                }
            }
        }

        var (notes, unreached) = OblivionMobileSpeakerText.ListingNotes(_script, _context.Text, speakers);
        var maximum = OblivionMobileConversations.MaximumScriptDefects;
        var defects = _scriptDefects.Take(maximum).ToList();
        if (_scriptDefects.Count > maximum)
        {
            defects.Add(string.Create(Invariant, $"and {_scriptDefects.Count - maximum} more defects"));
        }

        return new OblivionMobileScriptConversations(conversations, notes, unreached, defects);
    }

    private void AddScriptDefect(string text)
    {
        if (_seenDefects.Add(text))
        {
            _scriptDefects.Add(text);
        }
    }

    /// <summary>The armings one walk executed, checked by the ranges, the undo test and the label 1 rule.</summary>
    private void Register(OblivionMobileConversationWalk walk)
    {
        foreach (var arming in walk.Armings)
        {
            if (!OblivionMobileConversationArmings.IsStart(arming, AddScriptDefect))
            {
                continue;
            }

            var target = (byte)arming.Value;
            var site = string.Create(Invariant, $"{arming.Mnemonic} at {arming.Offset} (label {arming.Label})");
            if (arming.Span is { Count: 0 })
            {
                AddScriptDefect(site + string.Create(Invariant,
                    $" arms label {target} over no cell: its span runs backwards (Inferred: the spans are inclusive ranges, first o1..o3 and second o2..o4); no start"));
                continue;
            }

            if (_armings.UndoneAt(walk, arming) is { } undone)
            {
                AddScriptDefect(site + string.Create(Invariant,
                    $" arms label {target}, and the same walk undoes it at {undone}: no start"));
                continue;
            }

            if (_script.FindChunk(target) is null)
            {
                AddScriptDefect(string.Create(Invariant, $"label {target} named by ") + site + " is not in the script");
                continue;
            }

            var shortWords = _armings.Add(target, arming, walk.Start);
            if (target == 1)
            {
                var defect = "label 1 also runs as " + shortWords + string.Create(Invariant,
                    $" ({arming.Mnemonic} at {arming.Offset}); its lines are listed as the level start sees them, an event run sees the slots as label 1 left them");
                if (!_labelOneDefects.Contains(defect, StringComparer.Ordinal))
                {
                    _labelOneDefects.Add(defect);
                }

                continue;
            }

            if (!_walks.ContainsKey(target) && _queued.Add(target))
            {
                _queue.Enqueue(target);
            }
        }
    }

    /// <summary>Per slot 1 to 24, the SPAWNs on every walk but the level start's, one per (start, name).</summary>
    private Dictionary<int, List<OblivionMobilePlacement>> Placements()
    {
        var bySlot = new Dictionary<int, List<OblivionMobilePlacement>>();
        var seen = new HashSet<(int Slot, byte Start, string? Name)>();
        foreach (var (label, walk) in _walks)
        {
            if (label == 1)
            {
                continue;
            }

            foreach (var change in walk.Changes.Where(static change => change.IsSpawn))
            {
                if (!bySlot.TryGetValue(change.Slot, out var list))
                {
                    list = [];
                    bySlot[change.Slot] = list;
                }

                if (seen.Add((change.Slot, label, change.Name)))
                {
                    list.Add(new OblivionMobilePlacement(label, _armings.Short(label), change.Name, change.Offset));
                }
            }
        }

        return bySlot;
    }

    /// <summary>Per slot 1 to 24, the starts but the level start whose walks change it, ascending.</summary>
    private Dictionary<int, List<OblivionMobileStartReference>> ChangersBySlot()
    {
        var bySlot = new Dictionary<int, List<OblivionMobileStartReference>>();
        foreach (var (label, walk) in _walks)
        {
            if (label == 1)
            {
                continue;
            }

            foreach (var slot in walk.Changes.Select(static change => change.Slot).Distinct())
            {
                if (!bySlot.TryGetValue(slot, out var list))
                {
                    list = [];
                    bySlot[slot] = list;
                }

                list.Add(new OblivionMobileStartReference(label, _armings.Short(label)));
            }
        }

        return bySlot;
    }

    /// <summary>One walk's conversation, its speakers finished.</summary>
    private OblivionMobileConversation Finish(byte label, OblivionMobileConversationWalk walk,
        Dictionary<int, List<OblivionMobilePlacement>> placements,
        Dictionary<int, List<OblivionMobileStartReference>> changers)
    {
        var speakers = new OblivionMobileSpeaker?[walk.Lines.Count];
        var lines = new List<OblivionMobileConversationLine>(walk.Lines.Count + 1);
        for (var i = 0; i < walk.Lines.Count; i++)
        {
            var raw = walk.Lines[i];
            speakers[i] = SpeakerOf(walk, raw, placements, changers);
            lines.Add(new OblivionMobileConversationLine(raw.Channel, raw.Label, raw.Offset, raw.Mnemonic,
                raw.LangId, raw.Text, speakers[i], raw.Detail, raw.ChinaNote, raw.NotDrawn, raw.Reach));
        }

        var otherStarts = _walks.Keys.Any(other => other != label && other != 1);
        if (label == 1 && otherStarts && walk.FirstState0 is { } state0
            && lines.Skip(walk.State0LineIndex).Any(static line => line.Channel == OblivionMobileTextChannel.Dialog))
        {
            lines.Insert(walk.State0LineIndex, new OblivionMobileConversationLine(OblivionMobileTextChannel.Marker,
                walk.FirstState0Label, state0, "STATE0", null, null, null, null, null, null, 1));
        }

        var defects = new List<string>();
        foreach (var entry in walk.Defects)
        {
            if (DefectText(walk, entry, speakers, placements) is { } text)
            {
                defects.Add(text);
            }
        }

        if (label == 1)
        {
            defects.AddRange(_labelOneDefects);
        }

        var maximum = OblivionMobileConversations.MaximumDefects;
        var kept = defects.Take(maximum).ToList();
        if (defects.Count > maximum)
        {
            kept.Add(string.Create(Invariant, $"and {defects.Count - maximum} more defects"));
        }

        var starts = _armings.StartsOf(label, NoState0);
        var (repeat, words) = _armings.RepeatOf(label, walk, NoState0);
        return new OblivionMobileConversation(_script.Name, label, starts, lines, [.. walk.Labels], walk.EndText,
            BetweenLines(label, walk), repeat, words, kept);
    }

    private string BetweenLines(byte label, OblivionMobileConversationWalk walk)
    {
        if (label != 1)
        {
            return _walks.Keys.Any(other => other != label && other != 1)
                ? "another start of this script can run whole between two of these lines (depends on play)"
                : "nothing: this script sets no other event start";
        }

        if (!_walks.Keys.Any(static other => other != 1))
        {
            return "nothing: this script sets no other start";
        }

        if (walk.FirstState0 is not { } state0)
        {
            return "nothing: no STATE0 runs on this walk, and the other starts run only in state 0 (Inferred)";
        }

        return string.Create(Invariant,
            $"before STATE0 at {state0} (label {walk.FirstState0Label}) nothing; after it, another start of this script can run whole between two lines (depends on play)");
    }

    /// <summary>R8, R8b, R9, R11, R12 and R16 for one dialog line; null for a prompt or a page.</summary>
    private OblivionMobileSpeaker? SpeakerOf(OblivionMobileConversationWalk walk, OblivionMobileWalkLine line,
        Dictionary<int, List<OblivionMobilePlacement>> placements,
        Dictionary<int, List<OblivionMobileStartReference>> changers)
    {
        if (line.Channel != OblivionMobileTextChannel.Dialog)
        {
            return null;
        }

        if (line.Slot is not { } slot)
        {
            var colon = OblivionMobileConversationWalk.ColonName(line.Text);
            return new OblivionMobileSpeaker(OblivionMobileSpeakerKind.FromText, colon, null, null, null, null, false,
                null, [], null, [], colon is not null, null);
        }

        var slotByte = (byte)slot;
        if (line.State is not { } state)
        {
            return new OblivionMobileSpeaker(OblivionMobileSpeakerKind.PastSlots, null, slotByte, line.Icon, null,
                null, false, null, [], null, [], false, null);
        }

        var seeded = state.FromSeed;
        List<OblivionMobileStartReference> changedBy = seeded && changers.TryGetValue(slot, out var allChangers)
            ? [.. allChangers.Where(changer => changer.Label != walk.Start)]
            : [];
        List<OblivionMobilePlacement> placedBy = seeded && placements.TryGetValue(slot, out var allPlacements)
            ? [.. allPlacements.Where(placement => placement.StartLabel != walk.Start)]
            : [];
        int? after = seeded && _level is { FirstState0: { } state0 }
                            && _level.Changes.Exists(change => change.Slot == slot && change.AfterState0)
            ? state0
            : null;
        int? stopped = seeded && _level is { End: OblivionMobileStartEnd.Stopped } ? _level.StopOffset : null;
        switch (state.Kind)
        {
            case OblivionMobileWalkOccupancy.Player:
                return new OblivionMobileSpeaker(OblivionMobileSpeakerKind.Player, walk.PlayerName, slotByte,
                    line.Icon, state.Mnemonic, state.Offset, seeded, null, [], null, [], false, null);
            case OblivionMobileWalkOccupancy.Named:
                var replaced = walk.Interpreter == OblivionMobileInterpreter.China20070910
                               && string.Equals(state.Name, OblivionMobileConversations.AkatoshName,
                                   StringComparison.Ordinal)
                    ? OblivionMobileConversations.AkatoshReplacement
                    : null;
                return new OblivionMobileSpeaker(OblivionMobileSpeakerKind.Named, state.Name, slotByte, line.Icon,
                    state.Mnemonic, state.Offset, seeded, stopped, changedBy, after, placedBy, false, replaced);
            case OblivionMobileWalkOccupancy.Unnamed:
                var colon = OblivionMobileConversationWalk.ColonName(line.Text);
                return new OblivionMobileSpeaker(OblivionMobileSpeakerKind.Unnamed, colon, slotByte, line.Icon,
                    state.Mnemonic, state.Offset, seeded, stopped, changedBy, after, placedBy, colon is not null,
                    null);
            case OblivionMobileWalkOccupancy.Generated:
                return new OblivionMobileSpeaker(OblivionMobileSpeakerKind.Generated, null, slotByte, line.Icon,
                    state.Mnemonic, state.Offset, seeded, stopped, changedBy, after, placedBy, false, null);
            default:
                if (seeded && placedBy.Count > 0)
                {
                    var maximum = OblivionMobileConversations.MaximumChangers;
                    var names = placedBy.Select(OblivionMobileSpeakerText.PlacementName)
                        .Distinct(StringComparer.Ordinal).ToList();
                    var shown = string.Join(" or ", names.Take(maximum));
                    if (names.Count > maximum)
                    {
                        shown += string.Create(Invariant, $" or {names.Count - maximum} more");
                    }

                    return new OblivionMobileSpeaker(OblivionMobileSpeakerKind.PlacedElsewhere, shown, slotByte,
                        line.Icon, state.Mnemonic, state.Offset, true, stopped, changedBy, after, placedBy, false,
                        null);
                }

                return new OblivionMobileSpeaker(OblivionMobileSpeakerKind.Empty, null, slotByte, line.Icon,
                    state.Mnemonic, state.Offset, seeded, stopped, changedBy, after, [], false, null);
        }
    }

    /// <summary>The text of one defect entry; null for a dialog line that is not a defect.</summary>
    private string? DefectText(OblivionMobileConversationWalk walk, OblivionMobileWalkDefect entry,
        OblivionMobileSpeaker?[] speakers, Dictionary<int, List<OblivionMobilePlacement>> placements)
    {
        if (entry.Text is { } text)
        {
            return text;
        }

        if (entry.Death is { } death)
        {
            var slot = death.Slot ?? 0;
            var site = string.Create(Invariant, $"ONDEATH at {death.Offset} (label {death.Label}) on slot {slot}");
            if (slot >= OblivionMobileConversations.SlotCount)
            {
                return site + ", past the 25 slots: the game faults there";
            }

            var maximum = OblivionMobileConversations.MaximumChangers;
            var defect = new StringBuilder(site)
                .Append(", which holds no actor as this walk fills the slots: the game faults there");
            List<byte> fillers = placements.TryGetValue(slot, out var all)
                ? [.. all.Where(placement => placement.StartLabel != walk.Start)
                    .Select(static placement => placement.StartLabel).Distinct()]
                : [];
            foreach (var filler in fillers.Take(maximum))
            {
                defect.Append(string.Create(Invariant, $"; start label {filler} (")).Append(_armings.Short(filler))
                    .Append(") fills it (depends on play)");
            }

            if (fillers.Count > maximum)
            {
                defect.Append(string.Create(Invariant,
                    $"; and {fillers.Count - maximum} more starts fill it (depends on play)"));
            }

            return defect.ToString();
        }

        var line = walk.Lines[entry.LineIndex];
        if (speakers[entry.LineIndex] is not { } speaker)
        {
            return null;
        }

        var at = string.Create(Invariant, $"SAYAT at {line.Offset} (label {line.Label}) on slot {speaker.Slot}");
        switch (speaker.Kind)
        {
            case OblivionMobileSpeakerKind.PastSlots:
                return at + string.Create(Invariant, $": the game faults: slot {speaker.Slot} is past its 25 slots");
            case OblivionMobileSpeakerKind.Empty when speaker.SourceMnemonic is null:
                var placedElsewhere = placements.TryGetValue(speaker.Slot ?? 0, out var others)
                                      && others.Exists(placement => placement.StartLabel != walk.Start);
                return at + ", which nothing on this walk" + OblivionMobileSpeakerText.AtLevelStart(speaker) + " fills"
                       + (placedElsewhere
                           ? "; another start places an actor there (depends on play)"
                           : ", and no other start fills");
            case OblivionMobileSpeakerKind.Empty:
                return at + string.Create(Invariant,
                    $", which {speaker.SourceMnemonic} at {speaker.SourceOffset} emptied and nothing on this walk fills again");
            default:
                return null;
        }
    }
}
