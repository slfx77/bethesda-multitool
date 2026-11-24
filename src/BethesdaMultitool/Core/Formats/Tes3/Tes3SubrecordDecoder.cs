using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using BethesdaMultitool.Core.Utils;

namespace BethesdaMultitool.Core.Formats.Tes3;

/// <summary>
///     Decodes a single TES3 (Morrowind) subrecord into named, typed fields. Coverage spans all the
///     standard record types: the common cross-type subrecords (strings, references, simple scalars)
///     plus the bespoke fixed structs (WPDT, NPDT, AODT, LHDT, SPDT, ENAM effects, CELL/LAND headers,
///     …). Subrecords without a specific layout fall back to an honest generic decode (int + float +
///     hex for 4-byte values, string when printable, hex preview otherwise) so no field shows blank
///     and nothing is presented with a fabricated meaning.
///     <para>
///         Layouts follow the openMW / UESP TES3 documentation. Morrowind references are by string
///         editor-id, not FormID, so reference fields decode to their target string, not a number.
///     </para>
/// </summary>
internal static class Tes3SubrecordDecoder
{
    public static IReadOnlyList<Field> Decode(string recordType, string sig, ReadOnlySpan<byte> data)
    {
        var c = new Tes3Cursor(data);

        switch (sig)
        {
            // ---- Cross-type string / reference subrecords -------------------------------------
            case "MODL":
                return One("Model", c.ReadRemainingString());
            case "TEXT":
                return One(recordType == "BOOK" ? "Text" : "Path", c.ReadRemainingString());
            case "DESC":
                return One("Description", c.ReadRemainingString());
            case "SCRI":
                return One("Script", c.ReadRemainingString());
            case "NAME" when recordType == "INFO" && data.Length > 0:
                // An INFO's NAME is its response text (Tes3RecordParser keeps it in the table as well as the
                // name preview). Read as text whatever its bytes: the generic fallback below showed a response
                // with a byte above 0x7E or a line break as hex, and one of 4 bytes or fewer as numbers.
                return One("value", c.ReadRemainingString());
            case "SCTX" when recordType == "SCPT":
                // Script source is intentionally multiline. The generic printable-text fallback
                // rejects CR/LF control bytes and used to reduce valid source to a hex preview.
                return One("Script Source", DecodeScriptSource(data));
            case "ITEX" or "ICON":
                return One("Icon", c.ReadRemainingString());
            case "RGNN":
                return One("Region", c.ReadRemainingString());
            case "RNAM" when recordType == "FACT":
                return One("RankName", c.ReadRemainingString());
            case "RNAM":
                return One("Race", c.ReadRemainingString());
            case "CNAM" when recordType is "NPC_" or "INFO":
                return One("Class", c.ReadRemainingString());
            case "CNAM" when recordType == "CELL":
                return One("Region", c.ReadRemainingString());
            case "CNAM" when recordType == "REGN" && data.Length >= 4:
                // REGN map color, a packed 0x00BBGGRR word. esmtool prints it as the raw decimal value.
                return One("MapColor", c.ReadUInt32());
            case "ANAM" when recordType == "NPC_":
                return One("Faction", c.ReadRemainingString());
            case "ANAM" when recordType == "DOOR":
                return One("CloseSound", c.ReadRemainingString());
            case "BNAM" when recordType is "NPC_" or "CREA":
                return One("Head", c.ReadRemainingString());
            case "BNAM" when recordType == "INFO":
                return One("ResultScript", c.ReadRemainingString());
            case "BNAM" when recordType == "REGN":
                return One("SleepCreature", c.ReadRemainingString());
            case "KNAM" when recordType is "NPC_" or "CREA":
                return One("Hair", c.ReadRemainingString());
            case "SNAM" when recordType == "DOOR":
                return One("OpenSound", c.ReadRemainingString());
            case "NPCS":
                return One("Spell", c.ReadFixedString(32));
            case "TNAM" when recordType == "BSGN":
                return One("Texture", c.ReadRemainingString());

            // ---- Game settings / globals ------------------------------------------------------
            case "STRV":
                return One("Value", c.ReadRemainingString());
            case "INTV" when recordType == "GMST":
                return One("Value", c.ReadInt32());
            case "FLTV" when recordType is "GMST" or "GLOB":
                return One("Value", c.ReadFloat());
            case "FNAM" when recordType == "GLOB":
                return One("Type", c.ReadFixedString(1));
            case "FNAM" when recordType == "BODY":
                // The skin race (wbDefinitionsTES3.pas line 980); Tes3DefinitionReader no longer takes it as the
                // BODY's name.
                return One("SkinRace", c.ReadRemainingString());
            case "FNAM" when recordType == "SOUN":
                // The sound's file (wbDefinitionsTES3.pas line 2315); Tes3DefinitionReader no longer takes it as the
                // SOUN's name.
                return One("SoundFilename", c.ReadRemainingString());

            // ---- Per-type fixed structs -------------------------------------------------------
            case "WPDT":
                return DecodeWeapon(ref c);
            case "AODT":
                return DecodeArmor(ref c);
            case "CTDT":
                return DecodeClothing(ref c);
            case "LHDT":
                return DecodeLight(ref c);
            case "MCDT":
                return Struct(ref c, ("Weight", T.Float), ("Value", T.Int), ("Unknown", T.Int));
            case "BKDT":
                return Struct(ref c, ("Weight", T.Float), ("Value", T.Int), ("Scroll", T.Int),
                    ("Skill", T.Int), ("EnchantPts", T.Int));
            case "ALDT":
                return Struct(ref c, ("Weight", T.Float), ("Value", T.Int), ("AutoCalc", T.Int));
            case "IRDT":
                return DecodeIngredient(ref c);
            case "RIDT" or "PBDT" or "LKDT":
                return Struct(ref c, ("Weight", T.Float), ("Value", T.Int), ("Quality", T.Float), ("Uses", T.Int));
            case "AADT":
                return Struct(ref c, ("Type", T.Int), ("Quality", T.Float), ("Weight", T.Float), ("Value", T.Int));
            case "CNDT" when recordType == "CONT":
                return One("Weight", c.ReadFloat());
            case "SPDT":
                return Struct(ref c, ("Type", T.Int), ("Cost", T.Int), ("Flags", T.Flag));
            case "ENDT":
                return Struct(ref c, ("Type", T.Int), ("Cost", T.Int), ("Charge", T.Int), ("Flags", T.Flag));
            case "ENAM" when recordType is "SPEL" or "ENCH" or "ALCH":
                return DecodeEffect(ref c);
            case "ENAM":
                return One("Enchantment", c.ReadFixedString(32));
            case "NPCO":
                return Struct(ref c, ("Count", T.Int), ("Item", T.Str32));
            case "AIDT":
                return DecodeAiData(ref c);
            case "NPDT" when recordType == "CREA":
                return DecodeCreatureData(ref c);
            case "NPDT":
                return data.Length >= 52 ? DecodeNpcFull(ref c) : DecodeNpcAutoCalc(ref c);
            case "BYDT":
                return Struct(ref c, ("Part", T.Byte), ("Vampire", T.Byte), ("Flags", T.Flag1), ("Type", T.Byte));
            case "SKDT":
                return DecodeSkill(ref c);
            case "MEDT":
                return DecodeMagicEffect(ref c);
            case "CLDT":
                return DecodeClass(ref c);
            case "FLAG" when data.Length == 4:
                return One("Flags", Flag(c.ReadUInt32()));

            // ---- World / cell -----------------------------------------------------------------
            case "DATA" when recordType == "CELL":
                return Struct(ref c, ("Flags", T.Flag), ("GridX", T.Int), ("GridY", T.Int));
            case "DATA" when recordType == "DIAL" && data.Length == 1:
                return One("DialogueType", DialogueType(c.ReadByte()));
            case "DATA" when recordType == "SOUN" && data.Length == 3:
                return Struct(ref c, ("Volume", T.Byte), ("MinRange", T.Byte), ("MaxRange", T.Byte));
            case "DATA" when recordType == "LTEX":
                return One("Texture", c.ReadRemainingString());
            case "DATA" when recordType == "INFO":
                return DecodeInfoData(ref c);
            case "DATA" when recordType == "PGRD":
                return Struct(ref c, ("GridX", T.Int), ("GridY", T.Int), ("Granularity", T.Short), ("Points", T.Short));
            case "AMBI" when recordType == "CELL":
                return Struct(ref c, ("Ambient", T.Flag), ("Sunlight", T.Flag), ("Fog", T.Flag),
                    ("FogDensity", T.Float));
            case "WHGT" when recordType == "CELL":
                return One("WaterHeight", c.ReadFloat());
            case "NAM0" when recordType == "CELL":
                return One("RefCount", c.ReadInt32());
            case "WEAT" when recordType == "REGN":
                return DecodeRegionWeather(data);
            case "INTV" when recordType == "LAND":
                return Struct(ref c, ("GridX", T.Int), ("GridY", T.Int));
            case "INTV" when recordType == "LTEX":
                return One("Index", c.ReadInt32());

            // ---- Indices / counts -------------------------------------------------------------
            case "INDX" when recordType is "SKIL" or "MGEF":
                return One("Index", c.ReadInt32());
            case "INDX" when recordType is "ARMO" or "CLOT":
                return One("BodyPart", c.ReadByte());
            case "INDX":
                return One("Index", data.Length >= 4 ? c.ReadInt32() : c.ReadByte());
            case "NNAM" when data.Length == 1:
                return One("ChanceNone", c.ReadByte());
            case "INAM" when recordType is "LEVI" or "LEVC":
                return One("Item", c.ReadFixedString(32));
            case "CNAM" when recordType is "LEVC":
                return One("Creature", c.ReadFixedString(32));
        }

        return DecodeGeneric(data);
    }

