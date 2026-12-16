using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.SaveGame.Decoding;
using BethesdaMultitool.Core.Formats.SaveGame.Export;
using BethesdaMultitool.Core.Formats.SaveGame.Models;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.SaveGame;

/// <summary>
///     Checks the player's reference and the state of actors near the player in New Vegas saves. Every record is made
///     up; its layout follows the game's own writer, so a record that is not read to its last byte is read wrongly.
/// </summary>
public class SavedPlayerTests
{
    private const byte NoProcess = 0xFF;
    private const byte HighProcess = 0;
    private const byte LowProcess = 3;
    private const uint Inventory = 0x00000020;
    private const uint Animation = 0x10000000;
    private const uint GameOnly = 0x80000000;

    private const string Location = "vrrrnhbb";
    private const string Mobile = "bbbbbbbbnnbbrr";
    private const string Actor = "nbbbbnbnbbbbbbnnnbbbnnbbnbnbnnnrrr";
    private const string Mover = "hhbnbnbbvvnbbbbbnnn" + Location + "r";

    private static readonly SaveRefId Player = Id(0x14);

    [Fact]
    public void ThePlayersRecordIsReadToItsLastByte()
    {
        var save = Save(Player, Animation | Inventory | GameOnly, PlayersRecord());

        var decoded = Decode(save);

        Assert.Empty(decoded.Warnings);
        Assert.Equal(decoded.TotalBytes, decoded.BytesConsumed);
        Assert.Equal((byte)1, decoded.Fields.Single(field => field.Name == "PLAYER_HARDCORE").Value);
        Assert.Equal(7200000, decoded.Fields.Single(field => field.Name == "PLAYER_PLAYING_TIME").Value);
        var player = SavedPlayer.Read(save, new Dictionary<int, DecodedFormData> { [0] = decoded }, []);
        Assert.NotNull(player);
        Assert.Equal(
            [new SavedPlayerValue("Health", 0, 0, -25), new SavedPlayerValue("XP", 1500, 0, 0),
                new SavedPlayerValue("Medicine", 12, 5, 0)], player.Values);
        Assert.Equal(new SaveCarriedItem(Id(0x420A), 3, false, null), Assert.Single(player.Items));
        Assert.Equal(new SavedActiveEffect(Id(0x15169), 1, 2.5f, 240, 60), Assert.Single(player.Effects));
    }

    [Fact]
    public void ThePlayersTablesAreWritten()
    {
        var save = Save(Player, Animation | Inventory | GameOnly, PlayersRecord());

        var reports = SaveReportGenerator.GenerateAllReports(save,
            new Dictionary<int, DecodedFormData> { [0] = Decode(save) }, null);

        Assert.Equal(["Name,Permanent,Temporary,Damage", "Health,0,0,-25", "XP,1500,0,0", "Medicine,12,5,0"],
            Lines("actor_values.csv"));
        Assert.Equal(["FormID,Name,CountChange,Equipped,Health", "0x0000420A,,3,,"], Lines("inventory.csv"));
        Assert.Equal(["FormID,Name,Rank,From", "0x00031DD8,,2,Player", "0x00031DD9,,1,Companion"],
            Lines("perks.csv"));
        Assert.Equal(["FormID,Name", "0x0010A1C7,"], Lines("notes.csv"));
        Assert.Equal(["FormID,Quest,Stage,Entry", "0x00104EAE,,40,1"], Lines("quest_log.csv"));
        Assert.Equal(["FormID,Quest,Objective", "0x00104EAE,,15"], Lines("objectives.csv"));
        Assert.Equal(["FormID,Name,Effect,Magnitude,Duration,Elapsed", "0x00015169,,1,2.5,240,60"],
            Lines("active_effects.csv"));

        string[] Lines(string report) =>
            reports[report].Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
    }

    [Fact]
    public void APlayersRecordWithoutTheTablesIsLeftUnread()
    {
        var save = Save(Player, 0, new byte[1200]);

        var decoded = Decode(save);

        Assert.Equal("PLAYER_DATA", Assert.Single(decoded.Fields).Name);
        Assert.Null(SavedPlayer.Read(save, new Dictionary<int, DecodedFormData> { [0] = decoded }, []));
    }

