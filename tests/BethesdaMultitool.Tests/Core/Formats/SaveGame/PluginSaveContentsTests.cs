using System.Globalization;
using System.IO.Compression;
using System.Numerics;
using System.Text;
using BethesdaMultitool.Core.Formats.SaveGame.Models;
using BethesdaMultitool.Core.Formats.SaveGame.Plugin;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Localization;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.SaveGame;

/// <summary>
///     Invented saves in the layouts the games' own writers use (see <see cref="PluginSaveContents" />): a person
///     with a face, a carried sword, a counter, a variable and a place, in each game.
/// </summary>
public sealed class PluginSaveContentsTests
{
    private const uint PlayerPerson = 0x400007;
    private const uint PlayerActor = 0x400014;
    private const uint Sword = 0x412EB7;
    private static readonly uint[] SavedIds = [0x0001A696, 0x02012345, 0xFE001800];
    private static readonly uint[] Worlds = [0x3C];
    private static readonly string[] Full = ["Skyrim.esm", "Update.esm", "Dawnguard.esm"];
    private static readonly string[] Light = ["First.esl", "Second.esl"];
    private static readonly byte[] SkillBytes = [.. Enumerable.Range(15, 18).Select(value => (byte)value)];

    [Theory]
    [InlineData(9)]
    [InlineData(12)]
    public void SkyrimSave_GivesTheCountersTheVariablesAndThePlace(uint version)
    {
        using var file = new TempFile(SkyrimSave(version));

        var contents = Read(file.Path);

        Assert.Equal(SavedIds, contents.FormIds);
        Assert.Equal(Worlds, contents.VisitedWorldspaces);
        Assert.Equal(new PluginSaveStatistic("Chickens Fed", 2, 12), Assert.Single(contents.Statistics));
        Assert.Equal(new GlobalVariable(new SaveRefId(0x400035), 1.5f), Assert.Single(contents.Variables));
        var place = Assert.IsType<PlayerLocation>(contents.PlayerPlace);
        Assert.Equal((0x40003Cu, 4, -3), (place.WorldspaceRefId.Raw, place.CoordX, place.CoordY));
        Assert.Equal((16500f, -12000f, 250f), (place.PosX, place.PosY, place.PosZ));

        // Skyrim's count of the third group leaves its last block out: 1000 is counted, 1001 is not.
        Assert.Equal([0u, 1u, 3u, 4u, 109u, 1000u, 1001u], contents.Blocks.Select(block => block.Type));
        Assert.Equal(2, contents.Forms.Count);
    }

    [Fact]
    public void SkyrimSave_GivesWhatWasMadeAndTheFavorites()
    {
        using var file = new TempFile(SkyrimSave(9));

        var contents = Read(file.Path);

        Assert.Equal([(0x803333u, "weapon enchantment", 1u, 2), (0x804444u, "potion", 2u, 1)],
            contents.MadeItems.Select(item => (item.Record.Raw, item.Kind, item.Uses, item.Effects.Count)));
        Assert.Equal(new PluginMadeEffect(new SaveRefId(0x400123), 12.5f, 30, 5), contents.MadeItems[0].Effects[0]);

        // Two favorites, the second in the second slot; the third slot holds a spell that is no favorite any more.
        Assert.Equal([(0x400200u, -1), (0x400201u, 1), (0x400202u, 2)],
            contents.Favorites.Select(favorite => (favorite.Record.Raw, favorite.Slot)));
    }

