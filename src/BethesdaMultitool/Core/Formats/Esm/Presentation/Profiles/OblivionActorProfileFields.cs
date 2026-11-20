using System.Globalization;
using BethesdaMultitool.Core.Formats.Esm.Export.Support;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Decoding;
using static BethesdaMultitool.Core.Formats.Esm.Presentation.Profiles.DecodedTreeReader;

namespace BethesdaMultitool.Core.Formats.Esm.Presentation.Profiles;

/// <summary>
///     What the CREA and NPC_ profiles read for Oblivion (OB-ACTOR-SHOW, 2026-11-17). Until then an Oblivion
///     creature and NPC went through the New Vegas reading of the schema tree: a creature's type took New Vegas's
///     names (stored 2, Undead, read "Mutated Insect"), its attack damage a "Damage" label Oblivion's DATA does not
///     carry (so 0), its level and every NPC's level a "Level" label and a "Template Flags" field Oblivion's ACBS does
///     not have (so "(unknown)", and "Female: No" for every NPC), its aggression and confidence New Vegas's
///     four-value names ("Unknown (5)"), and Assistance and Mood rows were printed for fields Oblivion does not store;
///     an NPC's eyes, inventory, AI packages, skills, attributes and health were not shown. Every row here is a field
///     of Oblivion's own layout, as the generated Oblivion schema (OblivionSchema.g.cs, CREA and NPC_) names and
///     orders it:
///     <list type="bullet">
///         <item>
///             ACBS (16 bytes, both records): Flags u32 +0, Base spell points u16 +4, Fatigue u16 +6, Barter gold u16
///             +8, Level (offset) s16 +10, Calc min u16 +12, Calc max u16 +14. With flag bit 7, which xEdit names "PC
///             Level Offset", the number is shown as "Level Offset"; without it as "Level". That reading of the flag is
///             its name's, not read from Oblivion.exe. Calc min and max are shown as stored either way, as "Calc
///             Min" and "Calc Max" (xEdit's names); the app states no meaning for them.
///         </item>
///         <item>
///             AIDT (12 bytes, both records): Aggression, Confidence, Energy Level, Responsibility u8 +0..+3 (each the
///             number as stored), Buys/Sells and Services u32 +4 (flags, <see cref="ServiceNames" />), Teaches s8 +8
///             (<see cref="SkillNames" />), Maximum training level u8 +9. Teaches and the training level are shown only
///             when the Training service (bit 14) is set: in both masters every record without that bit stores 0 in
///             both, and 0 is the name of a skill.
///         </item>
///         <item>
///             CREA DATA (20 bytes): Type u8 +0 (<see cref="CreatureTypeNames" />), Combat, Magic and Stealth Skill
///             u8 +1..+3, Soul u8 +4 (<see cref="SoulNames" />), Health u16 +6, Attack Damage u16 +10, the eight
///             attributes u8 +12..+19. RNAM Attack reach u8, TNAM Turning Speed, BNAM Base Scale and WNAM Foot
///             Weight f32.
///         </item>
///         <item>
///             NPC_ DATA (33 bytes): the 21 skills u8 +0..+20, Health u16 +21, the eight attributes u8 +25..+32. HNAM
///             hair, LNAM hair length f32, ENAM eyes (an array of FormIDs; every ENAM of both masters is 4 bytes, one
///             eye), HCLR hair color.
///         </item>
///     </list>
///     Spells (SPLO) are an unsigned array of an opaque member in the schema (wbFormIDCkST), so the decoder keeps each
///     as a top-level raw node of its own signature; they are read little-endian, as DecodedTreeReader reads every raw
///     tail (both Oblivion masters BMT reads are little-endian, the Xbox 360 one included). Inventory (CNTO), factions
///     (SNAM) and AI packages (PKID) decode as the schema's "Items", "Factions" and "AI Packages" arrays; every node of
///     that label is read, so a run the record splits stays whole.
///     <para>
///         The enum and flag names are xEdit's (Sample/Reference_Code/TES5Edit/Core/wbDefinitionsTES4.pas: CREA lines
///         2077 to 2192, NPC_ lines 2955 to 3047, wbSkillEnum lines 1292 to 1317; wbDefinitionsCommon.pas:
///         wbSoulGemEnum lines 6801 to 6809, wbServiceFlags lines 6916 to 6942, the names for Oblivion), as the
///         generated schema carries those it inlines; nothing here was read from Oblivion.exe. A set bit with no name
///         prints as its own value in hex.
///     </para>
///     <para>
///         Coded rows (the type, the soul, the flags, the services, the skill taught) carry
///         <see cref="RecordDetailEntry.CodeMeaning" /> and <see cref="RecordDetailEntry.CodeText" />: the Records
///         panel shows the meaning and keeps the stored code under Advanced (PanelRowRules); `show` prints the
///         entry's Value ("Undead", "Lesser", "0x00100098 (Respawn, Auto-calc stats, PC Level Offset, Can Corpse
///         Check)").
///     </para>
/// </summary>
internal static class OblivionActorProfileFields
{
    /// <summary>CREA DATA Type 0 to 5, named as the Oblivion schema names them.</summary>
    internal static readonly string[] CreatureTypeNames =
        ["Creature", "Daedra", "Undead", "Humanoid", "Horse", "Giant"];

