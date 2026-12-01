using System.Text;
using BethesdaMultitool.Tests.Core.Formats.Tactics;
using BethesdaMultitool.Tests.Core.Worlds.Tactics;

namespace BethesdaMultitool.Tests.Core.Formats.Classic;

/// <summary>
///     A synthetic Fallout Tactics install for the record source and its views (TAC-RECORDS-2), every byte written here
///     or by the independent world writer (<see cref="TacticsMissionWorldBuilder" />) and the BCL's zip and zlib writers.
/// </summary>
/// <remarks>
///     <para>
///         <c>core\entities_0.bos</c> holds <see cref="Raider" /> (an <c>Actor</c>: <c>Display Name</c>
///         <c>CORE_raider</c>, <c>XP Reward</c> 40, <c>Is RecruitMaster</c> stored 229, a 20-byte <c>Hair</c> of code 6,
///         <c>Hand1</c> holding a whole <c>Weapon</c> entity whose <c>EntPath</c> is <see cref="Pistol" /> and whose
///         <c>Minimum Damage</c> is 3, <c>Attributes</c> a block of <c>strength</c> 6 and a block <c>Stats</c> of
///         <c>luck</c> 5, and an empty <c>esbin</c>); <see cref="Pistol" /> (a <c>Weapon</c>); the archived
///         <see cref="DoctorsBag" /> (a <c>Consumable</c>); and <see cref="Hero" /> (a <c>&lt;character&gt;</c> with flag
///         0 around an <c>Actor</c>). Loose, <c>core\entities\items\Enhancers\doctorsBag.ent</c> overrides the archived
///         copy and is written as the 1.27 patch writes it: its type name <c>SkillConsumable</c> and its <c>esbin</c>
///         name wide.
///     </para>
///     <para>
///         Loose, <see cref="Mission" /> (container version 68) places three entities, the first two naming the raider's
///         template in two spellings (<c>entities/Actors/raider.ent</c>, <c>ENTITIES\ACTORS\RAIDER.ENT</c>) and the third
///         <c>entities/missing.ent</c>, which no layer holds; its triggers are the builder's default twice (two
///         <c>Exit Grid On</c>) and an empty <c>before_first_tick</c>.
///     </para>
/// </remarks>
internal static class TacticsRecordFixture
{
    public const string Raider = "entities/Actors/raider.ent";
    public const string Pistol = "entities/weapons/pistol.ent";
    public const string DoctorsBag = "entities/items/Enhancers/doctorsBag.ent";
    public const string Hero = "entities/mplayer/hero.chr";
    public const string Mission = "campaigns/missions/core/mission01.mis";
    public const string Missing = "entities/missing.ent";

    /// <summary>Writes the install (see the type remarks).</summary>
    /// <returns>The install, which the caller disposes.</returns>
    public static TacticsWorldTestData.Install CreateInstall()
    {
        var install = new TacticsWorldTestData.Install();
        var hero = TacticsSyntheticBytes.Concat(
            TacticsSyntheticBytes.Tag("character", "1"),
            new byte[] { 0 },
            Entity("Actor", ("Display Name", 4, Text("CORE_hero"))));
        install.Write("core/entities_0.bos", TacticsWorldTestData.Zip(
            (Raider, RaiderBag()),
            (Pistol, Entity("Weapon",
                ("Display Name", 4, Text("pistol")),
                ("EntPath", 4, Text(Pistol)))),
            (DoctorsBag, Entity("Consumable", ("Display Name", 4, Text("doctorsBag")))),
            (Hero, hero)));
        install.Write("core/entities/items/Enhancers/doctorsBag.ent", TacticsSyntheticBytes.Concat(
            TacticsSyntheticBytes.Tag("entity", "2"),
            TacticsSyntheticBytes.Wide("SkillConsumable"),
            TacticsSyntheticBytes.Tag("esh", "1"),
            TacticsSyntheticBytes.U32(2),
            TacticsSyntheticBytes.Ascii("Display Name"),
            TacticsSyntheticBytes.U32(4),
            TacticsSyntheticBytes.U32(14),
            Text("doctorsBag"),
            TacticsSyntheticBytes.Wide("esbin"),
            TacticsSyntheticBytes.U32(11),
            TacticsSyntheticBytes.U32(4),
            TacticsSyntheticBytes.U32(0)));
        install.Write("core/" + Mission, TacticsWorldTestData.Mission("68", TacticsMissionWorldBuilder.Build(
            new TacticsMissionWorldBuilder.Options
            {
                Entities =
                [
                    ("Actor", 10f, 32f, 5f, "CORE_raider"),
                    ("Actor", 12f, 32f, 5f, "CORE_raider"),
                    ("Weapon", 70f, 32f, 3f, string.Empty)
                ],
                EntityTemplatePaths = [Raider, @"ENTITIES\ACTORS\RAIDER.ENT", Missing],
                Triggers =
                [
                    TacticsMissionWorldBuilder.DefaultTrigger,
                    TacticsMissionWorldBuilder.DefaultTrigger,
                    new TacticsMissionWorldBuilder.TriggerEntry("before_first_tick", 0x4000_0000, 0, 0, 0, [], [])
                ]
            })));
        return install;
    }

