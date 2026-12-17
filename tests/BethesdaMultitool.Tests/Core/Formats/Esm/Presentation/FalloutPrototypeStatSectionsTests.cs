using System.Globalization;
using System.Text;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Presentation;
using BethesdaMultitool.Core.Formats.Fallout;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Localization;
using Xunit;
using F = BethesdaMultitool.Tests.Core.Formats.Classic.FalloutRecordFixtures;
using P = BethesdaMultitool.Tests.Core.Formats.Fallout.FalloutPrototypeBytes;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.Presentation;

/// <summary>
///     How the Records panel and <c>show</c> word an item's and a critter's statistics (F12-PRO-STATS): the names from
///     the install's own message files, a link where a number is another prototype, no row for what is not there.
/// </summary>
public sealed class FalloutPrototypeStatSectionsTests
{
    private static readonly int[] Common = [3, 5, 250, 0x07000044];

    [Fact]
    public void AWeaponSaysItsAttacksAndLinksItsAmmunition()
    {
        var records = Records();
        Add(records, P.Item(29, 4, 0, Common, 48, [8, 24, -5, 25, 2, 1]), "10mm JHP");
        var smg = Add(records, P.Item(9, 3, 0x276, Common, 48,
            [6, 5, 12, 0, 25, 20, -1, 4, 5, 6, 2, -1, 10, 8, 29, 30], (byte)'D'), "10mm SMG");

        var model = Build(records, smg);

        Assert.Equal(["Identity", "Item", "Weapon", "Script"], model.Sections.Select(section => section.Title));
        Assert.Equal(
        [
            "Damage: 5 to 12, Normal",
            "Primary attack: Single shot (Small Guns), range 25, 5 action points",
            "Secondary attack: Burst (Small Guns), range 20, 6 action points, 10 rounds",
            "Minimum Strength: 4", "Hands: 2", "Caliber: 10mm (8)", "Ammunition: 10mm JHP", "Magazine: 30",
            "Critical failure table: 2", "Animation code: 6", "Sound code: D"
        ], Rows(model, "Weapon"));
        Assert.Equal(["Size: 3", "Weight: 5", "Cost: 250", "Inventory art: 0x07000044", "Sound code: 0"],
            Rows(model, "Item"));
        Assert.Equal(0x5000001Du, Entry(model, "Weapon", "Ammunition").LinkedFormId);
        Assert.Equal("Weapon (3)", Entry(model, "Identity", "Subtype").Value);
        Assert.Equal("Metal (1)", Entry(model, "Identity", "Material").Value);
        Assert.DoesNotContain(Section(model, "Identity").Entries,
            entry => entry.Label is FalloutRecordSource.StatisticsField or FalloutRecordSource.AiPacketNameField);
    }

    [Fact]
    public void AmmunitionSaysWhatItChanges()
    {
        var records = Records();
        var box = Add(records, P.Item(29, 4, 0, Common, 48, [8, 24, -5, 25, 2, 1]), "10mm JHP");

        Assert.Equal(
        [
            "Caliber: 10mm (8)", "Rounds in a box: 24", "Armor class modifier: -5", "Damage resistance modifier: +25",
            "Damage factor: 2/1"
        ], Rows(Build(records, box), "Ammunition"));
    }

    [Fact]
    public void ArmorListsItsProtectionByDamageType()
    {
        // The threshold first, as the game shows them, though the file holds the resistances first. No row for the
        // damage type with neither.
        var records = Records();
        var armor = Add(records, P.Item(17, 0, 0, Common, 48,
            [20, 40, 60, 30, 0, 50, 500, 40, 5, 8, 4, 0, 2, 0, 6, 63, 0x0100000A, 0x01000003]), "Combat Armor");

        var model = Build(records, armor);

        Assert.Equal(["Identity", "Item", "Armor", "Damage protection", "Script"],
            model.Sections.Select(section => section.Title));
        Assert.Equal(
        [
            "Armor class: 20", "Perk: Combat Armor (63)", "Art on a man: 0x0100000A", "Art on a woman: 0x01000003"
        ], Rows(model, "Armor"));
        Assert.Equal(
        [
            "Normal: threshold 5, resistance 40%", "Laser: threshold 8, resistance 60%",
            "Fire: threshold 4, resistance 30%", "Electrical: threshold 2, resistance 50%",
            "EMP: threshold 0, resistance 500%", "Explosion: threshold 6, resistance 40%"
        ], Rows(model, "Damage protection"));
    }

