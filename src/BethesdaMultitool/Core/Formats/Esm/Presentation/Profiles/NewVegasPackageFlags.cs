using BethesdaMultitool.Core.Formats.Esm.Parsing.Handlers;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Formats.Esm.Presentation.Profiles;

internal static class NewVegasPackageFlags
{
    internal static IEnumerable<RecordDetailEntry> Entries(
        BethesdaGame game, byte? type, ushort? behavior, ushort? guard)
    {
        if (game != BethesdaGame.FalloutNewVegas)
        {
            yield break;
        }

        // The GECK interrupt dialog binds this box to +6 in both known PKDT layouts.
        if (behavior is { } interrupt)
        {
            if (AiRecordHandler.SanitizeFlags16(interrupt) != interrupt)
            {
                yield return RecordDetailHelpers.Scalar("Interrupt flags", $"0x{interrupt:X4}") with { IsAdvanced = true };
            }
            else if ((interrupt & 0x0100) != 0)
            {
                yield return RecordDetailHelpers.Scalar("Interrupt flags", $"0x{interrupt:X4} (Avoid Radiation)");
            }
        }

        if (type != 14 || guard is not { } flags)
        {
            yield break;
        }

        var hex = $"0x{flags:X4}";
        if (AiRecordHandler.SanitizeFlags16(flags) != flags)
        {
            yield return RecordDetailHelpers.Scalar("Guard flags", hex) with { IsAdvanced = true };
            yield break;
        }

        // Dialog 3301 has two independent pairs of radio buttons. Mask 8 remains unnamed.
        var names = new List<string>
        {
            (flags & 0x0002) == 0 ? "Near Reference" : "Linked Ref",
            (flags & 0x0004) == 0 ? "Remain Near Guard Location" : "Remain Near Reference to Guard"
        };
        for (var mask = 1; mask <= ushort.MaxValue; mask <<= 1)
        {
            if (mask is not (2 or 4) && (flags & mask) != 0)
            {
                names.Add($"0x{mask:X4}");
            }
        }

        var meaning = string.Join(", ", names);
        yield return RecordDetailHelpers.Scalar("Guard flags", $"{hex} ({meaning})") with
        {
            CodeText = hex,
            CodeMeaning = meaning
        };
    }
}
