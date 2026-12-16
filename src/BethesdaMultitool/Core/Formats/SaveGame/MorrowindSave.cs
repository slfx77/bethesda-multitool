using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using BethesdaMultitool.Core.Formats.SaveGame.Models;
using BethesdaMultitool.Core.Formats.Tes3;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Formats.SaveGame;

/// <summary>
///     A Morrowind save. It is a plugin file of type 32: the records of the plugins that changed, with a few types of
///     its own.
///     <para>
///         Measured December 15, 2026 on the two saves of this machine. The header's GMDT holds six floats (health,
///         its maximum, hour, day, month from 0, year), the cell (64 bytes), the days passed and the name (32 bytes);
///         SCRD the color masks of the picture and its bits, SCRS the picture: 128 by 128, four bytes each. The
///         player is four records: NPC_ <c>player</c> (look and starting values), the reference
///         <c>PlayerSaveGame</c> (place, and the values in play: ACDT holds pairs of now and base, CHRD the 27 skills
///         the same way), NPCC <c>player...</c> (the items, then one WIDX for each worn one with its index) and PCDT
///         (the cell, the factions, the topics). FMAP is the picture of the explored world, three bytes each.
///     </para>
/// </summary>
internal sealed class MorrowindSave
{
    private const uint SaveFileType = 32;
    private const int RecordHeaderSize = 16;
    private const int PictureSide = 128;

    private readonly List<(string Type, byte[] Data)> _records;

    private MorrowindSave(string path, List<(string Type, byte[] Data)> records) => (SourcePath, _records) = (path, records);

    public string SourcePath { get; }

    /// <summary>Reads the records, or gives null for another file; a plugin is another file too.</summary>
    /// <exception cref="InvalidDataException">A record runs past the end of the file.</exception>
    public static MorrowindSave? TryRead(string path)
    {
        using (var input = File.OpenRead(path))
        {
            // The type stands behind the record header, the HEDR header and the version.
            Span<byte> start = stackalloc byte[RecordHeaderSize + 16];
            if (input.ReadAtLeast(start, start.Length, throwOnEndOfStream: false) < start.Length ||
                !start.StartsWith("TES3"u8) || !start[RecordHeaderSize..].StartsWith("HEDR"u8) ||
                BinaryPrimitives.ReadUInt32LittleEndian(start[(RecordHeaderSize + 12)..]) != SaveFileType)
            {
                return null;
            }
        }

        var file = File.ReadAllBytes(path);
        var records = new List<(string, byte[])>();
        for (var position = 0; position < file.Length;)
        {
            var size = position + RecordHeaderSize <= file.Length
                ? BinaryPrimitives.ReadUInt32LittleEndian(file.AsSpan(position + 4))
                : uint.MaxValue;
            if (size > file.Length - position - RecordHeaderSize)
            {
                throw new InvalidDataException($"The save '{path}' ends inside the record at byte {position}.");
            }

            var data = position + RecordHeaderSize;
            records.Add((Encoding.ASCII.GetString(file, position, 4), file[data..(data + (int)size)]));
            position = data + (int)size;
        }

        return new MorrowindSave(path, records);
    }

    /// <summary>The picture of the moment the game was saved.</summary>
    public SaveScreenshot? ReadScreenshot()
    {
        var header = Parts(_records[0].Data);
        if (!header.TryGetValue("SCRS", out var pixels) || pixels.Length != PictureSide * PictureSide * 4)
        {
            return null;
        }

        // The masks in SCRD say blue, green, red, unused.
        var rgb = new byte[PictureSide * PictureSide * 3];
        for (int from = 0, to = 0; to < rgb.Length; from += 4, to += 3)
        {
            (rgb[to], rgb[to + 1], rgb[to + 2]) = (pixels[from + 2], pixels[from + 1], pixels[from]);
        }

        return new SaveScreenshot(PictureSide, PictureSide, rgb);
    }

    /// <summary>The map of the world as far as the player explored it.</summary>
    public SaveScreenshot? ReadMap()
    {
        var map = Find("FMAP", _ => true);
        if (map is null || !map.TryGetValue("MAPH", out var head) || !map.TryGetValue("MAPD", out var pixels) ||
            head.Length < 4)
        {
            return null;
        }

        var side = BinaryPrimitives.ReadInt32LittleEndian(head);
        return side > 0 && (long)side * side * 3 == pixels.Length ? new SaveScreenshot(side, side, pixels) : null;
    }

    /// <summary>The player's journal as plain text.</summary>
    public string? ReadJournal() => MorrowindSaveStory.ReadJournal(_records);