    // ===================================================================================
    // Struct decoders (layouts per openMW / UESP)
    // ===================================================================================

    private static List<Field> DecodeWeapon(ref Tes3Cursor c)
    {
        return
        [
            new Field("Weight", c.ReadFloat()), new Field("Value", c.ReadInt32()), new Field("Type", c.ReadInt16()),
            new Field("Health", c.ReadUInt16()), new Field("Speed", c.ReadFloat()), new Field("Reach", c.ReadFloat()),
            new Field("EnchantPts", c.ReadUInt16()),
            new Field("ChopMin", c.ReadByte()), new Field("ChopMax", c.ReadByte()),
            new Field("SlashMin", c.ReadByte()), new Field("SlashMax", c.ReadByte()),
            new Field("ThrustMin", c.ReadByte()), new Field("ThrustMax", c.ReadByte()),
            new Field("Flags", Flag(c.ReadUInt32()))
        ];
    }

    private static List<Field> DecodeArmor(ref Tes3Cursor c)
    {
        return
        [
            new Field("Type", c.ReadInt32()), new Field("Weight", c.ReadFloat()), new Field("Value", c.ReadInt32()),
            new Field("Health", c.ReadInt32()), new Field("EnchantPts", c.ReadInt32()),
            new Field("Armour", c.ReadInt32())
        ];
    }