    /// <summary>CREA DATA Soul 0 to 5, xEdit's wbSoulGemEnum.</summary>
    internal static readonly string[] SoulNames = ["None", "Petty", "Lesser", "Common", "Greater", "Grand"];

    /// <summary>The 21 skills in DATA order, as the Oblivion schema labels NPC_ DATA; AIDT Teaches 0 to 20.</summary>
    internal static readonly string[] SkillNames =
    [
        "Armorer", "Athletics", "Blade", "Block", "Blunt", "Hand to Hand", "Heavy Armor", "Alchemy", "Alteration",
        "Conjuration", "Destruction", "Illusion", "Mysticism", "Restoration", "Acrobatics", "Light Armor", "Marksman",
        "Mercantile", "Security", "Sneak", "Speechcraft"
    ];

    /// <summary>The eight attributes in DATA order, as the Oblivion schema labels them.</summary>
    internal static readonly string[] AttributeNames =
        ["Strength", "Intelligence", "Willpower", "Agility", "Speed", "Endurance", "Personality", "Luck"];

    /// <summary>CREA ACBS Flags, the bits the Oblivion schema names.</summary>
    internal static readonly IReadOnlyDictionary<int, string> CreatureFlagNames = new Dictionary<int, string>
    {
        [0] = "Biped",
        [1] = "Essential",
        [2] = "Weapon & Shield",
        [3] = "Respawn",
        [4] = "Swims",
        [5] = "Flies",
        [6] = "Walks",
        [7] = "PC Level Offset",
        [9] = "No Low Level Processing",
        [11] = "No Blood Spray",
        [12] = "No Blood Decal",
        [15] = "No Head",
        [16] = "No Right Arm",
        [17] = "No Left Arm",
        [18] = "No Combat in Water",
        [19] = "No Shadow",
        [20] = "No Corpse Check"
    };

    /// <summary>NPC_ ACBS Flags, the bits the Oblivion schema names.</summary>
    internal static readonly IReadOnlyDictionary<int, string> NpcFlagNames = new Dictionary<int, string>
    {
        [0] = "Female",
        [1] = "Essential",
        [3] = "Respawn",
        [4] = "Auto-calc stats",
        [7] = "PC Level Offset",
        [9] = "No Low Level Processing",
        [13] = "No Rumors",
        [14] = "Summonable",
        [15] = "No Persuasion",
        [20] = "Can Corpse Check"
    };

    /// <summary>AIDT Buys/Sells and Services, xEdit's wbServiceFlags with the names it gives Oblivion.</summary>
    internal static readonly IReadOnlyDictionary<int, string> ServiceNames = new Dictionary<int, string>
    {
        [0] = "Weapons",
        [1] = "Armor",
        [2] = "Clothing",
        [3] = "Books",
        [4] = "Ingredients",
        [7] = "Lights",
        [8] = "Apparatus",
        [10] = "Miscellaneous",
        [11] = "Spells",
        [12] = "Magic Items",
        [13] = "Potions",
        [14] = "Training",
        [16] = "Recharge",
        [17] = "Repair"
    };

    private const long PcLevelOffsetBit = 0x80;
    private const long TrainingBit = 0x4000;