    public ClassicSaveDetails Describe()
    {
        var fields = new List<ClassicSaveField> { new("Save", "Format", "TES3 save") };
        AddHeader(fields);
        AddPlayer(fields);
        AddPlace(fields);
        fields.AddRange(MorrowindSaveStory.Describe(_records));
        AddItems(fields);
        fields.AddRange(_records.Where(record => record.Type == "GLOB").Select(record => Parts(record.Data))
            .Select(global => new ClassicSaveField("Global variables", Text(global, "NAME"),
                GlobalValue(global), IsSourceName: true)));
        return new ClassicSaveDetails(BethesdaGame.Morrowind, SourcePath, fields);
    }

    private void AddHeader(List<ClassicSaveField> fields)
    {
        var header = Parts(_records[0].Data);
        if (header.TryGetValue("GMDT", out var game) && game.Length >= 124)
        {
            var cursor = new Tes3Cursor(game);
            cursor.Skip(8);
            var hour = cursor.ReadFloat();
            var (day, month, year) = (cursor.ReadFloat(), cursor.ReadFloat(), cursor.ReadFloat());
            fields.Add(new("Save", "Name", new Tes3Cursor(game.AsSpan(92)).ReadFixedString(32)));
            fields.Add(new("Save", "Game date", FormattableString.Invariant($"{year:0}-{month + 1:00}-{day:00}")));
            fields.Add(new("Save", "Game time",
                FormattableString.Invariant($"{(int)hour:00}:{(int)(hour % 1 * 60):00}")));
            fields.Add(new("Location", "Location", new Tes3Cursor(game.AsSpan(24)).ReadFixedString(64)));
        }

        var masters = Tes3SubrecordUtils.IterateSubrecords(_records[0].Data, _records[0].Data.Length)
            .Where(part => part.Signature == "MAST");
        fields.AddRange(masters.Select((part, index) => new ClassicSaveField("Plugins",
            index.ToString("X2", CultureInfo.InvariantCulture),
            new Tes3Cursor(_records[0].Data.AsSpan(part.DataOffset, part.DataLength)).ReadRemainingString(),
            IsSourceName: true)));
    }

    /// <summary>The look from NPC_ player, the values in play from the reference PlayerSaveGame.</summary>
    private void AddPlayer(List<ClassicSaveField> fields)
    {
        if (Find("NPC_", parts => Text(parts, "NAME") == "player") is { } person)
        {
            fields.Add(new("Character", "Name", Text(person, "FNAM")));
            fields.Add(new("Character", "Race", Text(person, "RNAM")));
            fields.Add(new("Character", "Sex", (UInt32(person, "FLAG") & 1) != 0 ? "Female" : "Male"));
            fields.Add(new("Character", "Class", Text(person, "CNAM")));
            fields.Add(new("Character", "Level", (UInt32(person, "NPDT") & 0xFFFF).ToString(CultureInfo.InvariantCulture)));
            fields.Add(new("Character", "Head", Text(person, "BNAM")));
            fields.Add(new("Character", "Hair", Text(person, "KNAM")));
        }

        if (Find("REFR", parts => Text(parts, "NAME") == "PlayerSaveGame") is not { } player)
        {
            return;
        }

        if (player.TryGetValue("ACDT", out var state) && state.Length >= 144)
        {
            fields.Add(new("Character", "Health", Pair(player, "ACDT", 40)));
            fields.Add(new("Character", "Fatigue", Pair(player, "ACDT", 48)));
            fields.Add(new("Character", "Magicka", Pair(player, "ACDT", 56)));
            fields.AddRange(Tes3RecordLabels.Attributes.Select((name, index) =>
                new ClassicSaveField("Attributes", name, Pair(player, "ACDT", 80 + index * 8))));
        }

        if (player.TryGetValue("CHRD", out var skills) && skills.Length >= Tes3RecordLabels.Skills.Length * 8)
        {
            fields.AddRange(Tes3RecordLabels.Skills.Select((name, index) => new ClassicSaveField("Skills", name,
                FormattableString.Invariant($"{Int32(skills, index * 8)} / {Int32(skills, index * 8 + 4)}"))));
        }
    }

    private void AddPlace(List<ClassicSaveField> fields)
    {
        var state = Find("PCDT", _ => true);
        if (state is not null && state.TryGetValue("ENAM", out var grid) && grid.Length >= 8)
        {
            fields.Add(new("Location", "Grid", FormattableString.Invariant($"{Int32(grid, 0)}, {Int32(grid, 4)}")));
        }

        if (Find("REFR", parts => Text(parts, "NAME") == "PlayerSaveGame") is { } player)
        {
            fields.Add(new("Location", "Position (X, Y, Z)", FormattableString.Invariant(
                $"{Single(player, "DATA", 0):F2}, {Single(player, "DATA", 4):F2}, {Single(player, "DATA", 8):F2}")));
        }
    }