    [Fact]
    public void SkyrimPlayer_GivesTheWholeFace()
    {
        using var file = new TempFile(SkyrimSave(9));

        var player = Assert.IsType<PluginSavedPerson>(Read(file.Path).ReadPlayer());

        Assert.Equal("Testa", player.Name);
        Assert.True(player.IsFemale);
        Assert.Equal((0x413741u, 0x413742u), (player.Race?.Raw, player.OriginalRace?.Raw));
        Assert.Equal(new PluginSavedFaction(new SaveRefId(0x400DB1), -1), Assert.Single(player.Factions!));
        Assert.Equal(0x413F00u, Assert.Single(player.SpellLists![2]).Raw);
        Assert.Equal(SkillBytes, player.BaseSkills);
        Assert.True(player.HasFace);
        Assert.Equal((0x4A0436u, 0x00405A82u, null as SaveRefId?),
            (player.HairColor?.Raw, player.SkinTint, player.FaceTexture));
        Assert.Equal([0x451507u, 0x451508u], player.HeadParts.Select(part => part.Raw));
        Assert.Equal(19, player.FaceSliders.Count);
        Assert.Equal(-0.5f, player.FaceSliders[3]);
        Assert.Equal([7u, null, 2u, 1u], player.FacePresets);
        Assert.Equal(0, player.BytesLeft);
    }

    [Fact]
    public void SkyrimPlayer_CarriesWhatTheSaveStates()
    {
        using var file = new TempFile(SkyrimSave(9));

        var player = Assert.IsType<PluginSavedReference>(Read(file.Path).ReadPlayerReference());

        Assert.Equal(new PluginSavedPlace(new SaveRefId(0x40003C), new Vector3(16500, -12000, 250),
            new Vector3(0, 0, 1.5f)), player.Place);
        Assert.Null(player.UnreadExtra);
        var items = Assert.IsAssignableFrom<IReadOnlyList<PluginSavedItem>>(player.Items);
        Assert.Equal(2, items.Count);
        Assert.Equal((Sword, 3, true), (items[0].Record.Raw, items[0].Count, items[0].IsEquipped));
        var stacks = items[0].Stacks;
        Assert.Equal(2, stacks.Count);
        Assert.Equal((1, true, "Needle", 1.2f, 30.5f), (stacks[0].Count, stacks[0].IsEquipped, stacks[0].Name,
            stacks[0].Health, stacks[0].Charge));
        Assert.Equal((0x803333u, (sbyte?)-1), (stacks[0].Enchantment?.Raw, stacks[0].FavoriteSlot));
        Assert.Equal((2, false, null as string), (stacks[1].Count, stacks[1].IsEquipped, stacks[1].Name));
        Assert.Equal(0x41F07Bu, stacks[1].Owner?.Raw);
        Assert.Equal((0x40000Fu, -20), (items[1].Record.Raw, items[1].Count));
        Assert.Empty(items[1].Stacks);
    }

    [Fact]
    public void Fallout4Player_GivesFaceBodyAndModifiedItems()
    {
        using var file = new TempFile(Fallout4Save());

        var contents = Read(file.Path);
        var player = Assert.IsType<PluginSavedPerson>(contents.ReadPlayer());
        var actor = Assert.IsType<PluginSavedReference>(contents.ReadPlayerReference());

        Assert.Empty(contents.MadeItems);
        Assert.Empty(contents.Favorites);
        Assert.Equal([0u, 1u, 3u, 4u, 100u, 1000u], contents.Blocks.Select(block => block.Type));
        Assert.Equal("Testa", player.Name);
        Assert.Equal((0x4A0436u, 0x4A0437u), (player.HairColor?.Raw, player.FacialHairColor?.Raw));
        Assert.Equal(new PluginSavedMorph(0x2C1, 0.25f), Assert.Single(player.FaceMorphs));
        var region = Assert.Single(player.FaceRegions);
        Assert.Equal((0x1D1u, 9, 8f), (region.Id, region.Values.Count, region.Values[8]));
        Assert.Equal(new PluginSavedTint(1156, -1, 0.75f), Assert.Single(player.FaceTints));
        Assert.Equal(new Vector3(0.2f, 0.5f, 0.3f), player.BodyWeight);
        Assert.Equal(5, player.BodyRegions.Count);
        Assert.Equal(0, player.BytesLeft);

        var item = Assert.Single(actor.Items!);
        Assert.Equal((Sword, 7, true), (item.Record.Raw, item.Count, item.IsEquipped));
        Assert.Equal((2, true, "Pointy"), (item.Stacks[0].Count, item.Stacks[0].IsEquipped, item.Stacks[0].Name));
        Assert.Equal([0x41AAAAu, 0x41BBBBu], item.Stacks[0].Mods.Select(mod => mod.Raw));
        // The flag 0x10 alone is no slot.
        Assert.Equal((5, false), (item.Stacks[1].Count, item.Stacks[1].IsEquipped));
    }