    /// <summary>The CREA view of one Oblivion creature: no row of a field Oblivion does not store.</summary>
    internal static RecordDetailModel Creature(
        uint formId, string? editorId, string? displayName, IReadOnlyList<DecodedNode> tree,
        FormIdResolver resolver)
    {
        var data = TopBySignature(tree, "DATA");
        var acbs = TopBySignature(tree, "ACBS");

        return RecordDetailHelpers.Model("CREA", formId, editorId, displayName,
        [
            RecordDetailHelpers.Section("Identity",
            [
                RecordDetailHelpers.Scalar("Form ID", $"0x{formId:X8}"),
                RecordDetailHelpers.Scalar("Editor ID", editorId ?? "(none)"),
                RecordDetailHelpers.Scalar("Name", displayName ?? "(none)"),
                CodedEntry("Type", Int(ChildByLabel(data, "Type")), CreatureTypeNames),
                .. LevelEntries(acbs),
                FlagsEntry("Actor Flags", Int(ChildByLabel(acbs, "Flags")), CreatureFlagNames)
            ]),
            RecordDetailHelpers.Section("Stats",
            [
                RecordDetailHelpers.Scalar("Health", Number(ChildByLabel(data, "Health"))),
                RecordDetailHelpers.Scalar("Attack Damage", Number(ChildByLabel(data, "Attack Damage"))),
                RecordDetailHelpers.Scalar("Combat Skill", Number(ChildByLabel(data, "Combat Skill"))),
                RecordDetailHelpers.Scalar("Magic Skill", Number(ChildByLabel(data, "Magic Skill"))),
                RecordDetailHelpers.Scalar("Stealth Skill", Number(ChildByLabel(data, "Stealth Skill"))),
                CodedEntry("Soul", Int(ChildByLabel(data, "Soul")), SoulNames),
                .. ConfigurationStats(acbs),
                RecordDetailHelpers.Scalar("Attack Reach", Number(TopBySignature(tree, "RNAM"))),
                RecordDetailHelpers.Scalar("Turning Speed", AsStored(Float(TopBySignature(tree, "TNAM")))),
                RecordDetailHelpers.Scalar("Base Scale", AsStored(Float(TopBySignature(tree, "BNAM")))),
                RecordDetailHelpers.Scalar("Foot Weight", AsStored(Float(TopBySignature(tree, "WNAM"))))
            ]),
            RecordDetailHelpers.ListSection("Attributes", NamedNumbers(data, AttributeNames)),
            Ai(tree),
            RecordDetailHelpers.Section("References",
            [
                .. References(tree, resolver),
                RecordDetailHelpers.Link("Inherits Sounds From", FormId(TopBySignature(tree, "CSCR")), resolver)
            ]),
            .. Carried(tree, resolver),
            RecordDetailHelpers.Section("Presentation",
            [
                RecordDetailHelpers.Scalar("Model", ModelPath(tree)),
                RecordDetailHelpers.Scalar("Blood Spray", Str(TopBySignature(tree, "NAM0"))),
                RecordDetailHelpers.Scalar("Blood Decal", Str(TopBySignature(tree, "NAM1")))
            ]),
            RecordDetailHelpers.ListSection("Model List", ModelList(tree))
        ]);
    }

    /// <summary>The NPC_ view of one Oblivion NPC: no row of a field Oblivion does not store.</summary>
    internal static RecordDetailModel Npc(
        uint formId, string? editorId, string? displayName, IReadOnlyList<DecodedNode> tree,
        FormIdResolver resolver)
    {
        var data = TopBySignature(tree, "DATA");
        var acbs = TopBySignature(tree, "ACBS");
        var flags = Int(ChildByLabel(acbs, "Flags"));

        return RecordDetailHelpers.Model("NPC_", formId, editorId, displayName,
        [
            RecordDetailHelpers.Section("Identity",
            [
                RecordDetailHelpers.Scalar("Form ID", $"0x{formId:X8}"),
                RecordDetailHelpers.Scalar("Editor ID", editorId ?? "(none)"),
                RecordDetailHelpers.Scalar("Name", displayName ?? "(none)"),
                RecordDetailHelpers.Link("Race", FormId(TopBySignature(tree, "RNAM")), resolver),
                RecordDetailHelpers.Link("Class", FormId(TopBySignature(tree, "CNAM")), resolver),
                RecordDetailHelpers.Scalar("Female", FemaleText(flags)),
                .. LevelEntries(acbs),
                FlagsEntry("Actor Flags", flags, NpcFlagNames)
            ]),
            RecordDetailHelpers.Section("Appearance",
            [
                RecordDetailHelpers.Link("Hair", FormId(TopBySignature(tree, "HNAM")), resolver),
                RecordDetailHelpers.Scalar("Hair Length", AsStored(Float(TopBySignature(tree, "LNAM")))),
                RecordDetailHelpers.Scalar("Hair Color", HairColor(TopBySignature(tree, "HCLR"))),
                RecordDetailHelpers.Link("Eyes", FormId(FirstChild(TopByLabel(tree, "Eyes"))),
                    resolver)
            ]),
            RecordDetailHelpers.Section("Stats",
            [
                RecordDetailHelpers.Scalar("Health", Number(ChildByLabel(data, "Health"))),
                .. ConfigurationStats(acbs)
            ]),
            RecordDetailHelpers.ListSection("Attributes", NamedNumbers(data, AttributeNames)),
            RecordDetailHelpers.ListSection("Skills", NamedNumbers(data, SkillNames)),
            Ai(tree),
            RecordDetailHelpers.Section("References", References(tree, resolver)),
            .. Carried(tree, resolver),
            RecordDetailHelpers.Section("Presentation", [RecordDetailHelpers.Scalar("Model", ModelPath(tree))])
        ]);
    }

