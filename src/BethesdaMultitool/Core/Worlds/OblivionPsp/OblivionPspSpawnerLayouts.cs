using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using BethesdaMultitool.Core.Formats.Travels.OblivionPsp;

namespace BethesdaMultitool.Core.Worlds.OblivionPsp;

/// <summary>
///     The four <c>CGenericSpawner</c> layouts of the Oblivion PSP prototype builds and the family key that picks one
///     for a placed spawner. Little-endian, as every entity command.
/// </summary>
/// <remarks>
///     <para>
///         Measured over the six retail builds: every placed spawner holds its <c>CGenericSpawner</c> commands with the
///         indices 0 to n - 1, each once, and one n per build (1 in 2006-6-9, 23 in 2006-11-21, 36 in the 2007-1-11,
///         2007-1-31 and 2007-2-1 builds, 40 in 2007-4-27); each anchor below holds its value on every placed spawner of
///         the builds of its family. A count alone would not tell a new layout from a known one, so the key is the count
///         AND the exact index set AND every anchor (<see cref="Match" />); a spawner that fails any of them has no layout
///         and keeps its commands by section and index, never a guessed reading.
///     </para>
///     <para>
///         Named indices (BMT's labels; the kinds are Measured from the stored bytes: a text slot stores its empty value
///         as <c>00 BF BF BF</c>, a word slot its zero as <c>00 00 00 00</c>; the 0x80 anchor, stored <c>80 00 00 00</c>, is
///         a word by the session's ruling; the 2007-1-31 program, read by both readers, reads the 0x80 anchor as one byte and the
///         fixed messages as names the character listens for, rule Q10):
///     </para>
///     <code>
///     family      n   anchors                                   template conv start listeners fixed  despawn behavior effect words
///     SPAWN_G1    1   0 text                                    0        -    -     -         -      -       -        -      -
///     SPAWN_G23   23  0 text, 3 MSG_DISABLE_MOVEMENT, 22 0x80   0        1    2     -         3-10   -       13       -      22
///     SPAWN_G36   36  0 text, 1 MSG_DISABLE_MOVEMENT,           0        15   16    17-24     1-8    -       25       30     13, 35
///                     13 0x40A00000, 35 0x80
///     SPAWN_G40   40  0 text, 5 0x40A00000, 33 0x80             0        7    8     9-16      -      1       22       21     5, 33
///     </code>
/// </remarks>
internal static class OblivionPspSpawnerLayouts
{
    /// <summary>The section whose commands the layouts describe.</summary>
    public const string Section = "CGenericSpawner";

    /// <summary>The text of the first fixed message of SPAWN_G23 (index 3) and SPAWN_G36 (index 1).</summary>
    public const string DisableMovementMessage = "MSG_DISABLE_MOVEMENT";

    /// <summary>The word of the 0x80 anchor, stored <c>80 00 00 00</c>.</summary>
    public const uint AnchorWord = 0x80;

    /// <summary>The word of the 5.0 anchor, stored <c>00 00 A0 40</c> (the little-endian float 5).</summary>
    public const uint FiveWord = 0x40A0_0000;

    /// <summary>The layouts, in the order of their command counts.</summary>
    public static IReadOnlyList<OblivionPspSpawnerLayout> All { get; } = Build();

    /// <summary>
    ///     The layout of a spawner's <c>CGenericSpawner</c> commands (see the type remarks): the commands of every section
    ///     of that name in stored order, their count n, their indices sorted equal to 0 to n - 1 each once, the layout of
    ///     that count, and every anchor of it. The first test that fails gives null and a note that names it.
    /// </summary>
    /// <param name="entity">The spawner entity.</param>
    /// <param name="note">Why no layout is given, or null.</param>
    /// <returns>The layout, or null.</returns>
    public static OblivionPspSpawnerLayout? Match(OblivionPspEntity entity, out string? note)
    {
        ArgumentNullException.ThrowIfNull(entity);
        var commands = new Dictionary<uint, ReadOnlyMemory<byte>>();
        var indices = new List<uint>();
        // Bound: the entity's sections and their commands.
        foreach (var section in entity.Sections)
        {
            if (!string.Equals(section.ClassName, Section, StringComparison.Ordinal))
            {
                continue;
            }

            foreach (var command in section.Commands)
            {
                indices.Add(command.Index);
                commands.TryAdd(command.Index, command.Data);
            }
        }

        var count = indices.Count;
        indices.Sort();
        for (var position = 0; position < count; position++)
        {
            if (indices[position] != (uint)position)
            {
                note = string.Create(CultureInfo.InvariantCulture,
                    $"{Section} holds indices {Runs(indices)}, not 0 to {count - 1} each once");
                return null;
            }
        }

        var layout = All.FirstOrDefault(candidate => candidate.CommandCount == count);
        if (layout is null)
        {
            note = string.Create(CultureInfo.InvariantCulture,
                $"{Section} holds {count} commands, a layout this reader does not know");
            return null;
        }

        foreach (var anchor in layout.Anchors)
        {
            var data = commands.TryGetValue((uint)anchor.Index, out var stored) ? stored : ReadOnlyMemory<byte>.Empty;
            if (AnchorFailure(layout, anchor, data.Span) is { } failure)
            {
                note = failure;
                return null;
            }
        }

        note = null;
        return layout;
    }

