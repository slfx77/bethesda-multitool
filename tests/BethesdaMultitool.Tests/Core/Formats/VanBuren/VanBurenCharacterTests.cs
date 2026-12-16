using System.Globalization;
using BethesdaMultitool.Core.EsmView;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.SaveGame;
using BethesdaMultitool.Core.Formats.VanBuren;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Localization;
using Xunit;
using static BethesdaMultitool.Tests.Core.Formats.VanBuren.VanBurenTestFigures;

namespace BethesdaMultitool.Tests.Core.Formats.VanBuren;

/// <summary>
///     The numbers of Van Buren's creatures and the character files that the demo writes, over synthetic bytes. Every
///     field that is passed over holds a value of its own, so that a reader one field off shows.
/// </summary>
public sealed class VanBurenCharacterTests
{
    /// <summary>A character file reads as the character screen shows it, and the folder lists no other.</summary>
    [Fact]
    public void ACharacterFile_IsReadInFull()
    {
        var documents = Directory.CreateTempSubdirectory();
        try
        {
            var folder = documents.CreateSubdirectory("F3").CreateSubdirectory("Characters").FullName;
            var path = Path.Combine(folder, "Ada.CRT");
            File.WriteAllBytes(path, Template("HumFNor", string.Empty, Numbers(5), Chunk("GCHR", 0,
                static writer => Text(writer, "Ada"))));
            File.WriteAllBytes(Path.Combine(folder, "notes.txt"), [1]);

            Assert.Equal(folder, ClassicVanBurenSaveFields.FindSaveFolder(documents.FullName));
            Assert.Null(ClassicVanBurenSaveFields.FindSaveFolder(folder));
            Assert.Null(ClassicVanBurenSaveFields.FindSaveFolder(string.Empty));
            var row = Assert.Single(ClassicSaveSlotRecord.Find(BethesdaGame.VanBuren, folder));
            Assert.Equal(("Ada.CRT", path), (row.FullName, row.SavePath));
            var details = ClassicSaveDetails.TryRead(path)!;

            Assert.Equal(BethesdaGame.VanBuren, details.Game);
            Assert.Equal([
                "Character/Name=Ada", "Character/Level=4", "Character/Race=Human", "Character/Gender=Female",
                "Character/Age=33", "Character/Portrait=port_ada.dds", "Attributes/Strength=1",
                "Attributes/Perception=2", "Attributes/Endurance=3", "Attributes/Charisma=4",
                "Attributes/Intelligence=5", "Attributes/Agility=6", "Attributes/Luck=7",
                "Skills/Unarmed=45 (base 40)", "Skills/Steal=44 (base 30, tag skill)", "Appearance/Hair=HaiBob",
                "Appearance/Body=BodVaultSuit",
                "Inventory/Knife.WEA=2", "Inventory/Rope.ITM=1"
            ], details.Fields.Select(static field => $"{field.Section}/{field.Name}={field.Value}"));
            var words = ApplicationStrings.Create(CultureInfo.GetCultureInfo("en-US"));
            Assert.All(details.Fields.SelectMany(static field =>
                    field.IsSourceName ? [field.Section] : new[] { field.Section, field.Name }),
                label => Assert.Equal(label, words.GetString("ClassicSave_Field_" + label)));
        }
        finally
        {
            documents.Delete(recursive: true);
        }
    }