    [Fact]
    public void AnActorNearThePlayerIsReadToItsLastByte()
    {
        var record = new Record().Put(HighProcess).Zeros(Mobile)
            .Zeros("nnnr") // BaseProcess, no package
            .Zeros("bnrnnnbhffrrrrr").List() // LowProcess
            .Zeros("n") // MiddleLowProcess
            .Zeros("bbbnnnbvnbbbhvbbbbnbnnbbbhnbnnbbnnnnb").Zeros("rrrrn").List().Zeros("r"); // MiddleHighProcess
        record.List([Effect(0x15169, 0)]).Zeros("rrr"); // the effects that act
        record.List([[Id(0x420A), 0, 1, (byte)1, (byte)0, (byte)0, (byte)0, (byte)0, (byte)0]]); // to equip
        record.Zeros("bbbbhnnnnnnnnnnnhhhbvnnnnnnbnbnbnnbnnnbbnnbbnnbnnnnnbbnbnbbnbbbb") // HighProcess
            .Zeros("rrrrrrr").Zeros("rbrbrbrbrbrb").List().List().List();
        record.Put((byte)1) // a conversation with one answer
            .List([["Hello", "line_00", 2, 50, (byte)1, Id(1), Id(2), Id(3)]]).Zeros("hrrrr");
        record.List(); // places to avoid
        record.List([Detection(0x14), Detection(0x15)]).List([Detection(0x14)]);
        record.Put((byte)1).Put(40, Vector, 12.5f, 1, Id(0x14)); // an event that was noticed
        record.Block([1, 2, 3]).Zeros(Actor).Zeros(Mover).Put((byte)0).Zeros("bb");

        var decoded = Decode(Save(Id(0x104C0C), 0, record.Data));

        Assert.Empty(decoded.Warnings);
        Assert.Equal(decoded.TotalBytes, decoded.BytesConsumed);
        Assert.Equal(12.5f, decoded.Fields.Single(field => field.Name == "DET_EVENT_TIME").Value);
        Assert.Equal("\"Hello\"", decoded.Fields.Single(field => field.Name == "Response[0].Text").DisplayValue);
        Assert.Equal(Id(0x15), decoded.Fields.Single(field => field.Name == "DetState[1].Target").Value);
    }

    [Theory]
    [InlineData(0xFF, "", false)]
    [InlineData(2, "r", true)]
    [InlineData(12, "nnfffnfnbbbbnbnnffnsrrr", true)]
    [InlineData(13, "nfnbbnr", true)]
    [InlineData(14, "nfnr", false)]
    [InlineData(16, "", false)]
    public void AnActorsPackageIsReadWithItsProgress(int type, string progress, bool hasList)
    {
        var record = new Record().Put(LowProcess).Zeros(Mobile).Zeros("nnn").Put(Id(0x9F0D3), (byte)type).Zeros(progress);
        if (hasList)
        {
            record.List([type == 12 ? [1, 2, 3, Id(0x14)] : [Id(0x14)]]);
        }

        record.Zeros("nfnr").Zeros("bnrnnnbhffrrrrr").List().Zeros(Actor).Zeros(Mover).Put((byte)0).Zeros("bb");

        var decoded = Decode(Save(Id(0x104C0C), 0, record.Data));

        Assert.Equal(decoded.TotalBytes, decoded.BytesConsumed);
        Assert.Equal("CHARACTER_FIELD_B", decoded.Fields[^1].Name);
        var package = decoded.Fields.Single(field => field.Name == "BASE_PROC_PACKAGE");
        Assert.Equal("Target", package.Children![^1].Name);
    }

    [Fact]
    public void AnActorsValueChangesAreRead()
    {
        object[][] damage = [[(byte)16, -30f], [(byte)25, -100f]];
        var record = new Record().Put(LowProcess).Zeros(Mobile).Zeros("nnnr").Zeros("bnrnnnbhffrrrrr").List()
            .List(damage).Zeros(Actor).List([[Id(0x14), -20]]).List([[(byte)7, 2f]]).List()
            .Zeros(Mover).Put((byte)0).Zeros("bb");

        var decoded = Decode(Save(Id(0x104C0C), 0x00E80000, record.Data));

        Assert.Equal(decoded.TotalBytes, decoded.BytesConsumed);
        Assert.Equal(["Health (AV 16) = -30.00", "PerceptionCondition (AV 25) = -100.00"],
            Entries("ACTOR_DAMAGE_MODIFIERS"));
        Assert.Equal(["0x000014, -20"], Entries("ACTOR_DISPOSITION_MODIFIERS"));
        Assert.Equal(["Endurance (AV 7) = 2.00"], Entries("ACTOR_PERMANENT_MODIFIERS"));

        IEnumerable<string> Entries(string name) =>
            decoded.Fields.Single(field => field.Name == name).Children!.Select(entry => entry.DisplayValue);
    }

