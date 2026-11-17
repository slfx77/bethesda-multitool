using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Decoding;
using BethesdaMultitool.Core.Formats.Tes3;
using static BethesdaMultitool.Tests.Core.Formats.Tes3.Tes3Bytes;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Npc.Morrowind;

/// <summary>
///     Synthetic Morrowind records for the composer tests. Every record is built from stored subrecord bytes laid out
///     as xEdit's TES3 definitions say and read by the committed <see cref="Tes3RecordDataReader" />, so the reader
///     and the composer are exercised together. <see cref="Standard" /> holds the races Dark Elf (flags 1) and
///     Argonian (flags 3); the Dark Elf male skin parts 2 to 12 (one "Skins" model shared by parts 3, 5 and 9, as on
///     retail), the Dark Elf female ones except part 7 (the forearm, as the Argonian woman lacks it on retail), the
///     Argonian male ones 2 to 12 and 14 (the tail); one ".1st" hand per race, defined AFTER the real hand so a
///     selection that keeps it would pick it (the higher FormID); heads and hairs; the clothing "shirt", "pants",
///     "robe", "shoes", the armor "cuirass", "boots", "pauldron_l", their BODY parts, and the leveled list "random
///     helmet", the weapon "sword" and the light "torch". FormIDs count up from 0x100 in definition order.
/// </summary>
internal sealed class MorrowindActorFixtures
{
    internal const string DarkElf = "Dark Elf";
    internal const string Argonian = "Argonian";
    internal const string DarkElfMaleSkins = @"b\B_N_Dark Elf_M_Skins.NIF";
    internal const string DarkElfMaleHead = "b_n_dark elf_m_head_01";
    internal const string DarkElfMaleHair = "b_n_dark elf_m_hair_01";
    internal const string DarkElfMaleOtherHair = "b_n_dark elf_m_hair_02";
    internal const string DarkElfFemaleHead = "b_n_dark elf_f_head_01";
    internal const string DarkElfFemaleHair = "b_n_dark elf_f_hair_01";
    internal const string ArgonianMaleHead = "b_n_argonian_m_head_01";
    internal const string ArgonianMaleHair = "b_n_argonian_m_hair_01";

    /// <summary>The skin part names by BODY part 2..12 (index 0 is part 2), as the retail ids spell them.</summary>
    private static readonly string[] SkinPartNames =
    [
        "neck",
        "chest",
        "groin",
        "hand",
        "wrist",
        "forearm",
        "upper arm",
        "foot",
        "ankle",
        "knee",
        "upper leg"
    ];

    private readonly List<GenericEsmRecord> _records = [];
    private uint _nextFormId = 0x100;