    /// <summary>A template of the data has no name chunk and is no save; a cut chunk is an error, no blank.</summary>
    [Fact]
    public void ATemplateIsNoSave_AndACutCharacterIsAnError()
    {
        var path = Path.GetTempFileName();
        try
        {
            File.WriteAllBytes(path, Template("HumFNor", string.Empty, Numbers(4)));
            Assert.Null(ClassicSaveDetails.TryRead(path));

            File.WriteAllBytes(path, Template("HumFNor", string.Empty, Chunk(VanBurenCreature.Tag, 5,
                static writer => writer.Write(new byte[40])), Chunk("GCHR", 0, static writer => Text(writer, "Ada"))));
            Assert.Throws<InvalidDataException>(() => ClassicSaveDetails.TryRead(path));
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>
    ///     What the game adds to each skill (0x409830), over attributes of 1, 10, 100 and so on, so that a sum names
    ///     the attributes it is made of.
    /// </summary>
    [Fact]
    public void ASkillsBonus_IsTheGamesOwn()
    {
        var numbers = new VanBurenCreatureNumbers
        {
            Level = 1,
            Race = 3,
            Age = 0,
            Gender = 5,
            Attributes = [1, 10, 100, 1_000, 10_000, 100_000, 1_000_000],
            Skills = new Dictionary<uint, uint>(),
            TagSkills = [],
            Portrait = string.Empty
        };

        Assert.Equal([50, 50, 102, 3_000, 3_000, 12_000, 20_010, 20_010, 120, 30_000, 100_020, 100_020, 200_010, 0],
            Enumerable.Range(0, 14).Select(skill => (int)numbers.Bonus((uint)skill)));
        Assert.Equal(("3", "5"), (numbers.RaceText, numbers.GenderText));
    }

    /// <summary>
    ///     The numbers of the demo's own character screen for a character made in it (December 15, 2026): a strength of
    ///     10, every other attribute 5, and the columns Base and Total of its thirteen skills.
    /// </summary>
    [Fact]
    public void ACharactersTotals_AreThoseOfTheGamesScreen()
    {
        uint[] points = [100, 100, 100, 0, 75, 0, 0, 75, 0, 0, 0, 0, 0];
        var numbers = new VanBurenCreatureNumbers
        {
            Level = 1,
            Race = 0,
            Age = 21,
            Gender = 0,
            Attributes = [10, 5, 5, 5, 5, 5, 5],
            Skills = points.Index().ToDictionary(static skill => (uint)skill.Index, static skill => skill.Item),
            TagSkills = [0, 1, 2],
            Portrait = string.Empty
        };

        Assert.Equal([
            "Firearms 150 (base 100, tag skill)", "Melee 150 (base 100, tag skill)",
            "Unarmed 125 (base 100, tag skill)", "Barter 15 (base 0)", "Persuasion 90 (base 75)",
            "Deception 15 (base 0)", "Mechanics 15 (base 0)", "Medic 90 (base 75)", "Outdoorsman 15 (base 0)",
            "Science 15 (base 0)", "Security 15 (base 0)", "Sneak 15 (base 0)", "Steal 15 (base 0)"
        ], numbers.SkillTexts.Select(static skill => $"{skill.Name} {skill.Value}"));
    }

    /// <summary>A creature's record states its numbers and its items after what every template states.</summary>
    [Fact]
    public void ACreaturesRecord_StatesItsNumbers()
    {
        var bytes = Template("HumFNor", string.Empty, Numbers(4));
        var group = VanBurenRecordSource.Groups.Single(static group => group.RecordType == "VCRT");
        var entity = Parsed(bytes);
        var entry = new VanBurenGrpEntry(7, 0, bytes.Length, "EEN2");

        var record = VanBurenRecordSource.BuildTemplate(group, entry, null, entity, null,
            (string.Empty, string.Empty), VanBurenCreature.Read(bytes, entity));
        var plain = VanBurenRecordSource.BuildTemplate(group, entry, null, entity, null,
            (string.Empty, string.Empty));

        Assert.Equal([
            "Level=4", "Race=Human", "Gender=Female", "Age=33", "Portrait=port_ada.dds", "Strength=1", "Perception=2",
            "Endurance=3", "Charisma=4", "Intelligence=5", "Agility=6", "Luck=7", "Unarmed=45 (base 40)",
            "Steal=44 (base 30, tag skill)", "Item1=Knife.WEA", "Item2=Rope.ITM", "Item3=Knife.WEA"
        ], record.Fields.Skip(plain.Fields.Count).Select(static field =>
            string.Create(CultureInfo.InvariantCulture, $"{field.Key}={field.Value}")));
    }

    private static VanBurenEntityTemplate Parsed(byte[] bytes)
    {
        return VanBurenEntityTemplate.Parse(bytes, "Test");
    }

    private static byte[] Numbers(uint version)
    {
        return Chunk(VanBurenCreature.Tag, version, writer =>
        {
            // Seven attributes, the level, two unread, race, age, gender, two unread.
            foreach (var value in new uint[] { 1, 2, 3, 4, 5, 6, 7, 4, 901, 902, 0, 33, 1, 903, 904 })
            {
                writer.Write(value);
            }

            // Two skills, a perk, a trait and the tag skill.
            foreach (var value in new uint[] { 2, 12, 30, 2, 40, 1, 9, 1, 1, 905, 1, 12, 906 })
            {
                writer.Write(value);
            }

            Text(writer, "port_ada.dds");
            writer.Write(907u);
            Text(writer, "unread");
            writer.Write(908u);
            writer.Write((byte)0);
            for (var index = 0; index < 12; index++)
            {
                Text(writer, string.Empty);
            }

            for (var index = 1; index <= 13; index++)
            {
                Text(writer, index switch { 2 => "HaiBob", 7 => "BodVaultSuit", _ => string.Empty });
                Text(writer, string.Empty);
            }

            writer.Write(new byte[92]);
            writer.Write(3u);
            Text(writer, "Knife.WEA");
            Text(writer, "Rope.ITM");
            Text(writer, "Knife.WEA");
            if (version == 5)
            {
                writer.Write(909u);
            }
        });
    }
}