    [Fact]
    public void UnknownExtra_EndsTheReadingAndIsNamed()
    {
        // A reference with an owner, then the extra 0x1A that has no layout, then bytes nobody reads.
        var data = new SaveWriter().Counted(2).Byte(0x21).Record(0x41F07B).Byte(0x1A).Bytes(1, 2, 3).ToArray();
        var form = new PluginSaveForm(new SaveRefId(1), 0x8000040 | 0x20000, 0, 74, 0, data.Length, 0);

        var reference = PluginSavedReference.Read(new PluginSaveReader(data), form, isCreated: false,
            BethesdaGame.Skyrim);

        Assert.Equal((byte)0x1A, reference.UnreadExtra);
        Assert.Equal("Ownership", Assert.Single(reference.Extras).Name);
        Assert.Null(reference.Items);
    }

    [Fact]
    public void Reports_SayWhyTheItemsAreMissing()
    {
        // The player again, with the extra 0x1A that has no layout before the items.
        var actor = new SaveWriter().Record(0x40003C).Singles(1, 2, 3, 0, 0, 0).Record(0).Bytes(0, 0, 0, 0)
            .Bytes(new byte[8]).Counted(1).Byte(0x1A).Bytes(1, 2, 3).ToArray();
        using var file = new TempFile(Save("TESV_SAVEGAME", 9,
            [(PlayerActor, 0x8000000 | 0x40 | 0x20000 | 0xA, 1, actor, false)]));
        var contents = Read(file.Path);

        var reports = PluginSaveReport.Generate(contents, new PluginSaveNames(contents));

        Assert.Contains("Character,Inventory,(not read: extra 1A)", Lines(reports["save_fields.csv"]));
        Assert.Single(Lines(reports["inventory.csv"]));
        Assert.EndsWith(",1A,", Lines(reports["changed_forms.csv"])[1], StringComparison.Ordinal);
    }

    [Fact]
    public void RecordIds_LeadToTheirPluginAndTheirIdThere()
    {
        using var file = new TempFile(SkyrimSave(12));
        var contents = Read(file.Path);

        Assert.Equal(("Skyrim.esm", 0x1A696u), contents.Origin(contents.Resolve(new SaveRefId(1))));
        Assert.Equal(("Dawnguard.esm", 0x12345u), contents.Origin(contents.Resolve(new SaveRefId(2))));
        Assert.Equal(("Second.esl", 0x800u), contents.Origin(contents.Resolve(new SaveRefId(3))));
        Assert.Null(contents.Origin(contents.Resolve(new SaveRefId(0x800123))));
        Assert.Null(contents.Origin(0x05000001));
    }

    [Fact]
    public void Reports_HoldThePlayerTheItemsAndEveryChangedRecord()
    {
        using var file = new TempFile(SkyrimSave(9));
        var contents = Read(file.Path);

        var reports = PluginSaveReport.Generate(contents, new PluginSaveNames(contents));

        Assert.Contains("Skin tint,#825A40", Lines(reports["character.csv"]));
        const string effects = "0x00000123 12.5 for 30 s within 5 ft; 0x00000124 3";
        Assert.Contains($"0x00012EB7,Skyrim.esm,,3,1,yes,Needle,1.2,30.5,0xFF003333,,,-1,,,{effects}",
            Lines(reports["inventory.csv"]));
        Assert.Contains("0x0000000F,Skyrim.esm,,-20,,,,,,,,,,,,", Lines(reports["inventory.csv"]));
        Assert.Contains($"0xFF003333,weapon enchantment,1,{effects}", Lines(reports["made_items.csv"]));
        Assert.Contains("0x00000201,Skyrim.esm,,1", Lines(reports["favorites.csv"]));
        Assert.Contains("2,Chickens Fed,12", Lines(reports["gameplay_stats.csv"]));
        Assert.Contains("0x00000035,Skyrim.esm,,1.5", Lines(reports["global_variables.csv"]));
        Assert.Equal(3, Lines(reports["changed_forms.csv"]).Length);
        Assert.Contains("Changed records,ACHR,1", Lines(reports["save_fields.csv"]));

        var catalog = ApplicationStrings.Create(CultureInfo.GetCultureInfo("en-US"));
        Assert.All(PluginSaveReport.Describe(contents, new PluginSaveNames(contents)).Fields, field =>
        {
            foreach (var label in field.IsSourceName ? new[] { field.Section } : [field.Section, field.Name])
            {
                var key = "ClassicSave_Field_" + string.Concat(label.Where(char.IsAsciiLetterOrDigit));
                Assert.NotEqual(key, catalog.GetString(key));
            }
        });
    }