    private static List<Field> DecodeClothing(ref Tes3Cursor c)
    {
        return
        [
            new Field("Type", c.ReadInt32()), new Field("Weight", c.ReadFloat()), new Field("Value", c.ReadInt16()),
            new Field("EnchantPts", c.ReadInt16())
        ];
    }

    private static List<Field> DecodeLight(ref Tes3Cursor c)
    {
        return
        [
            new Field("Weight", c.ReadFloat()), new Field("Value", c.ReadInt32()), new Field("Time", c.ReadInt32()),
            new Field("Radius", c.ReadInt32()), new Field("Color", Flag(c.ReadUInt32())),
            new Field("Flags", Flag(c.ReadUInt32()))
        ];
    }

    private static List<Field> DecodeIngredient(ref Tes3Cursor c)
    {
        return
        [
            new Field("Weight", c.ReadFloat()), new Field("Value", c.ReadInt32()),
            new Field("Effect1", c.ReadInt32()), new Field("Effect2", c.ReadInt32()),
            new Field("Effect3", c.ReadInt32()), new Field("Effect4", c.ReadInt32()),
            new Field("Skill1", c.ReadInt32()), new Field("Skill2", c.ReadInt32()),
            new Field("Skill3", c.ReadInt32()), new Field("Skill4", c.ReadInt32()),
            new Field("Attribute1", c.ReadInt32()), new Field("Attribute2", c.ReadInt32()),
            new Field("Attribute3", c.ReadInt32()), new Field("Attribute4", c.ReadInt32())
        ];
    }