    /// <summary>The name of a coded value 0 to n - 1, else "Unknown ({n})".</summary>
    internal static string CodeName(long value, IReadOnlyList<string> names)
    {
        return value >= 0 && value < names.Count
            ? names[(int)value]
            : "Unknown (" + value.ToString(CultureInfo.InvariantCulture) + ")";
    }

    /// <summary>
    ///     "0x{8 hex digits} ({names})": the set bits in ascending order, each its name or, unnamed, its own value
    ///     ("0x00000100"); "0x00000000" alone when no bit is set.
    /// </summary>
    internal static string FlagsText(long value, IReadOnlyDictionary<int, string> names)
    {
        var hex = Hex(value);
        return SetBitNames(value, names) is { } set ? $"{hex} ({set})" : hex;
    }

    // ACBS's level number by the PC Level Offset flag, then Calc min and max as stored, under xEdit's names in both
    // cases (no meaning is stated for them). No ACBS, no rows.
    private static RecordDetailEntry[] LevelEntries(DecodedNode? acbs)
    {
        var level = Int(ChildByLabel(acbs, "Level (offset)"));
        if (level is null)
        {
            return [];
        }

        var offset = ((Int(ChildByLabel(acbs, "Flags")) ?? 0) & PcLevelOffsetBit) != 0;
        return
        [
            RecordDetailHelpers.Scalar(offset ? "Level Offset" : "Level",
                level.Value.ToString(CultureInfo.InvariantCulture)),
            RecordDetailHelpers.Scalar("Calc Min", Number(ChildByLabel(acbs, "Calc min"))),
            RecordDetailHelpers.Scalar("Calc Max", Number(ChildByLabel(acbs, "Calc max")))
        ];
    }

    // The rest of ACBS, as stored.
    private static RecordDetailEntry[] ConfigurationStats(DecodedNode? acbs)
    {
        return
        [
            RecordDetailHelpers.Scalar("Base Spell Points", Number(ChildByLabel(acbs, "Base spell points"))),
            RecordDetailHelpers.Scalar("Fatigue", Number(ChildByLabel(acbs, "Fatigue"))),
            RecordDetailHelpers.Scalar("Barter Gold", Number(ChildByLabel(acbs, "Barter gold")))
        ];
    }

    // AIDT: the four numbers as stored, the services by name when any is set, and what is taught with the Training
    // service only.
    private static RecordDetailSection Ai(IReadOnlyList<DecodedNode> tree)
    {
        var aidt = TopBySignature(tree, "AIDT");
        var services = Int(ChildByLabel(aidt, "Buys/Sells and Services"));
        var trains = services is { } bits && (bits & TrainingBit) != 0;
        return RecordDetailHelpers.Section("AI",
        [
            RecordDetailHelpers.Scalar("Aggression", Number(ChildByLabel(aidt, "Aggression"))),
            RecordDetailHelpers.Scalar("Confidence", Number(ChildByLabel(aidt, "Confidence"))),
            RecordDetailHelpers.Scalar("Energy Level", Number(ChildByLabel(aidt, "Energy Level"))),
            RecordDetailHelpers.Scalar("Responsibility", Number(ChildByLabel(aidt, "Responsibility"))),
            services is { } set and not 0
                ? FlagsEntry("Buys/Sells and Services", set, ServiceNames)
                : RecordDetailHelpers.Scalar("Buys/Sells and Services", null),
            trains
                ? TeachesEntry(Int(ChildByLabel(aidt, "Teaches")))
                : RecordDetailHelpers.Scalar("Teaches", null),
            RecordDetailHelpers.Scalar("Maximum Training Level",
                trains ? Number(ChildByLabel(aidt, "Maximum training level")) : null)
        ]);
    }