    /// <summary>The raider's bag (see the type remarks).</summary>
    public static byte[] RaiderBag()
    {
        var weapon = Entity("Weapon",
            ("EntPath", 4, Text(Pistol)),
            ("Minimum Damage", 3, TacticsSyntheticBytes.U32(3)));
        var stats = Block(("luck", 3, TacticsSyntheticBytes.U32(5)));
        var attributes = Block(
            ("strength", 3, TacticsSyntheticBytes.U32(6)),
            ("Stats", 11, Sized(stats)));
        var hair = TacticsSyntheticBytes.Concat(TacticsSyntheticBytes.F32(0), TacticsSyntheticBytes.F32(0),
            TacticsSyntheticBytes.F32(0), TacticsSyntheticBytes.F32(1), TacticsSyntheticBytes.F32(1));
        return Entity("Actor",
            ("Display Name", 4, Text("CORE_raider")),
            ("XP Reward", 3, TacticsSyntheticBytes.U32(40)),
            ("Is RecruitMaster", 1, new byte[] { 229 }),
            ("Hair", 6, hair),
            ("Hand1", 4, Sized(weapon)),
            ("Attributes", 11, Sized(attributes)),
            ("esbin", 11, TacticsSyntheticBytes.U32(0)));
    }

    /// <summary>An <c>&lt;entity&gt;</c> v2 file: the tag, the type name, an <c>&lt;esh&gt;</c> of the properties.</summary>
    public static byte[] Entity(string kind, params (string Name, uint Type, byte[] Payload)[] properties)
    {
        return TacticsSyntheticBytes.Concat(
            TacticsSyntheticBytes.Tag("entity", "2"),
            TacticsSyntheticBytes.Ascii(kind),
            Block(properties));
    }

    /// <summary>An <c>&lt;esh&gt;</c> v1 block of the properties, each name, code, size and payload.</summary>
    public static byte[] Block(params (string Name, uint Type, byte[] Payload)[] properties)
    {
        var parts = new List<byte[]> { TacticsSyntheticBytes.Tag("esh", "1"), TacticsSyntheticBytes.U32((uint)properties.Length) };
        foreach (var (name, type, payload) in properties)
        {
            parts.Add(TacticsSyntheticBytes.Ascii(name));
            parts.Add(TacticsSyntheticBytes.U32(type));
            parts.Add(TacticsSyntheticBytes.U32((uint)payload.Length));
            parts.Add(payload);
        }

        return TacticsSyntheticBytes.Concat([.. parts]);
    }

    /// <summary>A payload of a u32 length and the bytes: a block's or an embedded entity's.</summary>
    public static byte[] Sized(byte[] body)
    {
        return TacticsSyntheticBytes.Concat(TacticsSyntheticBytes.U32((uint)body.Length), body);
    }

    /// <summary>A text payload: a u32 length and the ASCII bytes.</summary>
    public static byte[] Text(string text)
    {
        return [.. TacticsSyntheticBytes.U32((uint)text.Length), .. Encoding.ASCII.GetBytes(text)];
    }
}
