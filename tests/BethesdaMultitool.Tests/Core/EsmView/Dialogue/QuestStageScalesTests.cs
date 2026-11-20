using BethesdaMultitool.Core.EsmView.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Decoding;
using BethesdaMultitool.Core.Games;
using Xunit;

namespace BethesdaMultitool.Tests.Core.EsmView.Dialogue;

/// <summary>
///     STORY-OB: the story key's scale. The schema parser that reads Oblivion fills no typed quest (its
///     RecordCollection.Quests is empty), so Oblivion's stages are read from each QUST's stored INDX subrecords
///     (signed 16-bit, little-endian; xEdit wbDefinitionsTES4.pas); a parse that fills typed quests gives theirs.
/// </summary>
public sealed class QuestStageScalesTests
{
    private static readonly int[] FlagonStages = [22, 33, 95];
    private static readonly int[] SignedStages = [-1, 10];
    private static readonly int[] TypedStages = [10, 20];
    private static readonly int[] WinnerStages = [10, 50];
    private static readonly byte[] MinusOne = [0xFF, 0xFF];
    private static readonly byte[] OneByte = [0x01];

    /// <summary>
    ///     Oblivion's INDX subrecords in stored order; a stage stored as 0xFFFF is -1. Near miss: 65535 (read
    ///     unsigned), or the CNAM log text's bytes read as a stage.
    /// </summary>
    [Fact]
    public void Oblivion_stages_are_read_from_INDX()
    {
        RawSubrecord[] flagon =
        [
            Sub("EDID", "FGC03Flagon\0"u8.ToArray()), Index(22), Sub("CNAM", "Log.\0"u8.ToArray()), Index(33),
            Index(95)
        ];
        RawSubrecord[] signed = [Sub("INDX", MinusOne), Index(10), Sub("INDX", OneByte)];

        var read = QuestStageScales.FromOblivionSubrecords([(0x100u, flagon), (0x101u, signed)]);

        Assert.Equal(FlagonStages, read[0x100]);
        Assert.Equal(SignedStages, read[0x101]);
    }

    /// <summary>
    ///     The typed quests' stages (Fallout 3 and New Vegas parses fill them); a quest not read gives null. Near
    ///     miss: an empty scale for an unknown quest (which would make every test on it Impossible).
    /// </summary>
    [Fact]
    public void Typed_quests_give_their_stages()
    {
        var records = new RecordCollection
        {
            Game = BethesdaGame.FalloutNewVegas,
            Quests =
            [
                new QuestRecord
                {
                    FormId = 0x200,
                    Stages = [new QuestStage { Index = 10 }, new QuestStage { Index = 20 }]
                }
            ]
        };

        var scales = QuestStageScales.Read(records);

        Assert.Equal(TypedStages, scales.For(0x200));
        Assert.Null(scales.For(0x201));
        Assert.Null(scales.For(null));
    }

    /// <summary>
    ///     A FormID listed twice keeps the record listed LAST, the winner (fix list N1: a merged collection lists the
    ///     later plugin's record in place of the base's): the QUST records and the typed quests alike. Near miss: the
    ///     first record's stages, 10 and 20.
    /// </summary>
    [Fact]
    public void A_quest_listed_twice_keeps_the_last()
    {
        RawSubrecord[] first = [Index(10), Index(20)];
        RawSubrecord[] last = [Index(10), Index(50)];
        var records = new RecordCollection
        {
            Game = BethesdaGame.FalloutNewVegas,
            Quests =
            [
                new QuestRecord { FormId = 0x300, Stages = [Stage(10), Stage(20)] },
                new QuestRecord { FormId = 0x300, Stages = [Stage(10), Stage(50)] }
            ]
        };

        var read = QuestStageScales.FromOblivionSubrecords([(0x100u, first), (0x100u, last)]);

        Assert.Equal(WinnerStages, read[0x100]);
        Assert.Equal(WinnerStages, QuestStageScales.Read(records).For(0x300));
    }

    private static QuestStage Stage(int index) => new() { Index = index };

    private static RawSubrecord Index(short stage) =>
        Sub("INDX", BitConverter.GetBytes(stage));

    private static RawSubrecord Sub(string signature, byte[] data) => new(signature, data);
}