    [Fact]
    public void APackageMadeDuringPlayStopsTheRecord()
    {
        var record = new Record().Put(LowProcess).Zeros(Mobile).Zeros("nnn")
            .Put(new SaveRefId(0x800123), (byte)28).Zeros("nnnnnnnnnnnnnnnn");

        var decoded = Decode(Save(Id(0x104C0C), 0, record.Data));

        Assert.Equal("PROCESS_STATE_TAIL", decoded.Fields[^1].Name);
    }

    [Theory]
    [InlineData(0, "")]
    [InlineData(1, "")]
    [InlineData(2, "ff")]
    [InlineData(3, "f")]
    [InlineData(4, Location + "f")]
    [InlineData(7, "ff")]
    public void AnActorOnAPathIsReadToItsLastByte(int request, string ownFields)
    {
        object[][] distantNodes = [[1, Id(5), .. Place]];
        object[][] nodes = [[1, Vector, Id(5), .. Place], [2, Vector, Id(0), .. Place]];
        var record = new Record().Put(NoProcess).Zeros(Mobile).Zeros(Actor).Zeros(Mover)
            .Put((byte)7, (byte)request).Zeros(Location + Location).Zeros("fffffffbbbbbbbfbbvbbbnbb")
            .List([[(byte)0, 1f, 2f, Vector], [(byte)1, 1f, 2f, Vector, Vector]]).Zeros(ownFields)
            .Zeros("bnn").List(distantNodes).List(nodes).List().List([[Id(9)]]) // the path that was found
            .Zeros("nff").Zeros("bb");

        var decoded = Decode(Save(Id(0x104C0C), 0, record.Data));

        Assert.Equal(decoded.TotalBytes, decoded.BytesConsumed);
        var path = decoded.Fields.Single(field => field.Name == "PATH_NODES");
        Assert.Equal(2, path.Children!.Count);
        Assert.Equal("CHARACTER_FIELD_B", decoded.Fields[^1].Name);
    }

    [Fact]
    public void BytesThatNoFieldExplainsAreCounted()
    {
        var record = new Record().Put(NoProcess).Zeros(Mobile).Zeros(Actor).Zeros(Mover).Put((byte)0).Zeros("bb");
        byte[] data = [.. record.Data, 9, 9, 9];

        // The extra data that the flag announces is empty.
        data = [.. data[..2], 0, 0x7C, .. data[2..]];

        var decoded = Decode(Save(Id(0x104C0C), GameOnly, data));

        Assert.Equal(3, decoded.UndecodedBytes);
    }

    private static readonly float[] Vector = [1, 2, 3];
    private static readonly object[] Place = [Vector, Id(1), Id(2), Id(3), 4, (ushort)5, (byte)0, (byte)0];

    private static byte[] PlayersRecord()
    {
        var temporary = new float[77];
        var permanent = new float[77];
        temporary[37] = 5; // Medicine
        permanent[37] = 12;
        permanent[24] = 1500; // experience
        var record = new Record();
        foreach (var number in (float[])[.. temporary, .. permanent, .. new float[77], -25])
        {
            record.Put(number);
        }

        record.Put(NoProcess).List(); // no extra data
        record.List([[Id(0x420A), 3, (byte)0]]); // the inventory, an item without extra data
        record.Zeros(Mobile).Zeros(Actor).Zeros(Mover).Put((byte)8);
        record.Zeros("vvvvvnnfffffnffffffffffffffnnnnbbbbbbbbbfvfr").List(); // how the player moves
        record.Zeros("vnnf").Zeros("bb").Block([1, 2, 3, 4]); // PlayerMover, Character, animation
        record.Zeros("bbbbnfffbbfnbnbbbbfvfnnbfffbf").Put(7200000).Zeros("bbnffnbbbnnffnfnfbbbbbbnfnnnnn");
        record.Zeros("bn").Zeros("rrrrrrrrrrr"); // the next level, then records
        record.List().List([[Id(0x10A1C7)]]).List(); // topics, notes, launcher
        record.List([[Id(0x104C0C), (byte)1, (byte)0]]).List([[Id(0x31DD8), (byte)2]]).List(); // seen, perks, actions
        record.List([[0x1234, 500, (ushort)1]]).List().List().Zeros("nnnnn"); // casinos, cards, deck, caravan
        record.List([[Id(0x104EAE), (byte)40, (byte)1]]).List([[Id(0x104EAE), 15]]);
        record.List([Effect(0x15169, 1)]).Zeros("nff").List([[Id(0x31DD9), (byte)1]]);
        record.Put((byte)1).Zeros("bbnnnnnnnn").List().List().List().List([[Id(0x104C0D)]]);
        return record.Data;
    }

