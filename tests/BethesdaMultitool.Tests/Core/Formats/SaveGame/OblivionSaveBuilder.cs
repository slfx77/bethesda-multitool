using System.Text;
using ImageMagick;

namespace BethesdaMultitool.Tests.Core.Formats.SaveGame;

/// <summary>
///     Writes an invented Oblivion save, alone or inside an Oblivion Remastered save. Bytes that the reader passes over
///     hold <see cref="Filler" />: a reading that counts them wrong meets lengths that no save has.
/// </summary>
internal static class OblivionSaveBuilder
{
    public const byte Filler = 0xEE;
    public const uint Cave = 0x0002AB10;
    public const uint World = 0x3C;
    public const uint Sword = 0x00023F2A;
    public const uint Quest = 0x00010602;
    public const uint Spell = 0x00000136;
    public const uint Race = 0x00000907;
    public const uint Hair = 0x00090476;
    public const uint Eyes = 0x00027308;
    public const uint Birthsign = 0x00022A61;
    public const uint CustomClass = 0x00022843;
    public const uint Topic = 0x000000AA;
    public const uint Guard = 0x0001D15A;
    public const uint MadePotion = 0xFF000801;
    public const uint MadeEnchantment = 0xFF000802;
    public const uint MadeSword = 0xFF000803;
    public const uint MovedObject = 0x00031111;
    public const uint RawCellObject = 0x00032222;
    public const uint Horse = 0x00033333;
    public const uint UnknownObject = 0x00034444;
    public const uint Arrow = 0xFF000900;
    public const uint FlyingArrow = 0xFF000901;
    public const uint SpellWithoutCaster = 0xFF000902;
    public const uint Ball = 0xFF000903;
    public const uint Bolt = 0xFF000904;
    public const uint Fog = 0xFF000905;
    public const uint Fighter = 0x00035555;
    public const uint Talker = 0x00036666;
    public const uint PlayerState = 0xFEFFFFFF;

    /// <summary>The save's list of records. Most IDs in the save are places in it.</summary>
    private static readonly uint[] Records =
    [
        0, 0x35, 0x36, 0x37, World, Cave, Sword, Quest, Spell, Race, Hair, Eyes, Birthsign, CustomClass, Topic, Guard,

        // The shapes of spells are filed as if they were records.
        1, 3
    ];

    /// <summary>A save of the original game, or with <paramref name="isRemaster" /> the part the remaster holds.</summary>
    /// <param name="minorVersion">The version; the remaster writes 127.</param>
    /// <param name="isRemaster">Whether names are keys of texts and the picture is elsewhere.</param>
    public static byte[] Original(byte minorVersion = 125, bool isRemaster = false)
    {
        var header = new SaveWriter().UInt32(12).ByteText(isRemaster ? "KEY_NAME" : "Testa").UInt16(7)
            .ByteText(isRemaster ? "LOC_TestCave" : "Test Cave").Single(3.25f).UInt32(3_723_004)
            .Time(2026, 5, 17, 10, 20, 30);
        if (isRemaster)
        {
            header.UInt32(0);
        }
        else
        {
            header.UInt32(2 * sizeof(uint) + 6).UInt32(2).UInt32(1).Bytes(1, 2, 3, 4, 5, 6);
        }

        var front = new SaveWriter().Bytes("TES4SAVEGAME"u8.ToArray()).Bytes(0, minorVersion).Fill(16).UInt32(0x7D)
            .UInt32((uint)header.Length).Bytes(header.ToArray())
            .Byte(2).ByteText("Oblivion.esm", endsWithZero: false).ByteText("Knights.esp", endsWithZero: false);
        var contents = Contents(minorVersion, isRemaster);
        return front.UInt32((uint)(front.Length + sizeof(uint) + contents.Length)).Bytes(contents)
            .UInt32((uint)Records.Length).UInts(Records).UInt32(2).UInts([World, 0]).ToArray();
    }

