using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using BethesdaMultitool.Core.Formats.Esm.Presentation;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.EsmView.Dialogue;

/// <summary>
///     The flags a dialogue response (INFO) stores, read where each game's records keep them: the one place every
///     surface that prints a response's flags reads them from (the Dialogue tab's rows, end lines and replies, the
///     record details, the CLI's dialogue output, the GECK and CSV reports).
///     <para>
///         Per game. Fallout 3 and New Vegas: the INFO's DATA subrecord as the plugin stores it
///         (<see cref="DialogueRecord.SerializedInfoData" />: Flags 1 is DATA byte 2, Flags 2 is DATA byte 3), and the
///         model's <see cref="DialogueRecord.InfoFlags" /> / <see cref="DialogueRecord.InfoFlagsExt" /> where DATA
///         was not read or ends before the byte (a memory dump's runtime INFO carries only those; a Fallout 3 DATA of
///         three bytes has no Flags 2). Every other game: the model's flags, which its extractor sets (Oblivion,
///         Skyrim remapped onto this layout, Fallout 4, Morrowind's Goodbye), and so does
///         <see cref="BethesdaGame.Unknown" />, a caller that does not state the game. A dump record that carries both
///         a carved DATA and runtime flags (DialogueRuntimeMerger) reads DATA: read right, the two are the same bytes
///         of the same record (the runtime TESTopicInfo's +0x35 and +0x36 hold DATA's Flags 1 and Flags 2).
///     </para>
///     <para>
///         ONE word list (<see cref="Words" />): every set bit of Flags 1, then of Flags 2, in bit order, by the
///         Fallout 3 or New Vegas generated schema's name (DialogueInfoDetailBuilder.FlagNames, the table <c>show</c>
///         prints Fallout 3 and New Vegas DATA by; a bit it does not name prints as its hex value, "0x40"). Fallout 3
///         is named by Fallout3Schema; every other game by New Vegas's: its flags are the model's, which its extractor
///         sets in DialogueRecord's layout (Oblivion 0x01 to 0x40; Skyrim 0x01, 0x02, 0x04, 0x20; Fallout 4 and Fallout
///         76 0x02, 0x04, 0x20; Morrowind 0x01; none sets the second byte), so the names name those bits. For those
///         games <c>show</c> prints the model's flags as hex only (it has no table for them), while the tab's Details,
///         the CLI and the reports print the names. Every surface that prints flag words prints this list: the Details
///         Flags and Extended Flags rows, <c>dialogue topic</c> and <c>dialogue npc</c>, dialogue.csv,
///         dialogue_report.txt, dialogue_tree.txt and the structured report. THE ONE EXCEPTION: the conversation row up
///         front shows only "Goodbye" and "Say once" (its localized words; the owner's word of November 17: minimal
///         information up front, the details expandable), and its Details hold the whole list.
///     </para>
///     <para>
///         Why not InfoFlags alone: the Fallout 3 / New Vegas plugin parser keeps DATA only in SerializedInfoData and
///         never sets InfoFlags (InfoSerializedData's own comment: those drive <c>dmp to-esm</c>), so before this
///         every plugin response read 0 and showed no Goodbye or Say Once anywhere.
///     </para>
///     <para>
///         The bit meanings, New Vegas, as the game's Xbox 360 program of August 22, 2010 was read and checked by a
///         second reader (DIALOGUE-SYSTEM-RE L1-NV, VERIFY.md X-1 and its rules 5, 8, 12, 13): the program tests
///         Flags 1 0x04 (Say Once: a said response is refused), 0x10 (Info Refusal: never marked said), 0x20
///         (Random End: ends the walk), 0x02 (Random: joins the pool), 0x01 (Goodbye: a greeting with it ends the
///         menu), 0x08 (Run Immediately: not marked said again at its end) and 0x40 (Run for Rumors: not marked said
///         when picked); 0x80 Speech Challenge was not read. Flags 2: 0x01 (Say Once a Day, per speaker) and 0x10,
///         0x20 (tested against the player's Intelligence) are tested; 0x02 Always Darken was not read. Every NAME
///         is the editor's (xEdit, the generated schema). An old note in PDB_Runtime_Structures.md ("RandomEnd 0x04,
///         SayOnce 0x10") was wrong for this byte (corrected by 0ecbb6bb8). Fallout 3: nothing was read in its program;
///         its bits are the generated Fallout3Schema's labels, the same layout, which names only Flags 2 0x01, 0x02.
///     </para>
/// </summary>
internal readonly record struct StoredInfoFlags(byte Flags1, byte Flags2)
{
    /// <summary>Flags 2 0x01, Say Once a Day.</summary>
    internal const byte SayOnceADayFlag = 0x01;

    /// <summary>Flags 2 0x02, Always Darken (the editor's name).</summary>
    internal const byte AlwaysDarkenFlag = 0x02;

    /// <summary>Flags 2 0x10, Low Intelligence (xEdit's name; New Vegas only).</summary>
    internal const byte LowIntelligenceFlag = 0x10;

    /// <summary>Flags 2 0x20, High Intelligence (xEdit's name; New Vegas only).</summary>
    internal const byte HighIntelligenceFlag = 0x20;

    /// <summary>Flags 1 0x01, Goodbye.</summary>
    internal bool IsGoodbye => (Flags1 & DialogueRecord.GoodbyeFlag) != 0;

    /// <summary>Flags 1 0x02, Random.</summary>
    internal bool IsRandom => (Flags1 & DialogueRecord.RandomFlag) != 0;

    /// <summary>Flags 1 0x04, Say Once.</summary>
    internal bool IsSayOnce => (Flags1 & DialogueRecord.SayOnceFlag) != 0;

    /// <summary>Flags 1 0x08, Run Immediately.</summary>
    internal bool IsRunImmediately => (Flags1 & DialogueRecord.RunImmediatelyFlag) != 0;

    /// <summary>Flags 1 0x10, Info Refusal.</summary>
    internal bool IsInfoRefusal => (Flags1 & DialogueRecord.InfoRefusalFlag) != 0;

    /// <summary>Flags 1 0x20, Random End.</summary>
    internal bool IsRandomEnd => (Flags1 & DialogueRecord.RandomEndFlag) != 0;

    /// <summary>Flags 1 0x40, Run for Rumors.</summary>
    internal bool IsRunForRumors => (Flags1 & DialogueRecord.RunForRumorsFlag) != 0;

    /// <summary>Flags 1 0x80, Speech Challenge.</summary>
    internal bool IsSpeechChallenge => (Flags1 & DialogueRecord.SpeechChallengeFlag) != 0;

    /// <summary>Flags 2 0x01, Say Once a Day.</summary>
    internal bool IsSayOnceADay => (Flags2 & SayOnceADayFlag) != 0;

    /// <summary>
    ///     The one word list: the names of every set bit of Flags 1, then of Flags 2, in bit order, by the Fallout 3
    ///     or New Vegas schema's names for <paramref name="game" /> (see the type's comment). Empty when no bit is set.
    /// </summary>
    internal IReadOnlyList<string> Words(BethesdaGame game) => [.. Flags1Words(game), .. Flags2Words(game)];

    /// <summary>The names of the set bits of Flags 1 (<see cref="Words" />'s first part).</summary>
    internal IReadOnlyList<string> Flags1Words(BethesdaGame game) =>
        DialogueInfoDetailBuilder.FlagNames(Flags1, InfoSerializedData.Flags1Offset, NamesFor(game));

    /// <summary>The names of the set bits of Flags 2 (<see cref="Words" />'s second part).</summary>
    internal IReadOnlyList<string> Flags2Words(BethesdaGame game) =>
        DialogueInfoDetailBuilder.FlagNames(Flags2, InfoSerializedData.Flags2Offset, NamesFor(game));

    /// <summary>The flags <paramref name="info" /> stores, read where <paramref name="game" /> keeps them.</summary>
    internal static StoredInfoFlags For(DialogueRecord info, BethesdaGame game)
    {
        ArgumentNullException.ThrowIfNull(info);
        return game switch
        {
            BethesdaGame.Fallout3 or BethesdaGame.FalloutNewVegas => FromData(info),
            _ => FromModel(info)
        };
    }

    /// <summary>Fallout 3 and New Vegas: DATA bytes 2 and 3 when read; where DATA lacks a byte, the model's.</summary>
    private static StoredInfoFlags FromData(DialogueRecord info)
    {
        return info.SerializedInfoData is { } data
            ? new StoredInfoFlags(data.Flags1 ?? info.InfoFlags, data.Flags2 ?? info.InfoFlagsExt)
            : FromModel(info);
    }

    private static StoredInfoFlags FromModel(DialogueRecord info)
    {
        return new StoredInfoFlags(info.InfoFlags, info.InfoFlagsExt);
    }

    /// <summary>Whose names the bits take: Fallout 3's own; every other game New Vegas's (the model layout).</summary>
    private static BethesdaGame NamesFor(BethesdaGame game)
    {
        return game == BethesdaGame.Fallout3 ? BethesdaGame.Fallout3 : BethesdaGame.FalloutNewVegas;
    }
}