    private static List<Field> DecodeEffect(ref Tes3Cursor c)
    {
        return
        [
            new Field("Effect", c.ReadInt16()), new Field("Skill", c.ReadInt8()), new Field("Attribute", c.ReadInt8()),
            new Field("Range", c.ReadInt32()), new Field("Area", c.ReadInt32()), new Field("Duration", c.ReadInt32()),
            new Field("MagMin", c.ReadInt32()), new Field("MagMax", c.ReadInt32())
        ];
    }

    private static List<Field> DecodeAiData(ref Tes3Cursor c)
    {
        // AIDT (12 bytes): Hello + 7 single-byte fields, then a 4-byte Services flags word.
        var fields = new List<Field>
        {
            new("Hello", (int)c.ReadByte()), new("Unknown1", (int)c.ReadByte()),
            new("Fight", (int)c.ReadByte()), new("Flee", (int)c.ReadByte()),
            new("Alarm", (int)c.ReadByte())
        };
        c.Skip(3); // unknown padding
        fields.Add(new Field("Services", Flag(c.ReadUInt32())));
        return fields;
    }

    private static List<Field> DecodeNpcFull(ref Tes3Cursor c)
    {
        var f = new List<Field>
        {
            new("Level", (int)c.ReadInt16()),
            new("Strength", (int)c.ReadByte()), new("Intelligence", (int)c.ReadByte()),
            new("Willpower", (int)c.ReadByte()), new("Agility", (int)c.ReadByte()),
            new("Speed", (int)c.ReadByte()), new("Endurance", (int)c.ReadByte()),
            new("Personality", (int)c.ReadByte()), new("Luck", (int)c.ReadByte())
        };
        c.Skip(27); // 27 skill values (indexed by skill id; omitted for brevity)
        // NPDT byte 37 is an unknown padding byte, NOT reputation. Reputation sits at byte 45, after
        // Health/Magicka/Fatigue/Disposition — there is no per-NPC FactionID in NPDT (faction is the
        // ANAM subrecord). The old layout read byte 37 as Reputation (always 0) and byte 45 as a
        // phantom "FactionID"; Disposition/Rank/Gold still landed correctly by coincidence. Verified
        // against OpenMW esmtool (tier-2 harness): e.g. athyn sarethi rep 18, bolvyn venim rep 20.
        c.Skip(1); // byte 37: Unknown1
        f.Add(new Field("Health", (int)c.ReadInt16()));
        f.Add(new Field("Magicka", (int)c.ReadInt16()));
        f.Add(new Field("Fatigue", (int)c.ReadInt16()));
        f.Add(new Field("Disposition", (int)c.ReadByte()));
        f.Add(new Field("Reputation", (int)c.ReadByte()));
        f.Add(new Field("Rank", (int)c.ReadByte()));
        c.Skip(1); // byte 47: Unknown2
        f.Add(new Field("Gold", c.ReadInt32()));
        return f;
    }

    private static List<Field> DecodeNpcAutoCalc(ref Tes3Cursor c)
    {
        var f = new List<Field>
        {
            new("Level", (int)c.ReadInt16()), new("Disposition", (int)c.ReadByte()),
            new("Reputation", (int)c.ReadByte()), new("Rank", (int)c.ReadByte())
        };
        c.Skip(3); // unknown
        f.Add(new Field("Gold", c.ReadInt32()));
        return f;
    }