    /// <summary>The standard races, skins, heads, hairs and items of the class summary.</summary>
    internal static MorrowindActorFixtures Standard()
    {
        var fixtures = new MorrowindActorFixtures();
        fixtures.Race(DarkElf, 0x1);
        fixtures.Race(Argonian, 0x3);
        fixtures.Skins("dark elf", DarkElf, false, "Dark Elf_M", skipPart: null, withTail: false);
        fixtures.Skins("dark elf", DarkElf, true, "Dark Elf_F", skipPart: 7, withTail: false);
        fixtures.Skins("argonian", Argonian, false, "Argonian_M", skipPart: null, withTail: true);
        fixtures.Body("b_n_dark elf_m_hand.1st", DarkElf, 5, false, @"b\B_N_Dark Elf_F_Hands.1st.NIF");
        fixtures.Body("b_n_argonian_m_hand.1st", Argonian, 5, false, @"b\B_N_Argonian_M_Hands.1st.NIF");
        fixtures.Body(DarkElfMaleHead, DarkElf, 0, false, @"b\B_N_Dark Elf_M_Head_01.NIF");
        fixtures.Body(DarkElfMaleHair, DarkElf, 1, false, @"b\B_N_Dark Elf_M_Hair_01.NIF");
        fixtures.Body(DarkElfMaleOtherHair, DarkElf, 1, false, @"b\B_N_Dark Elf_M_Hair_02.NIF");
        fixtures.Body(DarkElfFemaleHead, DarkElf, 0, true, @"b\B_N_Dark Elf_F_Head_01.NIF");
        fixtures.Body(DarkElfFemaleHair, DarkElf, 1, true, @"b\B_N_Dark Elf_F_Hair_01.NIF");
        fixtures.Body(ArgonianMaleHead, Argonian, 0, false, @"b\B_N_Argonian_M_Head_01.NIF");
        fixtures.Body(ArgonianMaleHair, Argonian, 1, false, @"b\B_N_Argonian_M_Hair_01.NIF");

        fixtures.ItemBody("c_m_shirt", 3, false, 1);
        fixtures.ItemBody("c_f_shirt", 3, true, 1);
        fixtures.ItemBody("c_m_shirt_ua", 8, false, 1);
        fixtures.ItemBody("c_m_pants_groin", 4, false, 1);
        fixtures.ItemBody("c_m_pants_ankle", 10, false, 1);
        fixtures.ItemBody("c_m_pants_knee", 11, false, 1);
        fixtures.ItemBody("c_m_pants_upper_leg", 12, false, 1);
        fixtures.ItemBody("c_m_robe", 3, false, 1);
        fixtures.ItemBody("c_m_shoes", 9, false, 1);
        fixtures.ItemBody("a_m_cuirass", 3, false, 2);
        fixtures.ItemBody("a_m_boot_foot", 9, false, 2);
        fixtures.ItemBody("a_m_boot_ankle", 10, false, 2);
        fixtures.ItemBody("a_pauldron", 13, false, 2);

        fixtures.Clothing("shirt", 2, (3, "c_m_shirt", "c_f_shirt"), (13, "c_m_shirt_ua", null),
            (14, "c_m_shirt_ua", null));
        fixtures.Clothing("pants", 0, (4, "c_m_pants_groin", null), (17, "c_m_pants_ankle", null),
            (18, "c_m_pants_ankle", null), (19, "c_m_pants_knee", null), (20, "c_m_pants_knee", null),
            (21, "c_m_pants_upper_leg", null), (22, "c_m_pants_upper_leg", null));
        fixtures.Clothing("robe", 4, (3, "c_m_robe", null), (17, null, null), (18, null, null));
        fixtures.Clothing("shoes", 1, (15, "c_m_shoes", null), (16, "c_m_shoes", null));
        fixtures.Armor("cuirass", 1, (3, "a_m_cuirass", null));
        fixtures.Armor("boots", 5, (15, "a_m_boot_foot", null), (16, "a_m_boot_foot", null),
            (17, "a_m_boot_ankle", null), (18, "a_m_boot_ankle", null));
        fixtures.Armor("pauldron_l", 2, (24, "a_pauldron", null));
        fixtures.Plain("LEVI", "random helmet");
        fixtures.Plain("WEAP", "sword");
        fixtures.Plain("LIGH", "torch");
        return fixtures;
    }

    /// <summary>The collection of every record defined so far, less the ids named (ordinal-ignore-case).</summary>
    internal RecordCollection Build(params string[] withoutIds)
    {
        return new RecordCollection
        {
            IsTes3 = true,
            GenericRecords =
            [
                .. _records.Where(record =>
                    !withoutIds.Contains(record.EditorId ?? "", StringComparer.OrdinalIgnoreCase))
            ]
        };
    }

    /// <summary>
    ///     Adds the race <paramref name="race" /> (flags 1) with the man's skin parts 2 to 12 and NO man's tail, and
    ///     one woman's part: the tail (part 14). No retail race is shaped so: it tells the tail rule (skip the row
    ///     only when neither sex has a tail) from a broad "skip any missing tail".
    /// </summary>
    internal void AddRaceWithFemaleTailOnly(string race, string idRace)
    {
        Race(race, 0x1);
        Skins(idRace, race, false, race + "_M", skipPart: null, withTail: false);
        Body($"b_n_{idRace}_f_tail", race, 14, true, $@"b\B_N_{race}_F_Tail.NIF");
    }

    /// <summary>Adds an NPC_ at the next FormID and returns it.</summary>
    internal uint Npc(string id, string race, bool female, string head, string hair, string? model = null,
        params string[] items)
    {
        return NpcAt(_nextFormId++, id, race, female, head, hair, model, items);
    }

    /// <summary>Adds an NPC_ at <paramref name="formId" /> (a load-order stamped FormID, for instance).</summary>
    internal uint NpcAt(uint formId, string id, string race, bool female, string head, string hair, string? model,
        params string[] items)
    {
        List<RawSubrecord> subs =
        [
            Sub("NAME", Z(id)),
            Sub("FNAM", Z(id)),
            Sub("RNAM", Z(race)),
            Sub("BNAM", Z(head)),
            Sub("KNAM", Z(hair)),
            Sub("FLAG", U32(female ? 0x1u : 0x0u))
        ];
        if (model is not null)
        {
            subs.Add(Sub("MODL", Z(model)));
        }

        subs.AddRange(items.Select(item => Sub("NPCO", Join(S32(1), Z(item)))));
        Add("NPC_", formId, id, id, subs);
        return formId;
    }