    [Fact]
    public void Picture_LosesItsFourthChannel()
    {
        using var original = new TempFile(SkyrimSave(9));
        using var special = new TempFile(SkyrimSave(12));

        Assert.Equal([1, 2, 3, 4, 5, 6], PluginSaveFile.TryRead(original.Path)!.ReadScreenshot()!.Rgb);
        Assert.Equal([1, 2, 3, 5, 6, 7], PluginSaveFile.TryRead(special.Path)!.ReadScreenshot()!.Rgb);
    }

    [Fact]
    public void CutSave_IsRefusedNotMisread()
    {
        using var file = new TempFile(SkyrimSave(9)[..^40]);
        var save = Assert.IsType<PluginSaveFile>(PluginSaveFile.TryRead(file.Path));

        Assert.Throws<InvalidDataException>(() => PluginSaveContents.Read(save));
    }

    private static PluginSaveContents Read(string path) =>
        Assert.IsType<PluginSaveContents>(PluginSaveContents.Read(Assert.IsType<PluginSaveFile>(PluginSaveFile.TryRead(path))));

    private static string[] Lines(string report) =>
        report.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(line => line.TrimEnd('\r')).ToArray();

    private static byte[] SkyrimSave(uint version)
    {
        var person = new SaveWriter()
            .Bytes(new byte[24]) // the base values
            .Counted(1).Record(0x400DB1).Byte(0xFF) // factions
            .Counted(0).Counted(0).Counted(1).Record(0x413F00) // spells, leveled spells, shouts
            .Text("Testa")
            .Bytes(SkillBytes).Bytes(new byte[34])
            .Record(0x413741).Record(0x413742) // races
            .Byte(1).Record(0x4A0436).UInt32(0x00405A82).Record(0)
            .Counted(2).Record(0x451507).Record(0x451508)
            .Byte(1).UInt32(19).Singles([.. Enumerable.Range(0, 19).Select(index => index == 3 ? -0.5f : 0)])
            .UInt32(4).UInt32(7).UInt32(uint.MaxValue).UInt32(2).UInt32(1)
            .Byte(1); // sex
        var actor = new SaveWriter()
            .Record(0x40003C).Singles(16500, -12000, 250, 0, 0, 1.5f).Record(0).Bytes(0, 0, 0, 0) // moved
            .Bytes(new byte[8])
            .Counted(2)
            .Record(Sword).Int32(3).Counted(2)
            .Counted(6).Byte(0x16).Byte(0x25).Single(1.2f).Byte(0x28).Single(30.5f).Byte(0x49).Byte(0xFF)
            .Byte(0x99).Record(0).Record(0).Int32(-2).Text("Needle").Byte(0x9B).Record(0x803333).UInt16(500)
            .Counted(2).Byte(0x24).UInt16(2).Byte(0x21).Record(0x41F07B)
            .Record(0x40000F).Int32(-20).Counted(0)
            .Bytes(9, 9, 9, 9); // the AI state nobody reads
        return Save("TESV_SAVEGAME", version, [
            (PlayerPerson, 0x2000000 | 0x1000000 | 0xA72, 9, person.ToArray(), false),
            (PlayerActor, 0x8000000 | 0xA, 1, actor.ToArray(), true)
        ]);
    }