    // Script (SCRI), Death Item (INAM) and Combat Style (ZNAM); an absent or zero reference gives no row.
    private static RecordDetailEntry[] References(IReadOnlyList<DecodedNode> tree, FormIdResolver resolver)
    {
        return
        [
            RecordDetailHelpers.Link("Script", FormId(TopBySignature(tree, "SCRI")), resolver),
            RecordDetailHelpers.Link("Death Item", FormId(TopBySignature(tree, "INAM")), resolver),
            RecordDetailHelpers.Link("Combat Style", FormId(TopBySignature(tree, "ZNAM")), resolver)
        ];
    }

    // What the actor carries and does: factions with their rank, spells, inventory with its count, AI packages.
    private static RecordDetailSection[] Carried(IReadOnlyList<DecodedNode> tree, FormIdResolver resolver)
    {
        var factions = new List<RecordDetailListItem>();
        foreach (var element in Elements(tree, "Factions"))
        {
            if (Reference(ChildByLabel(element, "Faction")) is { } faction)
            {
                factions.Add(Counted(faction, "Rank ", Int(ChildByLabel(element, "Rank")), resolver));
            }
        }

        var spells = new List<RecordDetailListItem>();
        foreach (var node in AllTopBySignature(tree, "SPLO"))
        {
            if (ReadU32(Bytes(node), 0) is { } spell)
            {
                spells.Add(RecordDetailHelpers.ListLinkItem(spell, resolver));
            }
        }

        var inventory = new List<RecordDetailListItem>();
        foreach (var element in Elements(tree, "Items"))
        {
            if (Reference(ChildByLabel(element, "Item")) is { } item)
            {
                inventory.Add(Counted(item, "x", Int(ChildByLabel(element, "Count")), resolver));
            }
        }

        var packages = new List<RecordDetailListItem>();
        foreach (var element in Elements(tree, "AI Packages"))
        {
            if (Reference(element) is { } package)
            {
                packages.Add(RecordDetailHelpers.ListLinkItem(package, resolver));
            }
        }

        return
        [
            RecordDetailHelpers.ListSection("Factions", factions),
            RecordDetailHelpers.ListSection("Spells", spells),
            RecordDetailHelpers.ListSection("Inventory", inventory),
            RecordDetailHelpers.ListSection("AI Packages", packages)
        ];
    }

    // A linked list item labeled by the target's name, its value the prefix and the stored number ("Rank 0", "x1").
    private static RecordDetailListItem Counted(uint formId, string prefix, long? number, FormIdResolver resolver)
    {
        return new RecordDetailListItem
        {
            Label = resolver.GetBestNameWithRefChain(formId) ?? $"0x{formId:X8}",
            Value = prefix + (number?.ToString(CultureInfo.InvariantCulture) ?? "?"),
            LinkedFormId = formId
        };
    }

    // The children of every top-level node with the label (an array the record splits decodes as two nodes).
    private static IEnumerable<DecodedNode> Elements(IReadOnlyList<DecodedNode> tree, string label)
    {
        return tree.Where(node => node.Label == label).SelectMany(node => node.Children);
    }

    // A decoded FormID as stored, zero included (the decoder boxes a FormID as uint).
    private static uint? Reference(DecodedNode? node)
    {
        return node?.RawValue as uint?;
    }

    // DATA's bytes by the schema's labels, in the given order: "Strength 50", ...
    private static List<RecordDetailListItem> NamedNumbers(DecodedNode? data, IReadOnlyList<string> names)
    {
        var items = new List<RecordDetailListItem>();
        foreach (var name in names)
        {
            if (Number(ChildByLabel(data, name)) is { } value)
            {
                items.Add(new RecordDetailListItem { Label = name, Value = value });
            }
        }

        return items;
    }

    // The path of the record's Model group (its MODL child).
    private static string? ModelPath(IReadOnlyList<DecodedNode> tree)
    {
        foreach (var node in tree)
        {
            if (node.Signature == "MODL" && Str(node) is { Length: > 0 } top)
            {
                return top;
            }

            if (node.Children.FirstOrDefault(child => child.Signature == "MODL") is { } child &&
                Str(child) is { Length: > 0 } path)
            {
                return path;
            }
        }

        return null;
    }

