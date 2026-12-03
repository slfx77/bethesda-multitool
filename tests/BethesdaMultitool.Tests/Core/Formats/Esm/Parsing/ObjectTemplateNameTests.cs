using System.Buffers.Binary;
using System.Text;
using BethesdaMultitool.Core.Formats.Esm.Localization;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Parsing;
using BethesdaMultitool.Core.Formats.Esm.RecordModel;
using BethesdaMultitool.Core.Formats.Esm.Records;
using BethesdaMultitool.Core.Formats.Esm.Runtime;
using BethesdaMultitool.Core.Games;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.Parsing;

/// <summary>
///     A record's name is its own FULL, never one of its object templates' (FO4-OBJECT-TEMPLATE-NAMES): the subrecords
///     from OBTE to the STOP that closes it are the record's templates, and a FULL there names one template. The seven
///     records copy shapes measured on Fallout4.esm, SeventySix.esm and Starfield.esm (the package's design/measure and
///     stage): 1 a weapon's own FULL before OBTE (10mm), 2 a weapon holding template names only
///     (Protectron02RightArmLaserGun), 3 an actor's own FULL after the STOP (EncProtectron03Legendary), 4 power armor
///     whose last template entries are unnamed (Armor_Power_T45_Torso), 5 an actor without templates (CompanionPiper),
///     6 a STOP that closes another group before the own FULL (Starfield's Player) and 7 a template name stored without
///     its OBTF mark (Machete's "Kremvh's Tooth").
///     <para>
///         The records separate the candidate rules. The last FULL (the reading before the fix) names 1, 2, 4 and 7 by
///         a template; the first FULL names 2 and 3 by a template; "the FULL before OBTE" and "no FULL after OBTE" lose
///         3's own name; a STOP that toggles the state hides 6's; taking only a FULL after OBTF for a template's names
///         7 "Kremvh's Tooth". Only the last FULL outside every OBTE ... STOP run gives all seven. The same records run
///         as Fallout 4, Fallout 76 and Starfield: the three store the same block.
///     </para>
/// </summary>
public sealed class ObjectTemplateNameTests
{
    private const int HeaderSize = 24;

    private const uint Weapon10mm = 0x00004822;
    private const uint ProtectronLaser = 0x001B9AF4;
    private const uint LegendaryProtectron = 0x00249AF7;
    private const uint PowerArmorTorso = 0x00154AC2;
    private const uint Piper = 0x00002F1E;
    private const uint Player = 0x00000007;
    private const uint Machete = 0x00033FE0;

    // One string id per FULL; the records' own names are 0x101, 0x107, 0x108, 0x10B, 0x10C and 0x10D.
    private static readonly Dictionary<uint, string> Strings = new()
    {
        [0x101] = "10mm",
        [0x102] = "Default",
        [0x103] = "Random Epic",
        [0x104] = "Laser Gun",
        [0x105] = "Sniper Laser Rifle",
        [0x106] = "Default",
        [0x107] = "Legendary Protectron Guardian",
        [0x108] = "T-45 Chest Piece",
        [0x109] = "Standard",
        [0x10A] = "Standard, any lining",
        [0x10B] = "Piper",
        [0x10C] = "Player",
        [0x10D] = "Machete",
        [0x10E] = "Default",
        [0x10F] = "Kremvh's Tooth"
    };

    // FormIdToDisplayName, FormID ascending: the own names only (record 2 has none).
    private static readonly string[] ExpectedDisplayNames =
    [
        "00000007=Player",
        "00002F1E=Piper",
        "00004822=10mm",
        "00033FE0=Machete",
        "00154AC2=T-45 Chest Piece",
        "00249AF7=Legendary Protectron Guardian"
    ];