    /// <summary>The same save as Oblivion Remastered stores it.</summary>
    public static byte[] Remaster(string className = "/Script/Altar.VAltarSaveContainer")
    {
        var inner = new SaveWriter().Frame("/Script/Altar.VAltarSaveGame")
            .ByteArray("OblivionData", Original(minorVersion: 127, isRemaster: true))
            .Property("SaveGameDetails", "StructProperty", new SaveWriter()
                .Property("SaveNumber", "IntProperty", new SaveWriter().Int32(12))
                .ByteArray("SaveThumbnail", Picture()).UnrealText("None"), "SaveGameDetails")
            .Property("SerializedAltarSaveDataArray", "ArrayProperty", new SaveWriter().Int32(3)
                .UnrealText("SerializedAltarSaveDataArray").UnrealText("StructProperty").Int32(0).Int32(0)
                .UnrealText("SerializedAltarSaveData").Fill(16).Byte(0)
                .Part("Phenotype", Phenotype())
                .Part("UserInputTextSaveData", new SaveWriter().Property("UserInputTextsMap", "MapProperty",
                    new SaveWriter().Int32(0).Int32(2).Typed("KEY_NAME", "Testa").Typed("KEY_POTION", "Fizz"),
                    "StrProperty", "TextProperty"))
                .Part("VRaceSexSave", new SaveWriter().Property("CurrentArchetype", "IntProperty",
                    new SaveWriter().Int32(2))), "StructProperty")
            .UnrealText("None").UInt32(0).ToArray();
        var unpacked = new SaveWriter().Int32(inner.Length).Bytes(inner).ToArray();
        var chunks = new SaveWriter();
        for (var at = 0; at < unpacked.Length; at += 1000)
        {
            // Each chunk is a Kraken block that stores its bytes as they are; the game's chunks are larger.
            var chunk = unpacked[at..Math.Min(at + 1000, unpacked.Length)];
            chunks.UInt32(0x9E2A83C1).UInt32(0x22222222).Long(0x20000).Byte(2)
                .Long(chunk.Length + 2).Long(chunk.Length).Long(chunk.Length + 2).Long(chunk.Length)
                .Bytes(0xCC, 0x06).Bytes(chunk);
        }

        return new SaveWriter().Frame(className).ByteArray("AltarSaveData", chunks.ToArray()).UnrealText("None").UInt32(0)
            .ToArray();
    }

