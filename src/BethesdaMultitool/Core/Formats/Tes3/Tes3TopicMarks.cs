using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using BethesdaMultitool.Core.Utils;

namespace BethesdaMultitool.Core.Formats.Tes3;

/// <summary>
///     The topic names Morrowind.exe marks in a response text: Morrowind rule 21 (L2-MW/B-verify/VERIFY.md section 5,
///     read in Morrowind.exe by both readers, confirmed by a second reader and re-measured by both). For every topic
///     that is not Voice, in the order topics were first loaded (not longest first, not alphabetical), each place
///     where the text, ASCII case ignored, starts with the topic's name is marked when: the place is the text's start
///     or follows a double quote, an apostrophe, a space, a newline, byte 0x92 or byte 0xB4; the byte there is a
///     letter A to Z or a to z, or a byte 0x81 to 0xFF other than 0x92 and 0xB4; and the place does not lie inside an
///     earlier mark. No word end is required ("work" is marked in "working"). The program writes each mark into the
///     text as '@' before and '#' after the name; that writing is modeled here by its effects: a place inside an
///     earlier mark, or right after one (its '#' is the byte before), never starts a mark, and a name running into a
///     later-placed earlier mark does not match (its '@' is a byte of the text there).
///     <para>
///         The program compares BYTES: the text and each name are taken one byte per character in Windows-1252 (the
///         code page of 0x92 and 0xB4; <see cref="EsmStringUtils.EncodeGameText" />, the inverse of how BMT decoded
///         them), so a mark's start and length in bytes are its start and length in the string's characters.
///     </para>
///     <para>
///         Not modeled: a deleted topic (BMT does not read a DIAL's deletion; no master DIAL is deleted, measured).
///         Which INFOs are marked at all (not Voice, not quest-name, not deleted) is <see cref="IsMarked" />. Whether a
///         mark becomes a live link is Morrowind rule 22 (the speaker must answer it): not applied here.
///     </para>
/// </summary>
internal sealed class Tes3TopicMarks
{
    private readonly List<(TopicDialogueNode Topic, byte[] Name)> _topics = [];

    /// <summary>Topic indexes by the first two lower-cased bytes of the name (a one-byte name: by that byte).</summary>
    private readonly Dictionary<int, List<int>> _byStart = [];

    private Tes3TopicMarks(IReadOnlyList<TopicDialogueNode> topicsInLoadOrder)
    {
        foreach (var topic in topicsInLoadOrder)
        {
            if (topic.Topic?.Tes3DialogType == Tes3DialogType.Voice || string.IsNullOrEmpty(topic.TopicName))
            {
                continue;
            }

            var name = Lower(EsmStringUtils.EncodeGameText(topic.TopicName));
            var key = name.Length == 1 ? OneByteKey(name[0]) : TwoByteKey(name[0], name[1]);
            if (!_byStart.TryGetValue(key, out var bucket))
            {
                bucket = [];
                _byStart.Add(key, bucket);
            }

            bucket.Add(_topics.Count);
            _topics.Add((topic, name));
        }
    }

    /// <summary>The marker for <paramref name="topicsInLoadOrder" />, built once and used for every text.</summary>
    internal static Tes3TopicMarks Prepare(IReadOnlyList<TopicDialogueNode> topicsInLoadOrder)
    {
        ArgumentNullException.ThrowIfNull(topicsInLoadOrder);
        return new Tes3TopicMarks(topicsInLoadOrder);
    }

    /// <summary>The marks of <paramref name="text" /> (see the class comment), in text order.</summary>
    internal static IReadOnlyList<(int Start, int Length, TopicDialogueNode Topic)> Mark(string text,
        IReadOnlyList<TopicDialogueNode> topicsInLoadOrder)
    {
        return Prepare(topicsInLoadOrder).Mark(text);
    }