    /// <summary>The carried items: an NPCO starts one, XHLT and XCHG belong to it, WIDX name the worn ones.</summary>
    private void AddItems(List<ClassicSaveField> fields)
    {
        var items = new List<(string Id, string Value)>();
        var worn = new HashSet<int>();
        var record = _records.Find(candidate => candidate.Type == "NPCC" &&
            Text(Parts(candidate.Data), "NAME").StartsWith("player", StringComparison.OrdinalIgnoreCase));
        foreach (var part in Tes3SubrecordUtils.IterateSubrecords(record.Data ?? [], record.Data?.Length ?? 0))
        {
            var data = record.Data.AsSpan(part.DataOffset, part.DataLength);
            switch (part.Signature)
            {
                case "NPCO" when data.Length >= 36:
                    items.Add((new Tes3Cursor(data[4..]).ReadFixedString(32),
                        "× " + BinaryPrimitives.ReadInt32LittleEndian(data).ToString(CultureInfo.InvariantCulture)));
                    break;
                case "XHLT" when data.Length >= 4 && items.Count > 0 && BinaryPrimitives.ReadInt32LittleEndian(data) is var health and > 0:
                    items[^1] = (items[^1].Id, FormattableString.Invariant($"{items[^1].Value}, health {health}"));
                    break;
                case "XCHG" when data.Length >= 4 && items.Count > 0:
                    items[^1] = (items[^1].Id, FormattableString.Invariant(
                        $"{items[^1].Value}, charge {BinaryPrimitives.ReadSingleLittleEndian(data):0.##}"));
                    break;
                case "WIDX" when data.Length >= 4:
                    worn.Add(BinaryPrimitives.ReadInt32LittleEndian(data));
                    break;
            }
        }

        fields.AddRange(items.Select((item, index) => new ClassicSaveField("Inventory", item.Id,
            worn.Contains(index) ? item.Value + ", worn" : item.Value, IsSourceName: true)));
    }

    private Dictionary<string, byte[]>? Find(string type, Func<Dictionary<string, byte[]>, bool> matches) =>
        _records.Where(record => record.Type == type).Select(record => Parts(record.Data)).FirstOrDefault(matches);

    /// <summary>The record's subrecords; of several with one name the first.</summary>
    private static Dictionary<string, byte[]> Parts(byte[] record)
    {
        var parts = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        foreach (var part in Tes3SubrecordUtils.IterateSubrecords(record, record.Length))
        {
            parts.TryAdd(part.Signature, record[part.DataOffset..(part.DataOffset + part.DataLength)]);
        }

        return parts;
    }

    /// <summary>A value now and its base, as the game pairs them.</summary>
    private static string Pair(Dictionary<string, byte[]> parts, string name, int offset) =>
        $"{Number(Single(parts, name, offset))} / {Number(Single(parts, name, offset + 4))}";

    /// <summary>
    ///     Every global is stored as a float. For the whole-number types (s, l) the masters leave old memory in those
    ///     four bytes until a script sets the variable, and a save copies them: text among it, which reads as 6.97E+22.
    /// </summary>
    private static string GlobalValue(Dictionary<string, byte[]> global)
    {
        var value = Single(global, "FLTV", 0);
        var type = Text(global, "FNAM");
        if (type == "f")
        {
            return Number(value);
        }

        var limit = type == "s" ? short.MaxValue : int.MaxValue;
        return Math.Abs(value) <= limit ? Number(MathF.Truncate(value) + 0f) : "not set";
    }

    private static string Text(Dictionary<string, byte[]> parts, string name) =>
        parts.TryGetValue(name, out var data) ? new Tes3Cursor(data).ReadRemainingString() : "";

    private static uint UInt32(Dictionary<string, byte[]> parts, string name) =>
        parts.TryGetValue(name, out var data) ? new Tes3Cursor(data).ReadUInt32() : 0;

    private static float Single(Dictionary<string, byte[]> parts, string name, int offset) =>
        parts.TryGetValue(name, out var data) && data.Length >= offset + 4
            ? BinaryPrimitives.ReadSingleLittleEndian(data.AsSpan(offset))
            : 0;

    private static int Int32(byte[] data, int offset) => BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(offset));

    private static string Number(float value) => value.ToString("0.##", CultureInfo.InvariantCulture);
}
