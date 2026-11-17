using System.IO.MemoryMappedFiles;
using BethesdaMultitool.Core.EsmView.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using BethesdaMultitool.Core.Formats.Esm.Parsing;
using BethesdaMultitool.Core.Games;
using Xunit;
using static BethesdaMultitool.Tests.Helpers.EsmTestRecordBuilder;

namespace BethesdaMultitool.Tests.Core.EsmView.Dialogue;

/// <summary>
///     NV-INFO-FLAGS: <see cref="StoredInfoFlags" />, the one accessor every surface reads a response's flags from.
///     The Fallout 3 / New Vegas plugin parser keeps INFO DATA only in SerializedInfoData and never sets InfoFlags,
///     so before this every plugin response read flags 0. Each test names the near miss it fails on. Synthetic records
///     only.
/// </summary>
public sealed class StoredInfoFlagsTests
{
    private const uint InfoFormId = 0x0010E001;

    /// <summary>The New Vegas names of Flags 1 0x27 and Flags 2 0x31, in bit order.</summary>
    private static readonly string[] NewVegasWords0x27And0x31 =
    [
        "Goodbye", "Random", "Say Once", "Random End", "Say Once a Day", "Low Intelligence",
        "High Intelligence"
    ];

    /// <summary>Fallout 3's words for Flags 2 0x31: its schema names only 0x01.</summary>
    private static readonly string[] Fallout3Words0x31 = ["Say Once a Day", "0x10", "0x20"];

    /// <summary>The New Vegas names of the model's 0x41.</summary>
    private static readonly string[] GoodbyeRunForRumors = ["Goodbye", "Run for Rumors"];

    [Fact]
    public void A_New_Vegas_plugin_response_reads_Goodbye_and_Say_Once_from_DATA_while_InfoFlags_is_0()
    {
        var info = Plugin(0x05, 0x00);

        var stored = StoredInfoFlags.For(info, BethesdaGame.FalloutNewVegas);

        // Near miss: the model's InfoFlags, which the plugin parser leaves 0 (today's reading).
        Assert.False(info.IsGoodbye);
        Assert.False(info.IsSayOnce);
        Assert.True(stored.IsGoodbye);
        Assert.True(stored.IsSayOnce);
        Assert.False(stored.IsRandom);
        Assert.Equal<byte>(0x05, stored.Flags1);
    }

    /// <summary>
    ///     The bits as the program tests them (VERIFY.md X-1): 0x04 Say Once, 0x10 Info Refusal, 0x20 Random End. Near
    ///     miss: the old note's mapping (PDB_Runtime_Structures.md line 475: Random End 0x04, Say Once 0x10).
    /// </summary>
    [Theory]
    [InlineData(0x04, true, false, false)]
    [InlineData(0x10, false, true, false)]
    [InlineData(0x20, false, false, true)]
    public void Say_Once_Info_Refusal_and_Random_End_are_the_bits_the_program_tests(int flags1, bool sayOnce,
        bool infoRefusal, bool randomEnd)
    {
        var stored = StoredInfoFlags.For(Plugin((byte)flags1, 0x00), BethesdaGame.FalloutNewVegas);

        Assert.Equal(sayOnce, stored.IsSayOnce);
        Assert.Equal(infoRefusal, stored.IsInfoRefusal);
        Assert.Equal(randomEnd, stored.IsRandomEnd);
    }

    [Fact]
    public void Random_and_Random_End_are_two_bits()
    {
        var randomEnd = StoredInfoFlags.For(Plugin(0x22, 0x00), BethesdaGame.FalloutNewVegas);
        var random = StoredInfoFlags.For(Plugin(0x02, 0x00), BethesdaGame.FalloutNewVegas);

        // Near miss: Random End read as Say Once, or Random read as ending the run.
        Assert.True(randomEnd.IsRandom);
        Assert.True(randomEnd.IsRandomEnd);
        Assert.False(randomEnd.IsSayOnce);
        Assert.True(random.IsRandom);
        Assert.False(random.IsRandomEnd);
    }