    /// <summary>Adds a CREA with its MODL and inventory and returns its FormID.</summary>
    internal uint Creature(string id, string model, params string[] items)
    {
        List<RawSubrecord> subs = [Sub("NAME", Z(id)), Sub("MODL", Z(model)), Sub("FNAM", Z(id))];
        subs.AddRange(items.Select(item => Sub("NPCO", Join(S32(1), Z(item)))));
        var formId = _nextFormId++;
        Add("CREA", formId, id, id, subs);
        return formId;
    }

    private void Race(string id, uint flags)
    {
        var radt = Join(new byte[120], F32(1f), F32(1f), F32(1f), F32(1f), U32(flags));
        Add("RACE", _nextFormId++, id, id, [Sub("NAME", Z(id)), Sub("FNAM", Z(id)), Sub("RADT", radt)]);
    }

    private void Skins(string idRace, string race, bool female, string modelStem, int? skipPart, bool withTail)
    {
        var sex = female ? "f" : "m";
        for (var part = 2; part <= 12; part++)
        {
            if (part == skipPart)
            {
                continue;
            }

            var name = SkinPartNames[part - 2];
            var model = part is 3 or 5 or 9
                ? $@"b\B_N_{modelStem}_Skins.NIF"
                : $@"b\B_N_{modelStem}_{name}.NIF";
            Body($"b_n_{idRace}_{sex}_{name}", race, part, female, model);
        }

        if (withTail)
        {
            Body($"b_n_{idRace}_{sex}_tail", race, 14, female, $@"b\B_N_{modelStem}_Skins.NIF");
        }
    }

    private void Body(string id, string race, int part, bool female, string model, int partType = 0)
    {
        Add("BODY", _nextFormId++, id, race,
        [
            Sub("NAME", Z(id)),
            Sub("MODL", Z(model)),
            Sub("FNAM", Z(race)),
            Sub("BYDT", [(byte)part, 0, female ? (byte)1 : (byte)0, (byte)partType])
        ]);
    }

    private void ItemBody(string id, int part, bool female, int partType)
    {
        var folder = partType == 2 ? "a" : "c";
        Body(id, "", part, female, $@"{folder}\{id}.nif", partType);
    }

    private void Clothing(string id, int type, params (int Index, string? Male, string? Female)[] parts)
    {
        List<RawSubrecord> subs =
        [
            Sub("NAME", Z(id)),
            Sub("MODL", Z($@"c\{id}_gnd.nif")),
            Sub("CTDT", Join(S32(type), F32(1f), U16(1), U16(100)))
        ];
        AddParts(subs, parts);
        Add("CLOT", _nextFormId++, id, id, subs);
    }

    private void Armor(string id, uint type, params (int Index, string? Male, string? Female)[] parts)
    {
        List<RawSubrecord> subs =
        [
            Sub("NAME", Z(id)),
            Sub("MODL", Z($@"a\{id}_gnd.nif")),
            Sub("AODT", Join(U32(type), F32(1f), U32(1), U32(100), U32(0), U32(5)))
        ];
        AddParts(subs, parts);
        Add("ARMO", _nextFormId++, id, id, subs);
    }

    private void Plain(string type, string id)
    {
        Add(type, _nextFormId++, id, id, [Sub("NAME", Z(id))]);
    }

    private static void AddParts(List<RawSubrecord> subs, (int Index, string? Male, string? Female)[] parts)
    {
        foreach (var (index, male, female) in parts)
        {
            subs.Add(Sub("INDX", [(byte)index]));
            if (male is not null)
            {
                subs.Add(Sub("BNAM", Z(male)));
            }

            if (female is not null)
            {
                subs.Add(Sub("CNAM", Z(female)));
            }
        }
    }

    private void Add(string type, uint formId, string id, string? name, List<RawSubrecord> subs)
    {
        _records.Add(new GenericEsmRecord
        {
            FormId = formId,
            RecordType = type,
            EditorId = id,
            FullName = name,
            Tes3 = Tes3RecordDataReader.Read(type, subs)
        });
    }
}