    [Theory]
    [InlineData(BethesdaGame.Fallout4)]
    [InlineData(BethesdaGame.Fallout76)]
    [InlineData(BethesdaGame.Starfield)]
    public void ARecordIsNamedByItsOwnFull_NeverByATemplate(BethesdaGame game)
    {
        var parsed = Parse(game);

        // The last FULL gives "Random Epic"; the first and "before OBTE" give the own name too.
        Assert.Equal("10mm", NameOf(parsed, Weapon10mm));
        // The last FULL gives "Sniper Laser Rifle", the first "Laser Gun": the record stores no name of its own.
        Assert.Null(NameOf(parsed, ProtectronLaser));
        // The first FULL gives "Default"; "before OBTE" and "nothing after OBTE" give no name.
        Assert.Equal("Legendary Protectron Guardian", NameOf(parsed, LegendaryProtectron));
        // The last FULL gives "Standard, any lining": the named entry before the unnamed ones.
        Assert.Equal("T-45 Chest Piece", NameOf(parsed, PowerArmorTorso));
        // No template: every rule gives the own name (the control).
        Assert.Equal("Piper", NameOf(parsed, Piper));
        // A STOP that toggled the state would hide the name that follows it.
        Assert.Equal("Player", NameOf(parsed, Player));
        // The last FULL, and a rule that takes only a FULL after OBTF for a template's, give "Kremvh's Tooth".
        Assert.Equal("Machete", NameOf(parsed, Machete));
    }

    [Theory]
    [InlineData(BethesdaGame.Fallout4)]
    [InlineData(BethesdaGame.Fallout76)]
    [InlineData(BethesdaGame.Starfield)]
    public void OnlyOwnNamesReachTheDisplayNames(BethesdaGame game)
    {
        // The display names feed every link and list label (FormIdResolver.GetBestName): a template's name there would
        // label Piper's pistol "Basic Pistol" (look 126), and a record without a name falls back to its editor ID.
        var parsed = Parse(game);

        var names = parsed.FormIdToDisplayName.OrderBy(pair => pair.Key)
            .Select(pair => $"{pair.Key:X8}={pair.Value}")
            .ToList();
        Assert.Equal(ExpectedDisplayNames, names);
    }

    private static string? NameOf(RecordCollection parsed, uint formId)
    {
        return Assert.Single(parsed.GenericRecords, record => record.FormId == formId).FullName;
    }

    private static RecordCollection Parse(BethesdaGame game)
    {
        var (file, descriptors) = Build(Records());
        var scan = new EsmRecordScanResult { Game = game, MainRecords = descriptors };
        var tables = LocalizedStringTables.Create(Strings, new Dictionary<uint, string>(),
            new Dictionary<uint, string>(), false);
        var context = new RecordParserContext(scan, null, new ByteArrayMemoryAccessor(file), file.Length, null,
            localizedStrings: tables);
        var schema = EsmSchemas.ForGame(game) ?? throw new InvalidOperationException($"{game} has no schema");
        return new SchemaDrivenRecordParser(context, schema).ParseAll();
    }