    [Fact]
    public void Say_Once_a_Day_is_Flags_2_bit_0x01_not_Flags_1()
    {
        var day = StoredInfoFlags.For(Plugin(0x00, 0x01), BethesdaGame.FalloutNewVegas);
        var darken = StoredInfoFlags.For(Plugin(0x00, 0x02), BethesdaGame.FalloutNewVegas);

        // Near misses: Flags 2 read as Flags 1 (0x01 would be Goodbye), or Always Darken (0x02) as Say Once a Day.
        Assert.True(day.IsSayOnceADay);
        Assert.False(day.IsGoodbye);
        Assert.Equal<byte>(0x01, day.Flags2);
        Assert.False(darken.IsSayOnceADay);
        Assert.Equal<byte>(0x02, darken.Flags2);
    }

    [Fact]
    public void A_dump_response_without_DATA_reads_the_runtime_flags()
    {
        var dump = new DialogueRecord { FormId = InfoFormId, InfoFlags = 0x01, InfoFlagsExt = 0x01 };

        var stored = StoredInfoFlags.For(dump, BethesdaGame.FalloutNewVegas);

        // Near miss: DATA required, so a dump's runtime INFO would read 0.
        Assert.True(stored.IsGoodbye);
        Assert.True(stored.IsSayOnceADay);
    }

    [Fact]
    public void A_three_byte_DATA_keeps_its_Flags_1_and_takes_Flags_2_from_the_model()
    {
        // Fallout 3's master stores 634 INFO DATA of three bytes (measured November 17, 2026): no Flags 2 byte. The
        // model's second byte is set so the test sees where Flags 2 comes from.
        var info = new DialogueRecord
        {
            FormId = InfoFormId,
            InfoFlagsExt = 0x02,
            SerializedInfoData = InfoSerializedData.TryRead([0x00, 0x00, 0x04])
        };

        var stored = StoredInfoFlags.For(info, BethesdaGame.Fallout3);

        // Near miss: a missing DATA byte read as 0.
        Assert.True(stored.IsSayOnce);
        Assert.Equal<byte>(0x02, stored.Flags2);
    }

    /// <summary>
    ///     A dump record that carries both a carved DATA and runtime flags (DialogueRuntimeMerger) reads DATA. Near
    ///     miss: the runtime flags win.
    /// </summary>
    [Fact]
    public void DATA_wins_over_the_runtime_flags_when_a_record_carries_both()
    {
        var info = Plugin(0x04, 0x00) with { InfoFlags = DialogueRecord.GoodbyeFlag, InfoFlagsExt = 0x01 };

        var stored = StoredInfoFlags.For(info, BethesdaGame.FalloutNewVegas);

        Assert.Equal<byte>(0x04, stored.Flags1);
        Assert.Equal<byte>(0x00, stored.Flags2);
    }

    /// <summary>
    ///     The one word list (fix list R1): every set bit of Flags 1, then of Flags 2, in bit order, by the name the
    ///     game's generated schema gives (what <c>show</c> prints for these two games). Near misses: the old
    ///     per-surface words ("SayOnce", "RandomEnd"), a list that leaves Flags 2 out, and a bit dropped for want of a
    ///     name.
    /// </summary>
    [Fact]
    public void Words_name_every_set_bit_of_both_bytes_in_bit_order()
    {
        var newVegas = StoredInfoFlags.For(Plugin(0x27, 0x31), BethesdaGame.FalloutNewVegas);
        var fallout3 = StoredInfoFlags.For(Plugin(0x00, 0x31), BethesdaGame.Fallout3);

        Assert.Equal(NewVegasWords0x27And0x31, newVegas.Words(BethesdaGame.FalloutNewVegas));
        // Fallout 3's schema names only Flags 2 0x01 and 0x02: the others print as their hex value.
        Assert.Equal(Fallout3Words0x31, fallout3.Words(BethesdaGame.Fallout3));
        Assert.Empty(StoredInfoFlags.For(Plugin(0x00, 0x00), BethesdaGame.FalloutNewVegas)
            .Words(BethesdaGame.FalloutNewVegas));
    }