    private static List<Field> DecodeCreatureData(ref Tes3Cursor c)
    {
        var f = new List<Field>
        {
            new("Type", c.ReadInt32()), new("Level", c.ReadInt32()),
            new("Strength", c.ReadInt32()), new("Intelligence", c.ReadInt32()),
            new("Willpower", c.ReadInt32()), new("Agility", c.ReadInt32()),
            new("Speed", c.ReadInt32()), new("Endurance", c.ReadInt32()),
            new("Personality", c.ReadInt32()), new("Luck", c.ReadInt32()),
            new("Health", c.ReadInt32()), new("Magicka", c.ReadInt32()),
            new("Fatigue", c.ReadInt32()), new("Soul", c.ReadInt32()),
            new("Combat", c.ReadInt32()), new("Magic", c.ReadInt32()),
            new("Stealth", c.ReadInt32())
        };
        for (var i = 1; i <= 3; i++)
        {
            f.Add(new Field($"AttackMin{i}", c.ReadInt32()));
            f.Add(new Field($"AttackMax{i}", c.ReadInt32()));
        }

        f.Add(new Field("Gold", c.ReadInt32()));
        return f;
    }

    private static List<Field> DecodeSkill(ref Tes3Cursor c)
    {
        return
        [
            new Field("Attribute", c.ReadInt32()), new Field("Specialization", c.ReadInt32()),
            new Field("UseValue1", c.ReadFloat()), new Field("UseValue2", c.ReadFloat()),
            new Field("UseValue3", c.ReadFloat()), new Field("UseValue4", c.ReadFloat())
        ];
    }

    private static List<Field> DecodeMagicEffect(ref Tes3Cursor c)
    {
        return
        [
            new Field("School", c.ReadInt32()), new Field("BaseCost", c.ReadFloat()),
            new Field("Flags", Flag(c.ReadUInt32())),
            new Field("Red", c.ReadInt32()), new Field("Green", c.ReadInt32()), new Field("Blue", c.ReadInt32()),
            new Field("SpeedX", c.ReadFloat()), new Field("SizeX", c.ReadFloat()), new Field("SizeCap", c.ReadFloat())
        ];
    }

    private static List<Field> DecodeClass(ref Tes3Cursor c)
    {
        var fields = new List<Field>
        {
            new("Attribute1", c.ReadInt32()), new("Attribute2", c.ReadInt32()),
            new("Specialization", c.ReadInt32())
        };
        for (var i = 0; i < 5; i++)
        {
            fields.Add(new Field($"MinorSkill{i + 1}", c.ReadInt32()));
            fields.Add(new Field($"MajorSkill{i + 1}", c.ReadInt32()));
        }

        fields.Add(new Field("Playable", c.ReadInt32()));
        fields.Add(new Field("Services", Flag(c.ReadUInt32())));
        return fields;
    }

    // REGN WEAT: one chance byte per weather type. The base game ships 8 (Clear..Blight); Bloodmoon
    // appends Snow + Blizzard (10). Names/order match the UESP TES3 layout (and esmtool's dump labels).
    private static List<Field> DecodeRegionWeather(ReadOnlySpan<byte> data)
    {
        string[] names =
            ["Clear", "Cloudy", "Fog", "Overcast", "Rain", "Thunder", "Ash", "Blight", "Snow", "Blizzard"];
        var fields = new List<Field>(Math.Min(names.Length, data.Length));
        for (var i = 0; i < names.Length && i < data.Length; i++)
        {
            fields.Add(new Field(names[i], (int)data[i]));
        }

        return fields;
    }

    private static List<Field> DecodeInfoData(ref Tes3Cursor c)
    {
        return
        [
            new Field("Unknown", c.ReadInt32()), new Field("Disposition", c.ReadInt32()),
            new Field("Rank", c.ReadByte()), new Field("Gender", c.ReadByte()),
            new Field("PCRank", c.ReadByte()), new Field("Unknown2", c.ReadByte())
        ];
    }

    // ===================================================================================
    // Generic fallback + helpers
    // ===================================================================================