    private static OblivionPspSpawnerLayout[] Build()
    {
        var anyText = new OblivionPspSpawnerAnchor(0, OblivionPspCommandKind.Text, null, null);
        return
        [
            new OblivionPspSpawnerLayout("SPAWN_G1", 1, [anyText], 0, null, null, null, 0, null, 0, null, null, null,
                []),
            new OblivionPspSpawnerLayout("SPAWN_G23", 23,
                [
                    anyText,
                    new OblivionPspSpawnerAnchor(3, OblivionPspCommandKind.Text, DisableMovementMessage, null),
                    new OblivionPspSpawnerAnchor(22, OblivionPspCommandKind.Word, null, AnchorWord)
                ],
                0, 1, 2, null, 0, 3, 8, null, 13, null, [22]),
            new OblivionPspSpawnerLayout("SPAWN_G36", 36,
                [
                    anyText,
                    new OblivionPspSpawnerAnchor(1, OblivionPspCommandKind.Text, DisableMovementMessage, null),
                    new OblivionPspSpawnerAnchor(13, OblivionPspCommandKind.Word, null, FiveWord),
                    new OblivionPspSpawnerAnchor(35, OblivionPspCommandKind.Word, null, AnchorWord)
                ],
                0, 15, 16, 17, 8, 1, 8, null, 25, 30, [13, 35]),
            new OblivionPspSpawnerLayout("SPAWN_G40", 40,
                [
                    anyText,
                    new OblivionPspSpawnerAnchor(5, OblivionPspCommandKind.Word, null, FiveWord),
                    new OblivionPspSpawnerAnchor(33, OblivionPspCommandKind.Word, null, AnchorWord)
                ],
                0, 7, 8, 9, 8, null, 0, 1, 22, 21, [5, 33])
        ];
    }

    private static string? AnchorFailure(OblivionPspSpawnerLayout layout, OblivionPspSpawnerAnchor anchor,
        ReadOnlySpan<byte> data)
    {
        var culture = CultureInfo.InvariantCulture;
        if (anchor.Kind == OblivionPspCommandKind.Word)
        {
            var expected = anchor.Word ?? 0;
            if (data.Length != OblivionPspCommandValue.WordLength)
            {
                return string.Create(culture,
                    $"the anchor {Section} {anchor.Index} of {layout.Family} holds {data.Length} bytes, not a word");
            }

            var word = BinaryPrimitives.ReadUInt32LittleEndian(data);
            return word == expected
                ? null
                : string.Create(culture,
                    $"the anchor {Section} {anchor.Index} of {layout.Family} holds word 0x{word:X}, not 0x{expected:X}");
        }

        if (!OblivionPspPaddedText.TryRead(data, out var text))
        {
            return string.Create(culture,
                $"the anchor {Section} {anchor.Index} of {layout.Family} holds no padded string");
        }

        if (anchor.Text is null || string.Equals(text, anchor.Text, StringComparison.Ordinal))
        {
            return null;
        }

        var shown = OblivionPspStringDatabase.Escape(text);
        return string.Create(culture,
            $"the anchor {Section} {anchor.Index} of {layout.Family} holds the text \"{shown}\", not \"{anchor.Text}\"");
    }

    /// <summary>Sorted indices as runs: <c>0-34, 40</c>.</summary>
    private static string Runs(List<uint> sorted)
    {
        var builder = new StringBuilder();
        var position = 0;
        // Bound: the sorted list; each pass consumes at least one index.
        while (position < sorted.Count)
        {
            var start = sorted[position];
            var end = start;
            position++;
            while (position < sorted.Count && sorted[position] == end + 1)
            {
                end = sorted[position];
                position++;
            }

            if (builder.Length > 0)
            {
                builder.Append(", ");
            }

            builder.Append(start.ToString(CultureInfo.InvariantCulture));
            if (end != start)
            {
                builder.Append('-').Append(end.ToString(CultureInfo.InvariantCulture));
            }
        }

        return builder.ToString();
    }
}