    private static byte[] Fallout4Save()
    {
        var person = new SaveWriter()
            .Text("Testa")
            .Byte(1).Record(0x4A0436).Record(0x4A0437).UInt32(0).Record(0)
            .Counted(1).Record(0x451507)
            .Byte(1).UInt32(1).UInt32(0x2C1).Single(0.25f)
            .UInt32(1).UInt32(0x1D1).Singles(0, 1, 2, 3, 4, 5, 6, 7, 8)
            .UInt32(1).UInt16(1156).Int32(-1).Single(0.75f)
            .UInt32(5).Singles(0, 0, 0, 0, 0).Singles(0.2f, 0.5f, 0.3f);
        var actor = new SaveWriter()
            .Record(0x40003C).Singles(1, 2, 3, 0, 0, 0)
            .Byte(68).Counted(3).Bytes(7, 7, 7) // the physics state with its version
            .Bytes(new byte[8])
            .Counted(1).Byte(0xCD) // an extra without values
            .UInt32(1).Record(Sword).UInt32(2)
            .Counted(2)
            .Byte(0x35).UInt16(1).UInt32(2).Record(0x41AAAA).Bytes(0, 1, 0).Record(0x41BBBB).Bytes(0, 1, 0)
            .Byte(0x99).Record(0).Record(0).Int32(-2).UInt16(0).Text("Pointy").Counted(0)
            .Int32(2).UInt16(1)
            .Counted(0).Int32(5).UInt16(0x10);
        return Save("FO4_SAVEGAME", 15, [
            (PlayerPerson, 0x4820, 9, person.ToArray(), true),
            (PlayerActor, 0x8000000 | 0x40 | 0x20000 | 0x6, 1, actor.ToArray(), false)
        ]);
    }

    internal static byte[] Save(string magic, uint version,
        (uint Id, uint Flags, byte Type, byte[] Data, bool Compress)[] forms)
    {
        var isSkyrim = magic[0] == 'T';
        var header = new SaveWriter().UInt32(version).UInt32(1).Text("Testa").UInt32(5).Text("Here").Text("1.2.3")
            .Text("TestRace").UInt16(1).Singles(1, 2).Bytes(new byte[8]).UInt32(2).UInt32(1);
        if (isSkyrim && version >= 12)
        {
            header.UInt16(2);
        }

        var channels = isSkyrim && version < 12 ? 3 : 4;
        var front = new SaveWriter().Bytes(Encoding.ASCII.GetBytes(magic)).UInt32((uint)header.Length)
            .Bytes(header.ToArray()).Bytes([.. Enumerable.Range(1, 2 * channels).Select(value => (byte)value)]);

        var body = new SaveWriter().Byte(74);
        if (!isSkyrim)
        {
            body.Text("1.10.163.0");
        }

        var plugins = new SaveWriter().Byte((byte)Full.Length).Texts(Full).UInt16((ushort)Light.Length).Texts(Light);
        body.UInt32((uint)plugins.Length).Bytes(plugins.ToArray());

        // The offsets count from the start of the file, as if a compressed body stood in it decompressed.
        var contents = body.Length + 100;
        var one = Blocks(
            (0, new SaveWriter().UInt32(1).Text("Chickens Fed").Byte(2).Int32(12)),
            (1, new SaveWriter().UInt32(1).Record(0x40003C).Int32(4).Int32(-3).Record(0x40003C)
                .Singles(16500, -12000, 250)),
            (3, new SaveWriter().Counted(1).Record(0x400035).Single(1.5f)),
            (4, isSkyrim ? MadeItems() : new SaveWriter().Bytes(0, 0, 0, 0)));
        var two = Blocks(isSkyrim ? (109u, Favorites()) : (100u, new SaveWriter().Byte(1)));
        var three = isSkyrim
            ? Blocks((1000, new SaveWriter()), (1001, new SaveWriter().Byte(2)))
            : Blocks((1000, new SaveWriter()));
        var changed = Forms(forms);
        var ids = new SaveWriter().UInt32((uint)SavedIds.Length).UInts(SavedIds).UInt32((uint)Worlds.Length).UInts(Worlds);
        var shift = front.Length;
        var oneAt = shift + contents;
        var twoAt = oneAt + one.Length;
        var formsAt = twoAt + two.Length;
        var threeAt = formsAt + changed.Length;
        var idsAt = threeAt + three.Length;
        body.UInts([
            (uint)idsAt, (uint)(idsAt + ids.Length), (uint)oneAt, (uint)twoAt, (uint)formsAt, (uint)threeAt, 4, 1, 1,
            (uint)forms.Length, .. new uint[15]
        ]);
        body.Bytes([.. one, .. two, .. changed, .. three, .. ids.ToArray()]).UInt32(4).UInt32(0);
        return isSkyrim && version >= 12
            ? front.Bytes(Lz4(body.ToArray())).ToArray()
            : front.Bytes(body.ToArray()).ToArray();
    }