    // NIFZ: one subrecord of NUL-separated file names, decoded as one string; each name is an item.
    private static List<RecordDetailListItem> ModelList(IReadOnlyList<DecodedNode> tree)
    {
        return Elements(tree, "Model List")
            .Select(Str)
            .Where(text => text is not null)
            .SelectMany(text => text!.Split('\0', StringSplitOptions.RemoveEmptyEntries))
            .Select(name => new RecordDetailListItem { Label = name })
            .ToList();
    }

    // HCLR red, green and blue as "#RRGGBB (r, g, b)", black included.
    private static string? HairColor(DecodedNode? hclr)
    {
        if (Int(ChildByLabel(hclr, "Red")) is not { } r ||
            Int(ChildByLabel(hclr, "Green")) is not { } g ||
            Int(ChildByLabel(hclr, "Blue")) is not { } b)
        {
            return null;
        }

        return FormattableString.Invariant($"#{r:X2}{g:X2}{b:X2} ({r}, {g}, {b})");
    }

    // The NPC's sex from ACBS flag bit 0 (Female); no row when the record has no ACBS.
    private static string? FemaleText(long? flags)
    {
        if (flags is not { } bits)
        {
            return null;
        }

        return (bits & 1) != 0 ? "Yes" : "No";
    }

    private static DecodedNode? FirstChild(DecodedNode? node)
    {
        return node is { Children.Count: > 0 } ? node.Children[0] : null;
    }

    // A coded number by name; the panel shows the name and keeps the stored number under Advanced. A number with no
    // name is not marked as coded: its text "Unknown (n)" already is the number.
    private static RecordDetailEntry CodedEntry(string label, long? value, string[] names)
    {
        if (value is not { } code)
        {
            return RecordDetailHelpers.Scalar(label, null);
        }

        var name = CodeName(code, names);
        var entry = RecordDetailHelpers.Scalar(label, name);
        return code >= 0 && code < names.Length
            ? entry with { CodeMeaning = name, CodeText = code.ToString(CultureInfo.InvariantCulture) }
            : entry;
    }

    // AIDT Teaches: -1 "None" (xEdit's name), 0 to 20 the skill, else "Unknown (n)".
    private static RecordDetailEntry TeachesEntry(long? value)
    {
        if (value == -1)
        {
            return RecordDetailHelpers.Scalar("Teaches", "None") with { CodeMeaning = "None", CodeText = "-1" };
        }

        return CodedEntry("Teaches", value, SkillNames);
    }

    // FlagsText for `show`; the panel shows the names and keeps the hex under Advanced. A zero value is hex only (the
    // panel moves a hex-only Flags row to Advanced on its own).
    private static RecordDetailEntry FlagsEntry(string label, long? value, IReadOnlyDictionary<int, string> names)
    {
        if (value is not { } bits)
        {
            return RecordDetailHelpers.Scalar(label, null);
        }

        var set = SetBitNames(bits, names);
        return set is null
            ? RecordDetailHelpers.Scalar(label, Hex(bits))
            : RecordDetailHelpers.Scalar(label, FlagsText(bits, names)) with
            {
                CodeMeaning = set,
                CodeText = Hex(bits)
            };
    }

    // The set bits in ascending order, each its name or its own value in hex, joined by ", "; null when none is set.
    private static string? SetBitNames(long value, IReadOnlyDictionary<int, string> names)
    {
        var bits = new List<string>();
        for (var bit = 0; bit < 32; bit++)
        {
            if ((value & (1L << bit)) != 0)
            {
                bits.Add(names.TryGetValue(bit, out var name) ? name : Hex(1L << bit));
            }
        }

        return bits.Count == 0 ? null : string.Join(", ", bits);
    }

    private static string Hex(long value)
    {
        return "0x" + value.ToString("X8", CultureInfo.InvariantCulture);
    }

    private static string? Number(DecodedNode? node)
    {
        return Int(node)?.ToString(CultureInfo.InvariantCulture);
    }

    // A float as stored: the shortest text that reads back to the same float, with ".0" on a whole number (9.0, 1.3,
    // 0.58), never rounded to a fixed number of decimals. The Oblivion world-object views print their floats by this
    // rule too (OblivionWorldObjectFields, OB-WORLDOBJ-SHOW).
    internal static string? AsStored(float? value)
    {
        if (value is not { } number)
        {
            return null;
        }

        var text = number.ToString(CultureInfo.InvariantCulture);
        return text.All(c => char.IsAsciiDigit(c) || c == '-') ? text + ".0" : text;
    }
}