    private static byte[] Contents(byte minorVersion, bool isRemaster)
    {
        (uint FormId, byte Type, uint Flags, SaveWriter Data)[] changes =
        [
            (7, 35, 0x2F8, PlayerBase(isRemaster)),
            (0x14, 50, 0x0A200004, Player(minorVersion)),
            (Quest, 59, 0x18000004, new SaveWriter().Byte(3)
                .Byte(3).Bytes(10, 1, 2).Byte(0).UInt16(239).UInt16(433).Byte(1).UInt16(0).UInt16(0)
                .Bytes(20, 1, 1).Byte(2).UInt16(240).UInt16(433).Bytes(30, 0, 0)
                .UInt16(2).UInt32(1).Fill(8).UInt32(0xF0000002).Fill(4).Byte(0)),
            (MovedObject, 49, 0x08000030, new SaveWriter()
                .UInt16(1).Id(Sword).Int32(2).UInt32(0)
                .UInt16(3).Byte(0x27).Id(Guard).Byte(0x31).Fill(6).Byte(0x12).Id(Quest).UInt16(0).Byte(0)
                .Single(1.5f)),
            (RawCellObject, 49, 0x00800800, new SaveWriter().UInt32(Cave).Bytes(3, 0, 0, 0, 0)),
            (UnknownObject, 49, 0x00000024, new SaveWriter().Id(World).Singles(1, 2, 3, 0, 0, 0).UInt16(1).Byte(0xF7)),
            (Horse, 51, 0x00000008, new SaveWriter().Id(Cave).Singles(4, 5, 6, 0, 0, 1).Byte(0xFF).UInt16(0)
                .UInt16(3).Fill(3).Fill(7).Byte(1).Id(Guard).UInt16(0).Fill(8).Fill(29)),
            (Arrow, 49, 0x40000003, InPlay(1, Sword).Byte(0xFF).Fill(4).Fill(36).Id(Guard).Id(0).Id(0)
                .Byte(1).UInt32(0).Fill(52).Id(Guard).Fill(4).Fill(2)),
            (FlyingArrow, 49, 0x00000002, InPlay(1, Sword).Byte(1).MiddleHigh().Fill(36).Id(Guard).Id(0).Id(0).Byte(0).Fill(2)),
            (SpellWithoutCaster, 49, 0x42000003, InPlay(2, 0)),
            (Ball, 49, 0x00000002, InPlay(2, 0).Byte(0xFF).Id(Guard).Id(Spell).Fill(12).Fill(8).UInt32(2).Fill(8)),
            (Bolt, 49, 0x00000002, InPlay(2, 1).Byte(0xFF).Id(Guard).Id(Spell).Fill(12).Fill(40).Id(Guard)
                .UInt16(2).Id(Guard).Id(0).Fill(4)),
            (Fog, 49, 0x00000002, InPlay(2, 3).Byte(0xFF).Id(Guard).Id(Spell).Fill(12).Fill(12).UInt32(0).Fill(4).Fill(4)
                .UInt16(1).Id(Guard).Byte(0)),
            (Fighter, 50, 0x00080008, Actor(Package(12)
                .UInt16(1).Fill(17).Fill(132)
                .UInt16(1).Byte(0).Id(Spell).UInt16(1).Byte(1).Magic().UInt16(0)
                .Fill(20).Bytes(0, 0).Byte(1).Byte(0).Id(Spell).Byte(1).Byte(1).Magic().Byte(0)
                .UInt16(1).Byte(0).Id(Spell))),
            (Talker, 50, 0x00080008, Actor(Package(18).Fill(5).Fill(16).Short(9).Fill(4))),
            (PlayerState, 50, 0x2A048084, new SaveWriter().Byte(1).UInt32(0))
        ];
        var contents = new SaveWriter().UInt32((uint)changes.Length).UInt32(0xFF001000)
            .UInt32(World).Int32(4).Int32(-3).UInt32(0).Singles(16500, -12000, 250)
            .UInt16(3).Id(0x35).Single(433).Id(0x36).Single(7).Id(0x37).Single(27)
            .UInt16(14).UInt32(1).Id(Guard).UInt16(3)
            .Single(90).Short(5).Short(0).Short(3).UInt32(6)
            .UInt32(3)
            .Made("ALCH", MadePotion, new SaveWriter().Field("FULL", new SaveWriter().Zeroed(isRemaster ? "KEY_POTION" : "Fizz"))
                .Field("EFID", new SaveWriter().Bytes("REHE"u8.ToArray()))
                .Field("EFIT", new SaveWriter().Bytes("REHE"u8.ToArray()).UInt32(12).UInt32(0).UInt32(30).UInt32(0).UInt32(8)))
            .Made("ENCH", MadeEnchantment, new SaveWriter()
                .Field("EFIT", new SaveWriter().Bytes("FIDG"u8.ToArray()).UInt32(5).UInt32(10).UInt32(0).UInt32(1).UInt32(8)))
            .Made("WEAP", MadeSword, new SaveWriter().Field("FULL", new SaveWriter().Zeroed("Needle"))
                .Field("ENAM", new SaveWriter().UInt32(MadeEnchantment)))
            .Short(4).Short(1).Short(2).Short(6);
        foreach (var (formId, type, flags, data) in changes)
        {
            contents.UInt32(formId).Byte(type).UInt32(flags).Byte(minorVersion).UInt16((ushort)data.Length).Bytes(data.ToArray());
        }

        return contents.UInt32(9).Fill(9).ToArray();
    }

    /// <summary>The place of an object that the game made, behind its kind and what it shows.</summary>
    private static SaveWriter InPlay(uint kind, uint shown) =>
        new SaveWriter().UInt32(kind).Id(shown).Id(World).Singles(7, 8, 9, 0, 0, 0);

    /// <summary>A person whose AI runs a package that the game made.</summary>
    private static SaveWriter Actor(SaveWriter package) => new SaveWriter()
        .Id(Cave).Singles(1, 2, 3, 0, 0, 0).Byte(1).UInt16(0).Short(2).MiddleHigh(package)
        .Fill(7).UInt16(0).Fill(8).Fill(29);

    private static SaveWriter Package(uint kind) => new SaveWriter().Fill(4).UInt32(kind).Byte(0).Fill(4);

    /// <summary>An AI process of the second highest level, with the package it runs if there is one.</summary>
    private static SaveWriter MiddleHigh(this SaveWriter writer, SaveWriter? package = null)
    {
        writer.Id(0).Fill(45).Fill(5).Fill(4).Fill(11);
        if (package is not null)
        {
            writer.UInt32(0xFF000777).Fill(1).Bytes(package.ToArray()).Fill(4);
        }

        return writer.Fill(51).Fill(8).UInt16(0).Fill(11).UInt16(0).Fill(5);
    }

    /// <summary>An item and the magic it gives.</summary>
    private static SaveWriter Magic(this SaveWriter writer) =>
        writer.Id(Sword).Int32(1).UInt32(1).UInt16(1).Byte(0x1B).Id(Spell);