    /// <summary>The four lists: weapon enchantments, armor enchantments, potions and poisons.</summary>
    private static SaveWriter MadeItems() => new SaveWriter()
        .Counted(1).Record(0x803333).UInt32(1).Counted(2)
        .Record(0x400123).Single(12.5f).UInt32(30).UInt32(5).Single(9)
        .Record(0x400124).Single(3).UInt32(0).UInt32(0).Single(1)
        .Counted(0)
        .Counted(1).Record(0x804444).UInt32(2).Counted(1).Record(0x400125).Single(25).UInt32(0).UInt32(0).Single(4)
        .Counted(0);

    /// <summary>The favorites, then what the slots hold.</summary>
    private static SaveWriter Favorites() => new SaveWriter()
        .Counted(2).Record(0x400200).Record(0x400201)
        .Counted(3).Record(0).Record(0x400201).Record(0x400202);

    private static byte[] Blocks(params (uint Type, SaveWriter Data)[] blocks)
    {
        var output = new SaveWriter();
        foreach (var (type, data) in blocks)
        {
            output.UInt32(type).UInt32((uint)data.Length).Bytes(data.ToArray());
        }

        return output.ToArray();
    }

    /// <summary>The changed records: compressed ones with two-byte lengths, the others with four-byte ones.</summary>
    private static byte[] Forms((uint Id, uint Flags, byte Type, byte[] Data, bool Compress)[] forms)
    {
        var output = new SaveWriter();
        foreach (var (id, flags, type, data, compress) in forms)
        {
            output.Record(id).UInt32(flags).Byte((byte)(type | (compress ? 0x40 : 0x80))).Byte(74);
            if (!compress)
            {
                output.Int32(data.Length).Int32(0).Bytes(data);
                continue;
            }

            using var packed = new MemoryStream();
            using (var zlib = new ZLibStream(packed, CompressionLevel.Optimal, leaveOpen: true))
            {
                zlib.Write(data);
            }

            output.UInt16((ushort)packed.Length).UInt16((ushort)data.Length).Bytes(packed.ToArray());
        }

        return output.ToArray();
    }

    /// <summary>The two lengths and a raw LZ4 block that holds the body as one run of literals.</summary>
    private static byte[] Lz4(byte[] body)
    {
        var block = new SaveWriter().Byte(0xF0);
        var rest = body.Length - 15;
        for (; rest >= 255; rest -= 255)
        {
            block.Byte(255);
        }

        block.Byte((byte)rest).Bytes(body);
        return new SaveWriter().UInt32((uint)body.Length).UInt32((uint)block.Length).Bytes(block.ToArray()).ToArray();
    }

    internal sealed class TempFile : IDisposable
    {
        public TempFile(byte[] bytes)
        {
            Path = System.IO.Path.GetTempFileName();
            File.WriteAllBytes(Path, bytes);
        }

        public string Path { get; }

        public void Dispose() => File.Delete(Path);
    }
}
