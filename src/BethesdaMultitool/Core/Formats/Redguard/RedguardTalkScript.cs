using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using BethesdaMultitool.Core.Formats.Classic;

namespace BethesdaMultitool.Core.Formats.Redguard;

/// <summary>
/// Reads object-relative menu and selection blocks. A caption is admitted only when the following menuProc and
/// menuSelection dispatch the same set of answer values. Dialogue playback stops at the first unresolved statement.
/// </summary>
internal static class RedguardTalkScript
{
    private static ReadOnlySpan<byte> MenuNew => [0x02, 35, 0, 0];
    private static ReadOnlySpan<byte> MenuProcess => [0, 36, 0, 0, 0x0a];
    private static ReadOnlySpan<byte> MenuSelection => [0x02, 38, 0, 0, 0];
    private static ReadOnlySpan<byte> AddItem => [0x02, 37, 0, 3, 7];
    private sealed record Offer(int Answer, string? Condition, RedguardRtxEntry Entry);
    private sealed record Menu(int Offset, List<Offer> Offers, Dictionary<int, int> Targets);

    // SOUP386.DEF numbers declarations starting at one. Only the symbolic slots traversed by this reader matter.
    private static readonly (int Id, string Name, int Count)[] Slots =
    [
        (20, "showObjRot", 8), (21, "showObj", 3), (22, "showObjLoc", 3), (23, "showObjPan", 4),
        (24, "showObjPanLoc", 4), (25, "lookObj", 1), (26, "showPlayer", 0), (27, "showPlayerPan", 1),
        (28, "lookCyrus", 1), (29, "showCyrus", 3), (30, "showCyrusLoc", 3), (31, "showCyrusPan", 4),
        (32, "showCyrusPanLoc", 4), (34, "lockoutPlayer", 1), (35, "menuNew", 0), (36, "menuProc", 0),
        (37, "menuAddItem", 3), (38, "menuSelection", 0), (39, "RTX", 1), (40, "rtxAnim", 4),
        (41, "RTXpAnim", 4), (42, "RTXp", 1), (60, "Wait", 1), (83, "SetAttribute", 2), (303, "HaveItem", 1)
    ];

    internal static bool SupportsFunctions(IEnumerable<string> definitions)
    {
        ArgumentNullException.ThrowIfNull(definitions);
        bool section = false;
        int id = 0;
        int slot = 0;
        foreach (var raw in definitions)
        {
            var text = raw.Split(';', 2)[0].Trim();
            if (text.StartsWith('['))
            {
                if (section) break;
                section = text.Equals("[functions]", StringComparison.OrdinalIgnoreCase);
                continue;
            }
            if (!section || text.Length == 0) continue;
            var fields = text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (fields.Length != 4 || !fields[2].Equals("parms", StringComparison.OrdinalIgnoreCase)) return false;
            if (++id != Slots[slot].Id) continue;
            var expected = Slots[slot];
            var kind = id is 34 or 35 or 37 or 38 or 83 or 303 ? "function" : "task";
            if (!fields[0].Equals(kind, StringComparison.OrdinalIgnoreCase) ||
                !fields[1].Equals(expected.Name, StringComparison.OrdinalIgnoreCase) ||
                !int.TryParse(fields[3], CultureInfo.InvariantCulture, out var count) || count != expected.Count)
                return false;
            if (++slot == Slots.Length) return true;
        }
        return false;
    }

    internal static List<string> ReadFlagNames(IEnumerable<string> definitions)
    {
        List<string> names = [];
        bool inFlags = false;
        foreach (var raw in definitions)
        {
            var text = raw.Split(';', 2)[0].Trim();
            if (text.StartsWith('['))
            {
                if (inFlags) break;
                inFlags = text.Equals("[flags]", StringComparison.OrdinalIgnoreCase);
                continue;
            }
            if (!inFlags || text.Length == 0) continue;
            var fields = text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (fields.Length < 3 ||
                fields[0].ToLowerInvariant() is not ("bool" or "number" or "counter" or "flipflop"))
                break;
            names.Add(fields[1]);
        }
        return names;
    }

    internal static List<RedguardTalkMenu> Read(string map, string actor, ReadOnlySpan<byte> script,
        Func<string, RedguardRtxEntry?> find, IReadOnlyList<string> flags, IReadOnlyDictionary<int, string>? itemNames,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(find);
        ArgumentNullException.ThrowIfNull(flags);
        cancellationToken.ThrowIfCancellationRequested();
        var menus = new Dictionary<int, Menu>();
        int cursor = 0;
        while (cursor < script.Length)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var delta = script[cursor..].IndexOf(MenuNew);
            if (delta < 0) break;
            int start = cursor + delta;
            int pos = start + MenuNew.Length;
            var menu = ReadMenu(script, start, ref pos, find, flags, itemNames, cancellationToken);
            if (menu is not null) menus.Add(start, menu);
            cursor = start + MenuNew.Length;
        }