    private static SaveWriter PlayerBase(bool isRemaster) => new SaveWriter()
        .Bytes(40, 41, 42, 43, 44, 45, 46, 50)
        .UInt32(0x11).UInt16(60).UInt16(150).UInt16(0).UInt16(7).UInt16(0).UInt16(0)
        .UInt16(1).Id(Guard).Byte(0xFF)
        .UInt16(2).Id(Spell).UInt32(MadeEnchantment)
        .ByteText(isRemaster ? "KEY_NAME" : "Testa")
        .Bytes([.. Enumerable.Range(5, 21).Select(value => (byte)value)]);

    private static SaveWriter Player(byte minorVersion)
    {
        var player = new SaveWriter().Id(World).Singles(16500, -12000, 250, 0, 0, 1.5f);
        player.Singles(Values(72, (3, 10))).Singles(Values(72, (4, -5))).Singles(Values(72, (8, -99), (12, -2)))
            .Singles(-20, -21, -22);

        // The level of the AI process, the items with the extra data of their stacks, the player's own extra data.
        player.Byte(0)
            .UInt16(3).Id(Sword).Int32(2).UInt32(1)
            .UInt16(5).Byte(0x1B).Byte(0x2B).Single(80.5f).Byte(0x2E).Single(33).Byte(0x55).Byte(4).Byte(0x48).UInt32(MadePotion)
            .UInt32(MadePotion).Int32(3).UInt32(0)
            .UInt32(MadeSword).Int32(1).UInt32(1).UInt16(3).Byte(0x2A).UInt16(1).Byte(0x2F).Byte(5).Byte(0x5C).Fill(4)
            .UInt16(2).Byte(0x3D).Single(40).Byte(0x47);

        // The AI process from its lowest level to its highest, then what every actor has.
        player.Id(Topic).Fill(4).Fill(45).Fill(5).Fill(4)
            .Fill(11).Fill(51).Short(3).Fill(8).UInt16(1).Effect(Guard, 0).Fill(11).UInt16(2).Fill(8).Fill(5)
            .Fill(125).UInt16(1).Fill(13).Fill(1).Short(2).Fill(66)
            .Fill(7).UInt16(1).Fill(8).Fill(8).UInt16(1).Byte(0).Single(5).Fill(29);

        // The player's own values: animation, skill points, fame, the time played, the statistics page.
        player.Short(6).Fill(69).UInt32(31).Fill(12).UInt32(9).UInt32(2).Fill(4).UInt32(3_723_004).Fill(1)
            .UInts([.. Enumerable.Range(100, 34).Select(value => (uint)value)]).Fill(18).Byte(2).Fill(8).Fill(19)
            .Id(0).Id(Birthsign).Fill(13 * sizeof(uint))
            .UInt16(1).Id(World).Id(0).UInt16(1).Id(Cave).Byte(0).UInt16(0)
            .UInt16(1).Effect(MadePotion, 1)
            .Singles(Values(21, (0, 1.5f))).UInt32(2).Bytes(5, 0, 0, 0, 0, 0, 0, 0).Bytes(1, 0, 0, 0, 0, 0, 0, 2).Fill(96)
            .UInt16(1).Id(Topic).UInt16(2).Id(Quest).Bytes(10, 0).Id(Quest).Bytes(20, 2)
            .UInt32(2).Bytes("REHEFIDG"u8.ToArray())
            .Singles(Values(130, (0, -0.5f), (129, 0.25f))).Id(Race).Id(Hair).Id(Eyes).Single(0.75f).UInt32(0x00405A82).Byte(1)
            .ByteText("Testa").Id(CustomClass)
            .UInts([0, 4]).UInt32(2).UInts([13, 18, 26, 27, 28, 30, 31]).Fill(12).ByteText("Tester").ByteText("Tries things.")
            .Id(0);
        if (minorVersion > 0x7D)
        {
            player.Fill(5).Single(12.5f);
        }

        return player;
    }

    private static float[] Values(int count, params (int Index, float Value)[] set)
    {
        var values = new float[count];
        foreach (var (index, value) in set)
        {
            values[index] = value;
        }

        return values;
    }

