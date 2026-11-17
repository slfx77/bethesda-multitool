using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Formats.Esm.Presentation;

/// <summary>
///     One word for a stage log entry's QSDT byte: the resource key of xEdit's label for it, or null with the value
///     when no definition the repository holds names that value (then the value is shown as a number).
/// </summary>
internal sealed record QuestStageFlagWord(string? LabelKey, byte Value);

/// <summary>
///     The names of a QUST stage log entry's QSDT byte, only where xEdit's definitions in the repository name them
///     (Sample/Reference_Code/TES5Edit/Core). Oblivion, wbDefinitionsTES4.pas:3248: the byte is one boolean,
///     <c>wbInteger(QSDT, 'Complete Quest', itU8, wbBoolEnum)</c>, so 1 is "Complete Quest". Fallout 3,
///     wbDefinitionsFO3.pas:6746-6749, and New Vegas, wbDefinitionsFNV.pas:7448-7450: flags, bit 0x01
///     'Complete Quest', bit 0x02 'Fail Quest'. Any other value (Oblivion) or bit (Fallout 3, New Vegas) has no read
///     name and is returned as its number. These are xEdit's labels; the games' programs were not read for them.
/// </summary>
internal static class QuestStageFlagNames
{
    /// <summary>xEdit's "Complete Quest" (Oblivion's value 1; Fallout 3's and New Vegas's bit 0x01).</summary>
    internal const string CompleteQuestKey = "Quest_StageFlag_CompleteQuest";

    /// <summary>xEdit's "Fail Quest" (Fallout 3's and New Vegas's bit 0x02).</summary>
    internal const string FailQuestKey = "Quest_StageFlag_FailQuest";

    /// <summary>The words of one QSDT byte for a game, lowest bit first; empty for 0.</summary>
    internal static IReadOnlyList<QuestStageFlagWord> Words(byte flags, BethesdaGame game)
    {
        if (flags == 0)
        {
            return [];
        }

        if (game == BethesdaGame.Oblivion)
        {
            return [new QuestStageFlagWord(flags == 1 ? CompleteQuestKey : null, flags)];
        }

        if (game is not (BethesdaGame.Fallout3 or BethesdaGame.FalloutNewVegas))
        {
            return [new QuestStageFlagWord(null, flags)];
        }

        var words = new List<QuestStageFlagWord>();
        for (var bit = 0; bit < 8; bit++)
        {
            var value = (byte)(1 << bit);
            if ((flags & value) == 0)
            {
                continue;
            }

            var key = value switch
            {
                0x01 => CompleteQuestKey,
                0x02 => FailQuestKey,
                _ => null
            };
            words.Add(new QuestStageFlagWord(key, value));
        }

        return words;
    }
}