    /// <summary>An effect with five bytes more than the fields that every effect has.</summary>
    private static object[] Effect(uint item, byte index)
    {
        var fields = new Record().Put(60f).Zeros("bbbbb").Put(2.5f, 240f).Zeros("nrrrr").Zeros("n");
        return [Id(item), index, new Counted(34), new Counted(fields.Data.Length), fields.Data];
    }

    private static object[] Detection(uint actor) =>
        [Id(actor), (byte)3, 50, Vector, 12f, (byte)1, (byte)0, (byte)0, 0, (byte)1];

    private static SaveRefId Id(uint record) => new(record == 0 ? 0 : 0x400000 | record);

    private static DecodedFormData Decode(SaveFile save)
    {
        var decoded = ChangedFormDecoder.Decode(save.ChangedForms[0], []);
        Assert.NotNull(decoded);
        return decoded;
    }

    private static SaveFile Save(SaveRefId record, uint flags, byte[] data) => new()
    {
        Header = new SaveFileHeader(),
        Statistics = new SaveStatistics(),
        LocationTable = new FileLocationTable(),
        ChangedForms = [new ChangedForm { RefId = record, ChangeType = 1, ChangeFlags = flags, Data = data }]
    };

    /// <summary>A number in the save's own variable length, or so many zeros in one piece.</summary>
    private sealed record Counted(int Value, int Zeros = 0);

    /// <summary>Writes values as the game does: each followed by a pipe byte.</summary>
    private sealed class Record
    {
        private readonly List<byte> _data = [];

        internal byte[] Data => [.. _data];

        internal Record Put(params object[] values)
        {
            foreach (var value in values)
            {
                _data.AddRange(value switch
                {
                    byte small => [small],
                    ushort medium => BitConverter.GetBytes(medium),
                    int number => BitConverter.GetBytes(number),
                    float number => BitConverter.GetBytes(number),
                    float[] numbers => [.. numbers.SelectMany(BitConverter.GetBytes)],
                    SaveRefId record => [(byte)(record.Raw >> 16), (byte)(record.Raw >> 8), (byte)record.Raw],
                    Counted { Zeros: > 0 } zeros => new byte[zeros.Zeros],
                    Counted count => Count(count.Value),
                    string text => [.. Text(text)],
                    byte[] raw => raw,
                    _ => throw new ArgumentException(value.GetType().Name, nameof(values))
                });
                if (value is not byte[])
                {
                    _data.Add(0x7C);
                }
            }

            return this;
        }

        internal Record Zeros(string kinds)
        {
            foreach (var kind in kinds)
            {
                Put(kind switch
                {
                    'b' => (byte)0,
                    'h' => (ushort)0,
                    'n' => 0,
                    'f' => 0f,
                    'v' => new float[3],
                    'r' => Id(0),
                    's' => new Counted(0, 6),
                    _ => throw new ArgumentException(kinds, nameof(kinds))
                });
            }

            return this;
        }

        internal Record List(params object[][] entries)
        {
            Put(new Counted(entries.Length));
            foreach (var entry in entries)
            {
                Put(entry);
            }

            return this;
        }

        internal Record Block(byte[] data) => Put(new Counted(data.Length), data);

        private static byte[] Count(int value)
        {
            if (value < 64)
            {
                return [(byte)(value << 2)];
            }

            var bytes = new byte[2];
            BinaryPrimitives.WriteUInt16LittleEndian(bytes, (ushort)((value << 2) | 1));
            return bytes;
        }

        private static IEnumerable<byte> Text(string text) =>
            [.. BitConverter.GetBytes((ushort)text.Length), 0x7C, .. System.Text.Encoding.ASCII.GetBytes(text)];
    }
}