    private static List<Field> DecodeGeneric(ReadOnlySpan<byte> data)
    {
        if (data.Length == 0)
        {
            return One("value", "(empty)");
        }

        // A 4-byte value is ambiguous (int vs float vs flags) without a layout — present all readings.
        if (data.Length == 4)
        {
            var i = BinaryPrimitives.ReadInt32LittleEndian(data);
            var f = BinaryPrimitives.ReadSingleLittleEndian(data);
            var u = unchecked((uint)i);
            return One("value", $"int={i}  float={f:F4}  0x{u:X8}");
        }

        if (data.Length == 2)
        {
            return One("value", (int)BinaryPrimitives.ReadInt16LittleEndian(data));
        }

        if (data.Length == 1)
        {
            return One("value", (int)data[0]);
        }

        // Printable text (NUL-terminated names/paths) → string; otherwise a hex preview.
        if (IsMostlyPrintable(data))
        {
            var c = new Tes3Cursor(data);
            return One("value", c.ReadRemainingString());
        }

        return One("bytes", HexPreview(data));
    }

    private static string DecodeScriptSource(ReadOnlySpan<byte> data)
    {
        // Strip storage terminators, but preserve authored trailing line breaks/indentation. The
        // general TES3 string cursor trims trailing whitespace, which is appropriate for fixed-width
        // names but would subtly rewrite source text. Decoded as the cursor decodes (Windows-1252).
        while (!data.IsEmpty && data[^1] == 0)
        {
            data = data[..^1];
        }

        return EsmStringUtils.DecodeGameText(data);
    }

    private static bool IsMostlyPrintable(ReadOnlySpan<byte> data)
    {
        // Treat as text only when every byte up to the first NUL is printable ASCII (binary structs
        // routinely start with small ints whose low bytes are control chars — those must fall to hex).
        var considered = 0;
        foreach (var b in data)
        {
            if (b == 0)
            {
                break; // NUL-terminated C string
            }

            if (b is < 0x20 or >= 0x7F)
            {
                return false;
            }

            considered++;
        }

        return considered >= 2;
    }

    private static string HexPreview(ReadOnlySpan<byte> data)
    {
        const int max = 32;
        var take = Math.Min(max, data.Length);
        var sb = new StringBuilder(take * 3 + 16);
        for (var i = 0; i < take; i++)
        {
            sb.Append(data[i].ToString("X2", CultureInfo.InvariantCulture));
            sb.Append(' ');
        }

        if (data.Length > max)
        {
            sb.Append("… (").Append(data.Length).Append(" bytes)");
        }

        return sb.ToString().TrimEnd();
    }

    private static string Flag(uint value)
    {
        return $"0x{value:X8}";
    }

    private static string DialogueType(byte b)
    {
        return b switch
        {
            0 => "Topic", 1 => "Voice", 2 => "Greeting", 3 => "Persuasion", 4 => "Journal",
            _ => $"Unknown({b})"
        };
    }

    private static List<Field> One(string name, object? value)
    {
        return [new Field(name, value)];
    }

    // Sequentially read a small fixed struct from a field-type list (keeps the common cases terse).
    private static List<Field> Struct(ref Tes3Cursor c, params (string Name, T Type)[] layout)
    {
        var fields = new List<Field>(layout.Length);
        foreach (var (name, type) in layout)
        {
            object? value = type switch
            {
                T.Int => c.ReadInt32(),
                T.Short => (int)c.ReadInt16(),
                T.Byte => (int)c.ReadByte(),
                T.Float => c.ReadFloat(),
                T.Flag => Flag(c.ReadUInt32()),
                T.Flag1 => $"0x{c.ReadByte():X2}",
                T.Str32 => c.ReadFixedString(32),
                _ => null
            };
            fields.Add(new Field(name, value));
        }

        return fields;
    }

    /// <summary>One decoded field: a display name and its typed value (string / int / float / formatted flag).</summary>
    internal readonly record struct Field(string Name, object? Value);

    private enum T
    {
        Int,
        Short,
        Byte,
        Float,
        Flag,
        Flag1,
        Str32
    }
}