        var result = new List<RedguardTalkMenu>(menus.Count);
        foreach (var menu in menus.Values)
        {
            var choices = new List<RedguardTalkChoice>(menu.Offers.Count);
            foreach (var offer in menu.Offers)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var lines = new List<RedguardTalkLine>();
                var (next, complete) = ReadReply(script, menu.Targets[offer.Answer], menus, find, flags, lines,
                    cancellationToken);
                var entry = offer.Entry;
                choices.Add(new RedguardTalkChoice(offer.Answer, entry.Tag, entry.Text,
                    RedguardTextRecordSource.TextFormId(entry.Tag), offer.Condition, lines)
                    { NextMenuOffset = next, ReplyComplete = complete });
            }
            result.Add(new RedguardTalkMenu(map, actor, menu.Offset, choices));
        }
        return result;
    }

    private static Menu? ReadMenu(ReadOnlySpan<byte> bytes, int start, ref int pos,
        Func<string, RedguardRtxEntry?> find, IReadOnlyList<string> flags, IReadOnlyDictionary<int, string>? itemNames,
        CancellationToken token)
    {
        List<Offer> offers = [];
        HashSet<int> answers = [];
        while (pos < bytes.Length && !bytes[pos..].StartsWith(MenuProcess))
        {
            token.ThrowIfCancellationRequested();
            int skip = -1;
            string? condition = null;
            if (bytes[pos] == 3 && !TryGuard(bytes, ref pos, flags, out skip, out condition, itemNames)) return null;
            if (bytes.Length - pos < 19 || !bytes[pos..].StartsWith(AddItem) || bytes[pos + 9] != 0x0a ||
                bytes[pos + 11] != 0 || bytes[pos + 12] != 0 || bytes[pos + 13] != 0 || bytes[pos + 14] != 7)
                return null;
            var entry = find(Encoding.ASCII.GetString(bytes.Slice(pos + 5, 4)));
            int answer = Int(bytes, pos + 15);
            pos += 19;
            if (entry is null || !answers.Add(answer) || (skip != -1 && pos != skip)) return null;
            offers.Add(new Offer(answer, condition, entry));
        }
        if (offers.Count == 0 || bytes.Length - pos < 11 || !bytes[pos..].StartsWith(MenuProcess) ||
            !bytes[(pos + 6)..].StartsWith(MenuSelection)) return null;
        int local = bytes[pos + 5];
        pos += 11;
        var targets = new Dictionary<int, int>();
        // Each arm compares the result local to its literal, sets the selected flag and jumps to a script address.
        while (bytes.Length - pos >= 28 && bytes[pos] == 3 && bytes[pos + 1] == 0x0a && bytes[pos + 2] == local &&
               bytes[pos + 3] == 0 && bytes[pos + 4] == 0 && bytes[pos + 5] == 7 && bytes[pos + 10] == 0 &&
               Int(bytes, pos + 11) == pos + 28 && bytes[pos + 15] == 0x0a && bytes[pos + 17] == 7 &&
               Int(bytes, pos + 18) == 1 && bytes[pos + 22] == 0 && bytes[pos + 23] == 4)
        {
            int answer = Int(bytes, pos + 6);
            int target = Int(bytes, pos + 24);
            if ((uint)target >= (uint)bytes.Length || !answers.Contains(answer) || !targets.TryAdd(answer, target))
                return null;
            pos += 28;
        }
        return targets.Count == offers.Count ? new Menu(start, offers, targets) : null;
    }

    private static bool TryGuard(ReadOnlySpan<byte> bytes, ref int pos, IReadOnlyList<string> flags,
        out int skip, out string? condition, IReadOnlyDictionary<int, string>? itemNames = null)
    {
        skip = -1;
        condition = null;
        pos++;
        var parts = new List<string>();
        while (bytes.Length - pos >= 10)
        {
            string name;
            if (bytes[pos..].StartsWith((ReadOnlySpan<byte>)[2, 0x2f, 1, 1, 7]))
            {
                int item = Int(bytes, pos + 5);
                name = itemNames is not null && itemNames.TryGetValue(item, out var title)
                    ? string.Create(CultureInfo.InvariantCulture, $"HaveItem({item}, {title})")
                    : string.Create(CultureInfo.InvariantCulture, $"HaveItem({item})");
                pos += 9;
            }
            else
            {
                bool global = bytes[pos] == 6;
                if (!global && bytes[pos] != 0x0a) return false;
                int index = global ? BinaryPrimitives.ReadUInt16LittleEndian(bytes[(pos + 1)..]) : bytes[pos + 1];
                pos += global ? 3 : 2;
                if (bytes[pos++] != 0) return false;
                name = global && index < flags.Count ? flags[index]
                    : string.Create(CultureInfo.InvariantCulture, $"{(global ? "global" : "local")}[{index}]");
            }
            if (bytes.Length - pos < 7 || bytes[pos] != 0 || bytes[pos + 1] != 7) return false;
            int value = Int(bytes, pos + 2);
            parts.Add(string.Create(CultureInfo.InvariantCulture, $"{name} == {value}"));
            var join = bytes[pos + 6];
            pos += 7;
            if (join == 1) continue;
            if (join != 0 || bytes.Length - pos < 4) return false;
            skip = Int(bytes, pos);
            pos += 4;
            if (skip < pos || skip > bytes.Length) return false;
            condition = string.Join(" && ", parts);
            return true;
        }
        return false;
    }

    private static (int? Next, bool Complete) ReadReply(ReadOnlySpan<byte> bytes, int pos, Dictionary<int, Menu> menus,
        Func<string, RedguardRtxEntry?> find, IReadOnlyList<string> flags, List<RedguardTalkLine> lines,
        CancellationToken token)
    {
        var visited = new HashSet<int>();
        while ((uint)pos < (uint)bytes.Length && visited.Add(pos))
        {
            token.ThrowIfCancellationRequested();
            if (menus.ContainsKey(pos)) return (pos, true);
            var tail = bytes[pos..];
            if (EndsTalk(tail, bytes.Length, flags)) return (null, true);
            if (tail[0] == 4 && tail.Length >= 5)
            {
                pos = Int(tail, 1);
                continue;
            }
            // Only constant writes can be followed here without evaluating a live expression.
            int width = tail[0] switch { 0x0a => 2, 6 => 3, _ => 0 };
            if (width != 0 && tail.Length >= width + 6 && tail[width] == 7 && tail[width + 5] == 0)
            {
                pos += width + 6;
                continue;
            }
            if (tail.Length < 4) break;
            int id = BinaryPrimitives.ReadUInt16LittleEndian(tail[1..]);
            int count = tail[3];
            // Opcode 02 calls the native function synchronously. SetAttribute changes the receiver's
            // attributes and falls through to the next instruction. The DEF gate checks its name and arity.
            bool known = tail[0] switch
            {
                0 => id is (>= 20 and <= 32) or (>= 39 and <= 42) or 60,
                2 => id == 83,
                _ => false
            };
            if (!known) break;
            int expected = id switch
            {
                20 => 8, 21 or 22 or 29 or 30 => 3, 23 or 24 or 31 or 32 or 40 or 41 => 4, 26 => 0, 83 => 2, _ => 1
            };
            int length = 4 + 5 * count;
            if (count != expected || tail.Length < length) break;
            bool literals = true;
            for (int a = 4; a < length; a += 5) literals &= tail[a] == 7;
            if (!literals) break;

            if (id is >= 39 and <= 42)
            {
                var entry = find(Encoding.ASCII.GetString(tail.Slice(5, 4)));
                if (entry is null) break;
                lines.Add(new RedguardTalkLine(entry.Tag, entry.Text, RedguardTextRecordSource.TextFormId(entry.Tag),
                    entry.IsVoiced, id is 41 or 42, pos));
            }
            pos += length;
        }
        return (null, false);
    }

    // Exit after PLAYER.SetAttribute(44,0), an optional showPlayer(), lockoutPlayer(0), both latch resets,
    // and the yield to the object's loop. A qualified SetAttribute alone cannot establish an ending.
    private static bool EndsTalk(ReadOnlySpan<byte> tail, int scriptLength, IReadOnlyList<string> flags)
    {
        ReadOnlySpan<byte> playerAttribute = [0x1a, 1, 0, 2, 83, 0, 2, 7, 44, 0, 0, 0, 7, 0, 0, 0, 0];
        if (!tail.StartsWith(playerAttribute)) return false;
        var rest = tail[playerAttribute.Length..];
        ReadOnlySpan<byte> showPlayer = [0, 26, 0, 0];
        if (rest.StartsWith(showPlayer)) rest = rest[showPlayer.Length..];
        ReadOnlySpan<byte> unlock = [2, 34, 0, 1, 7, 0, 0, 0, 0];
        if (rest.Length < unlock.Length + 22 || !rest.StartsWith(unlock)) return false;
        var reset = rest[unlock.Length..];
        if (reset[0] != 0x0a || reset[2] != 7 || Int(reset, 3) != 0 || reset[7] != 0 ||
            reset[8] != 6 || reset[11] != 7 || Int(reset, 12) != 0 || reset[16] != 0 || reset[17] != 5)
            return false;
        int global = BinaryPrimitives.ReadUInt16LittleEndian(reset[9..]);
        return global < flags.Count && flags[global].Equals("talking", StringComparison.OrdinalIgnoreCase) &&
               (uint)Int(reset, 18) < (uint)scriptLength;
    }

    private static int Int(ReadOnlySpan<byte> bytes, int pos) => BinaryPrimitives.ReadInt32LittleEndian(bytes[pos..]);
}