    [Fact]
    public void ADrugSaysWhatItDoesAndWhen()
    {
        // Mentats: three statistics at three times and an addiction. The stimpak's -2 is no statistic: its first two
        // amounts are the least and the most of one change, and its empty later stages are not listed. Near miss:
        // "Strength"-like names for -2 and -1, or "+10" and "+20" as two changes.
        var records = Records();
        var mentats = Add(records, P.Item(53, 2, 0, Common, 48,
            [4, 1, 3, 2, 2, 1, 1440, -4, -4, -3, 5760, 2, 0, 2, 15, 55, 10080]), "Mentats");
        var stimpak = Add(records, P.Item(40, 2, 0, Common, 48,
            [-2, 35, -1, 10, 20, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, -1, 0]), "Stimpak");
        var iguana = Add(records, P.Item(81, 2, 0, Common, 48, [0, -1, -1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0]),
            "Iguana-on-a-stick");

        var drug = Build(records, mentats);
        Assert.Equal(
        [
            "At once: Intelligence +2, Perception +2, Charisma +1",
            "After 1440 game minutes: Intelligence -4, Perception -4, Charisma -3",
            "After 5760 game minutes: Intelligence +2, Charisma +2"
        ], Entry(drug, "Drug", "Effects").Items!.Select(item => item.Label + ": " + item.Value));
        Assert.Equal("Mentats Addiction, 15% chance, after 10080 game minutes",
            Entry(drug, "Drug", "Addiction").Value);
        var healing = Build(records, stimpak);
        Assert.Equal("At once: Current Hit Points +10 to +20", Assert.Single(
            Entry(healing, "Drug", "Effects").Items!.Select(item => item.Label + ": " + item.Value)));
        Assert.Equal(["Effects"], Section(healing, "Drug").Entries.Select(entry => entry.Label));
        Assert.Equal("none", Entry(Build(records, iguana), "Drug", "Effects").Value);
    }

    [Fact]
    public void ContainersChargedItemsAndKeysShowOnlyWhatTheyHold()
    {
        var records = Records();
        Add(records, P.Item(38, 4, 0, Common, 48, [3, 50, 0, 0, 1, 1]), "Small Energy Cell");
        var counter = Build(records, Add(records, P.Item(52, 5, 0, Common, 48, [38, 3, 200]), "Geiger Counter"));
        var rock = Build(records, Add(records, P.Item(60, 5, 0, Common, 48, [-1, 0, 0]), "Rock"));
        var key = Build(records, Add(records, P.Item(82, 6, 0, Common, 48, [-1]), "Key"));
        var bag = Build(records, Add(records, P.Item(46, 1, 0, Common, 48, [150, 8]), "Bag"));

        Assert.Equal(["Charges: 200", "Caliber: C Energy Cell (3)", "Ammunition: Small Energy Cell"],
            Rows(counter, "Charges"));
        Assert.Equal(["Identity", "Item", "Script"], rock.Sections.Select(section => section.Title));
        Assert.Equal(["Identity", "Item", "Script"], key.Sections.Select(section => section.Title));
        Assert.Equal(["Capacity: 150", "Open flags: 0x00000008"], Rows(bag, "Container"));
    }