    private static SaveWriter Phenotype() => new SaveWriter()
        .Property("FaceBaseMesh", "ObjectProperty", new SaveWriter().UnrealText("/Game/Test/SK_Head.SK_Head"))
        .Property("Beard", "ObjectProperty", new SaveWriter().UnrealText("None"))
        .Property("FaceMorphValuesMap", "MapProperty",
            new SaveWriter().Int32(0).Int32(2).UnrealText("NoseWidth").Single(0.25f).UnrealText("JawHeight").Single(-1),
            "NameProperty", "FloatProperty")
        .Property("HairColorsL", "MapProperty",
            new SaveWriter().Int32(0).Int32(1).UnrealText("EVFacialHairType::Hair").Singles(0.5f, 0.25f, 0, 1),
            "EnumProperty", "StructProperty");

    private static byte[] Picture()
    {
        using var picture = new MagickImage(MagickColors.Red, 8, 4) { Format = MagickFormat.Jpeg };
        return picture.ToByteArray();
    }

    private static SaveWriter Fill(this SaveWriter writer, int count) => writer.Bytes([.. Enumerable.Repeat(Filler, count)]);

    /// <summary>A block behind its uint16 length.</summary>
    private static SaveWriter Short(this SaveWriter writer, int length) => writer.UInt16((ushort)length).Fill(length);

    private static SaveWriter Long(this SaveWriter writer, long value) => writer.UInt32((uint)value).UInt32((uint)(value >> 32));

    private static SaveWriter Id(this SaveWriter writer, uint formId) => writer.UInt32((uint)Array.IndexOf(Records, formId));

    private static SaveWriter Effect(this SaveWriter writer, uint source, byte index)
    {
        writer.UInt16(12);
        return (source >= 0xFF000000 ? writer.UInt32(source) : writer.Id(source)).Byte(index).Fill(12);
    }

    private static SaveWriter ByteText(this SaveWriter writer, string text, bool endsWithZero = true)
    {
        writer.Byte((byte)(text.Length + (endsWithZero ? 1 : 0))).Bytes(Encoding.ASCII.GetBytes(text));
        return endsWithZero ? writer.Byte(0) : writer;
    }

    private static SaveWriter Zeroed(this SaveWriter writer, string text) => writer.Bytes(Encoding.ASCII.GetBytes(text)).Byte(0);

    private static SaveWriter Time(this SaveWriter writer, params ushort[] parts) => writer.UInt16(parts[0]).UInt16(parts[1])
        .UInt16(0).UInt16(parts[2]).UInt16(parts[3]).UInt16(parts[4]).UInt16(parts[5]).UInt16(250);

    private static SaveWriter Made(this SaveWriter writer, string type, uint formId, SaveWriter data) => writer
        .Bytes(Encoding.ASCII.GetBytes(type)).UInt32((uint)data.Length).UInt32(0).UInt32(formId).UInt32(0).Bytes(data.ToArray());

    private static SaveWriter Field(this SaveWriter writer, string name, SaveWriter data) =>
        writer.Bytes(Encoding.ASCII.GetBytes(name)).UInt16((ushort)data.Length).Bytes(data.ToArray());

    private static SaveWriter UnrealText(this SaveWriter writer, string text) => writer.Int32(text.Length + 1).Zeroed(text);

    /// <summary>The frame of an Unreal Engine save with one of the engine's format versions.</summary>
    private static SaveWriter Frame(this SaveWriter writer, string className) => writer.Bytes("GVAS"u8.ToArray()).Fill(22)
        .UnrealText("++UE5").UInt32(3).UInt32(1).Fill(20).UnrealText(className);

    private static SaveWriter Property(this SaveWriter writer, string name, string type, SaveWriter data, params string[] inner)
    {
        writer.UnrealText(name).UnrealText(type).Int32(data.Length).Int32(0);
        foreach (var text in inner)
        {
            writer.UnrealText(text);
        }

        return (type == "StructProperty" ? writer.Fill(16) : writer).Byte(0).Bytes(data.ToArray());
    }

    private static SaveWriter ByteArray(this SaveWriter writer, string name, byte[] bytes) =>
        writer.Property(name, "ArrayProperty", new SaveWriter().Int32(bytes.Length).Bytes(bytes), "ByteProperty");

    private static SaveWriter Part(this SaveWriter writer, string name, SaveWriter properties) => writer
        .Property("SaveDataName", "NameProperty", new SaveWriter().UnrealText(name))
        .ByteArray("SerializedData", properties.UnrealText("None").ToArray()).UnrealText("None");

    private static SaveWriter Typed(this SaveWriter writer, string key, string words) =>
        writer.UnrealText(key).UInt32(18).Byte(0xFF).UInt32(1).UnrealText(words);
}