    /// <summary>
    ///     Every other game's flags are the model's, in DialogueRecord's layout (New Vegas's), so they take New Vegas's
    ///     names. Near miss: no table for the game, every bit as hex.
    /// </summary>
    [Fact]
    public void An_Oblivion_response_is_named_by_the_model_layout()
    {
        var info = new DialogueRecord { FormId = InfoFormId, InfoFlags = 0x41 };

        Assert.Equal(GoodbyeRunForRumors,
            StoredInfoFlags.For(info, BethesdaGame.Oblivion).Words(BethesdaGame.Oblivion));
    }

    [Fact]
    public void Fallout_3_reads_DATA_as_New_Vegas_does()
    {
        var info = Plugin(0x01, 0x01);

        var stored = StoredInfoFlags.For(info, BethesdaGame.Fallout3);

        // Near miss: the DATA branch for New Vegas only.
        Assert.True(stored.IsGoodbye);
        Assert.True(stored.IsSayOnceADay);
    }

    [Theory]
    [InlineData(BethesdaGame.Oblivion)]
    [InlineData(BethesdaGame.Skyrim)]
    [InlineData(BethesdaGame.Morrowind)]
    [InlineData(BethesdaGame.Unknown)]
    public void Every_other_game_keeps_InfoFlags(BethesdaGame game)
    {
        // A record carrying both, so the test sees which one is read: InfoFlags Say Once, DATA Goodbye.
        var info = Plugin(0x01, 0x00) with { InfoFlags = DialogueRecord.SayOnceFlag };

        var stored = StoredInfoFlags.For(info, game);

        // Near miss: DATA read for every game.
        Assert.True(stored.IsSayOnce);
        Assert.False(stored.IsGoodbye);
    }

    /// <summary>
    ///     The real parser on synthetic INFO bytes: DATA 00 00 01 00 is Goodbye through the accessor, and the
    ///     converter's input (InfoFlags, the dmp to-esm builder's goodbye test) stays 0, as InfoSerializedData says.
    /// </summary>
    [Fact]
    public void A_parsed_plugin_INFO_is_Goodbye_through_the_accessor_and_leaves_InfoFlags_0()
    {
        var info = Assert.Single(ParseInfo(GoodbyeInfoBytes()));

        Assert.True(StoredInfoFlags.For(info, BethesdaGame.FalloutNewVegas).IsGoodbye);
        Assert.Equal<byte>(0, info.InfoFlags);
        Assert.False(info.IsGoodbye);
    }

    /// <summary>A New Vegas plugin INFO as the parser leaves it: DATA in SerializedInfoData, InfoFlags 0.</summary>
    internal static DialogueRecord Plugin(byte flags1, byte flags2)
    {
        return new DialogueRecord
        {
            FormId = InfoFormId,
            EditorId = "SyntheticInfo",
            SerializedInfoData = InfoSerializedData.TryRead([0x00, 0x00, flags1, flags2])
        };
    }

    /// <summary>One plugin INFO's bytes: EDID, DATA (type Topic, Flags 1 Goodbye), one response.</summary>
    internal static byte[] GoodbyeInfoBytes()
    {
        return BuildRecordBytes(InfoFormId, "INFO", false,
            ("EDID", NullTermString("SyntheticInfo")),
            ("DATA", new byte[] { 0x00, 0x00, 0x01, 0x00 }),
            ("NAM1", NullTermString("Welcome to Novac.")));
    }

    /// <summary>Runs the plugin parser over one INFO's bytes (as InfoRecordDetailTests does).</summary>
    internal static List<DialogueRecord> ParseInfo(byte[] recordBytes)
    {
        var mainRecord = MakeRecord("INFO", InfoFormId, 0, (uint)(recordBytes.Length - 24));
        var scanResult = MakeScanResult([mainRecord]);

        using var mmf = MemoryMappedFile.CreateNew(null, recordBytes.Length);
        using var accessor = mmf.CreateViewAccessor(0, recordBytes.Length);
        accessor.WriteArray(0, recordBytes, 0, recordBytes.Length);

        var parser = new RecordParser(scanResult, new Dictionary<uint, string>(), accessor, recordBytes.Length);
        return parser.ParseDialogue();
    }
}