    [Fact]
    public void ACritterShowsTheStatisticsAndSkillsTheGameUses()
    {
        // Two blocks add up (Hit Points 36 + 29), a sum past the game's limit says what is stored (EMP has its own
        // section: 100 of 500), and a 0 past Armor Class is left out, but for the age and the gender.
        var records = Records();
        var critter = Build(records, Add(records, P.Critter(79, Numbers(0x4062)), "Killian"));

        Assert.Equal(["Identity", "Creature", "Statistics", "Damage protection", "Skills", "Script"],
            critter.Sections.Select(section => section.Title));
        Assert.Equal(
        [
            "Kill type: Robots (10)", "Body type: Quadruped (1)", "Combat packet: Merchant (57)", "Team: 5",
            "Experience: 300", "Damage type: Plasma",
            "Critter flags: does not barter, cannot be stolen from, does not drop its items, not knocked back"
        ], Rows(critter, "Creature"));
        Assert.Equal(
        [
            "Strength: 10 (stored 12)", "Perception: 6", "Endurance: 7", "Charisma: 8", "Intelligence: 6",
            "Agility: 5", "Luck: 5", "Hit Points: 65", "Action Points: 7", "Armor Class: 0", "Sequence: 12",
            "Age: 25", "Gender: Female"
        ], Rows(critter, "Statistics"));
        Assert.Equal(["Electrical: threshold 0, resistance 30%", "EMP: threshold 0, resistance 100%"],
            Rows(critter, "Damage protection"));
        var skills = Entry(critter, "Skills", "Skills").Items!;
        Assert.Equal(18, skills.Count);
        Assert.Equal(("Small Guns", "55% (30 points)"), (skills[0].Label, skills[0].Value));
        Assert.Equal(("Outdoorsman", "26% (0 points)"), (skills[17].Label, skills[17].Value));
    }

    [Fact]
    public void WithoutTheInstallsMessageFilesTheNumbersStay()
    {
        // No PROTO.MSG, STAT.MSG, SKILL.MSG, PERK.MSG or AI.TXT: numbers, never a name of ours. A flag bit the view
        // has no words for stays a bit.
        var records = F.Records();
        var armor = Add(records, P.Item(17, 0, 0, Common, 48, [20, .. new int[14], 63, 1, 2]), "Armor");
        var critter = Build(records, Add(records, P.Critter(80, Numbers(0x80000)), "Nobody else", named: false));

        Assert.Equal("63", Entry(Build(records, armor), "Armor", "Perk").Value);
        Assert.Equal("0", Entry(Build(records, armor), "Identity", "Subtype").Value);
        Assert.Equal(["Kill type: 10", "Body type: 1", "Combat packet: 57", "Team: 5", "Experience: 300",
            "Damage type: Plasma", "Critter flags: other bits 0x00080000"], Rows(critter, "Creature"));
        Assert.StartsWith("Statistic 0: 10", Rows(critter, "Statistics")[0], StringComparison.Ordinal);
        Assert.Equal("Statistic 34: 1", Rows(critter, "Statistics")[^1]);
        Assert.Equal("0", Entry(critter, "Skills", "Skills").Items![0].Label);
    }

    [Fact]
    public void TheStatisticsWordsComeFromTheCatalog()
    {
        var records = Records();
        var pseudo = ApplicationStrings.Create(CultureInfo.GetCultureInfo("en-US"), pseudoLocalize: true);
        uint[] added =
        [
            Add(records, P.Item(9, 3, 0x276, Common, 48, [6, 5, 12, 0, 25, 20, -1, 4, 5, 6, 2, 58, 10, 8, 29, 30],
                (byte)'D'), "10mm SMG"),
            Add(records, P.Critter(79, Numbers(2)), "Killian")
        ];

        foreach (var formId in added)
        {
            var record = records.GenericRecords.Single(candidate => candidate.FormId == formId);
            Assert.True(FalloutRecordDetailBuilder.TryBuild(record, records, records.CreateResolver(), pseudo,
                out var localized));
            Assert.All(localized!.Sections.Zip(Build(records, formId).Sections),
                pair => Assert.NotEqual(pair.Second.Title, pair.First.Title));
        }
    }