    private static List<TestRecord> Records()
    {
        return
        [
            // 1: Fallout4.esm WEAP 0x00004822 holds its own FULL, then 11 templates (two here), then STOP and DNAM.
            new TestRecord("WEAP", Weapon10mm,
            [
                Edid("10mm"), Full(0x101), Obte(2), Mark("OBTF"), Full(0x102), Obts(), Mark("OBTF"), Full(0x103),
                Obts(), Mark("STOP"), new TestSubrecord("DNAM", new byte[8])
            ]),
            // 2: Fallout4.esm WEAP 0x001B9AF4: six template names (two here), no FULL of its own.
            new TestRecord("WEAP", ProtectronLaser,
            [
                Edid("Protectron02RightArmLaserGun"), Obte(2), Mark("OBTF"), Full(0x104), Obts(), Mark("OBTF"),
                Full(0x105), Obts(), Mark("STOP")
            ]),
            // 3: Fallout4.esm NPC_ 0x00249AF7: one template named "Default", then STOP, CNAM and its own FULL.
            new TestRecord("NPC_", LegendaryProtectron,
            [
                Edid("EncProtectron03Legendary"), Obte(1), Mark("OBTF"), Full(0x106), Obts(), Mark("STOP"),
                new TestSubrecord("CNAM", new byte[4]), Full(0x107)
            ]),
            // 4: Fallout4.esm ARMO 0x00154AC2: two named entries, then unnamed ones (and bare OBTS) to STOP.
            new TestRecord("ARMO", PowerArmorTorso,
            [
                Edid("Armor_Power_T45_Torso"), Full(0x108), Obte(4), Mark("OBTF"), Full(0x109), Obts(), Mark("OBTF"),
                Full(0x10A), Obts(), Mark("OBTF"), Obts(), Obts(), Mark("STOP")
            ]),
            // 5: Fallout4.esm NPC_ 0x00002F1E: no object template.
            new TestRecord("NPC_", Piper,
            [
                Edid("CompanionPiper"), Full(0x10B), new TestSubrecord("CNTO", new byte[8])
            ]),
            // 6: Starfield.esm NPC_ 0x00000007 (and 1,120 more actors): a STOP closing another group, then CNAM, FULL.
            new TestRecord("NPC_", Player,
            [
                Edid("Player"), Mark("STOP"), new TestSubrecord("CNAM", new byte[4]), Full(0x10C)
            ]),
            // 7: Fallout4.esm WEAP 0x00033FE0: its own FULL, then templates, one of them named without an OBTF before
            // it (there the third of six; last here, so the last FULL gives it too).
            new TestRecord("WEAP", Machete,
            [
                Edid("Machete"), Full(0x10D), Obte(2), Mark("OBTF"), Full(0x10E), Obts(), Full(0x10F), Obts(),
                Mark("STOP")
            ])
        ];
    }

    /// <summary>Lays the records out as a plugin stores them: a 24-byte header, then the subrecords.</summary>
    private static (byte[] File, List<DetectedMainRecord> Descriptors) Build(List<TestRecord> records)
    {
        using var stream = new MemoryStream();
        var descriptors = new List<DetectedMainRecord>();
        foreach (var record in records)
        {
            var bodyLength = record.Subrecords.Sum(sub => 6 + sub.Data.Length);
            var header = new byte[HeaderSize];
            Encoding.ASCII.GetBytes(record.Signature, header);
            BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(4), (uint)bodyLength);
            BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(12), record.FormId);
            descriptors.Add(new DetectedMainRecord(record.Signature, (uint)bodyLength, 0, record.FormId,
                stream.Position, false));
            stream.Write(header);
            foreach (var sub in record.Subrecords)
            {
                var subHeader = new byte[6];
                Encoding.ASCII.GetBytes(sub.Signature, subHeader);
                BinaryPrimitives.WriteUInt16LittleEndian(subHeader.AsSpan(4), (ushort)sub.Data.Length);
                stream.Write(subHeader);
                stream.Write(sub.Data);
            }
        }

        return (stream.ToArray(), descriptors);
    }

    private static TestSubrecord Edid(string editorId)
    {
        return new TestSubrecord("EDID", Encoding.ASCII.GetBytes(editorId + "\0"));
    }

    private static TestSubrecord Full(uint stringId)
    {
        return new TestSubrecord("FULL", Le(stringId));
    }

    private static TestSubrecord Obte(uint count)
    {
        return new TestSubrecord("OBTE", Le(count));
    }

    // A template entry's data; its bytes are never read for a name.
    private static TestSubrecord Obts()
    {
        return new TestSubrecord("OBTS", new byte[4]);
    }

    // An empty marker subrecord: OBTF (the next name is editor-only) or STOP.
    private static TestSubrecord Mark(string signature)
    {
        return new TestSubrecord(signature, []);
    }

    private static byte[] Le(uint value)
    {
        var bytes = new byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(bytes, value);
        return bytes;
    }

    private sealed record TestSubrecord(string Signature, byte[] Data);

    private sealed record TestRecord(string Signature, uint FormId, TestSubrecord[] Subrecords);
}