    /// <summary>
    ///     Whether the program marks this INFO's text at all (rule 21): not a Voice INFO, no QSTN subrecord (its
    ///     presence, not its byte, sets the program's quest-name flag; BMT keeps QuestNamed null when no QSTN is
    ///     stored, and no master stores an empty one, measured), not deleted.
    /// </summary>
    internal static bool IsMarked(Tes3InfoDetail detail)
    {
        ArgumentNullException.ThrowIfNull(detail);
        return detail.DialogType != Tes3DialogType.Voice && detail.QuestNamed is null && !detail.Deleted;
    }

    /// <summary>The marks of <paramref name="text" />, in text order.</summary>
    internal IReadOnlyList<(int Start, int Length, TopicDialogueNode Topic)> Mark(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var bytes = EsmStringUtils.EncodeGameText(text);
        var lower = Lower(bytes);

        // Every (topic, place) that would match on the unmarked text, then taken in the program's order: topic by
        // topic in load order, each topic's places left to right, each kept unless an earlier kept mark blocks it.
        var candidates = new List<(int Topic, int Start)>();
        for (var start = 0; start < bytes.Length; start++)
        {
            if (!CanStart(bytes, start))
            {
                continue;
            }

            if (start + 1 < bytes.Length)
            {
                AddCandidates(candidates, lower, start, TwoByteKey(lower[start], lower[start + 1]));
            }

            AddCandidates(candidates, lower, start, OneByteKey(lower[start]));
        }

        candidates.Sort();
        var marks = new List<(int Start, int Length, TopicDialogueNode Topic)>();
        foreach (var (topic, start) in candidates)
        {
            var length = _topics[topic].Name.Length;
            if (!marks.Exists(mark => Blocks(mark.Start, mark.Length, start, length)))
            {
                marks.Add((start, length, _topics[topic].Topic));
            }
        }

        marks.Sort((a, b) => a.Start.CompareTo(b.Start));
        return marks;
    }

    private void AddCandidates(List<(int Topic, int Start)> candidates, byte[] lower, int start, int key)
    {
        if (!_byStart.TryGetValue(key, out var bucket))
        {
            return;
        }

        foreach (var topic in bucket)
        {
            var name = _topics[topic].Name;
            if (start + name.Length <= lower.Length && lower.AsSpan(start, name.Length).SequenceEqual(name))
            {
                candidates.Add((topic, start));
            }
        }
    }

    /// <summary>
    ///     An earlier mark [s, s + n) blocks a name of length <paramref name="length" /> at <paramref name="start" />
    ///     when the place is inside it or right after it (the '@' and '#' the program wrote), or when the name would
    ///     run into it (its '@' would be compared).
    /// </summary>
    private static bool Blocks(int markStart, int markLength, int start, int length)
    {
        return (start >= markStart && start <= markStart + markLength) ||
               (start < markStart && markStart < start + length);
    }

    private static bool CanStart(byte[] text, int start)
    {
        var c = text[start];
        var letter = c is >= (byte)'A' and <= (byte)'Z' or >= (byte)'a' and <= (byte)'z' ||
                     (c > 0x80 && c != 0x92 && c != 0xB4);
        if (!letter)
        {
            return false;
        }

        return start == 0 || text[start - 1] is (byte)'"' or (byte)'\'' or (byte)' ' or (byte)'\n' or 0x92 or 0xB4;
    }

    /// <summary>ASCII case only, as the program's comparison folds it.</summary>
    private static byte[] Lower(byte[] bytes)
    {
        var lower = new byte[bytes.Length];
        for (var i = 0; i < bytes.Length; i++)
        {
            var c = bytes[i];
            lower[i] = c is >= (byte)'A' and <= (byte)'Z' ? (byte)(c + 32) : c;
        }

        return lower;
    }

    private static int OneByteKey(byte first)
    {
        return 0x10000 | first;
    }

    private static int TwoByteKey(byte first, byte second)
    {
        return (first << 8) | second;
    }
}