    // Strength 12, Hit Points 36 + 29, resistances 30 (electrical) and 500 (EMP), age 25, female, 30 points in Small
    // Guns, body type 1, 300 experience, kill type 10, plasma blows.
    private static int[] Numbers(int flags)
    {
        var numbers = new int[96];
        int[] head = [-1, 57, 5, flags, 12, 6, 7, 8, 6, 5, 5, 36, 7];
        head.CopyTo(numbers, 0);
        (numbers[4 + 13], numbers[39 + 7], numbers[4 + 33], numbers[39 + 34]) = (12, 29, 25, 1);
        (numbers[4 + 28], numbers[39 + 29], numbers[74]) = (30, 500, 30);
        int[] tail = [1, 300, 10, 3];
        tail.CopyTo(numbers, 92);
        return numbers;
    }

    // The fixture install with the messages the statistics take their names from.
    private static RecordCollection Records()
    {
        string[] statistics =
        [
            "Strength", "Perception", "Endurance", "Charisma", "Intelligence", "Agility", "Luck", "Hit Points",
            "Action Points", "Armor Class", "Unarmed Damage", "Melee Damage", "Carry Weight", "Sequence"
        ];
        var names = statistics.Select((name, i) => (100 + i, name))
            .Append((133, "Age")).Append((134, "Gender")).Append((135, "Current Hit Points"));
        using var files = F.Files(
            (@"TEXT\ENGLISH\GAME\STAT.MSG", Messages(names)),
            (@"TEXT\ENGLISH\GAME\SKILL.MSG", Messages([(100, "Small Guns"), (117, "Outdoorsman")])),
            (@"TEXT\ENGLISH\GAME\PERK.MSG", Messages([(156, "Mentats Addiction"), (164, "Combat Armor")])),
            (@"TEXT\ENGLISH\GAME\EDITOR.MSG", Messages([(645, "Male"), (646, "Female")])),
            (@"TEXT\ENGLISH\GAME\PROTO.MSG", Messages(
            [
                (101, "Metal"), (150, "Armor"), (153, "Weapon"), (303, "C Energy Cell"), (308, "10mm"),
                (401, "Quadruped"), (460, "a Fallout 1 name"), (1460, "Robots")
            ])));
        return F.ScriptAndMessageRecords(files);
    }

    private static byte[] Messages(IEnumerable<(int Number, string Text)> messages)
    {
        return Encoding.Latin1.GetBytes(string.Join("\r\n",
            messages.Select(message => $"{{{message.Number}}}{{}}{{{message.Text}}}")));
    }

    private static uint Add(RecordCollection records, FalloutProFile prototype, string name, bool named = true)
    {
        var messages = FalloutMessageFile.FromEntries("PRO.MSG",
            [new FalloutMessageEntry((int)prototype.TextId, "", name)]);
        var record = FalloutRecordSource.Build(prototype, prototype.ListIndex, messages,
            named ? new Dictionary<int, string> { [57] = "Merchant" } : null);
        records.GenericRecords.Add(record);
        return record.FormId;
    }

    private static RecordDetailModel Build(RecordCollection records, uint formId)
    {
        var record = records.GenericRecords.Single(candidate => candidate.FormId == formId);
        Assert.True(FalloutRecordDetailBuilder.TryBuild(record, records, records.CreateResolver(), F.Strings,
            out var model));
        return model!;
    }

    private static RecordDetailSection Section(RecordDetailModel model, string title)
    {
        return Assert.Single(model.Sections, section => section.Title == title);
    }

    private static RecordDetailEntry Entry(RecordDetailModel model, string section, string label)
    {
        return Assert.Single(Section(model, section).Entries, entry => entry.Label == label);
    }

    private static List<string> Rows(RecordDetailModel model, string section)
    {
        return [.. Section(model, section).Entries.Select(entry => entry.Label + ": " + entry.Value)];
    }
}
