using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;

internal static class StarfieldSharedResponses
{
    // Follow one stored DNAM only. Missing, self-referential or textless targets keep their reference.
    internal static IReadOnlyList<DialogueResponse> For(DialogueRecord info,
        IReadOnlyDictionary<uint, DialogueRecord>? sharedTargets)
    {
        if (info.Responses.Count == 0 && info.SharedInfoFormId is { } shared && shared != 0 && shared != info.FormId &&
            sharedTargets is not null && sharedTargets.TryGetValue(shared, out var target))
        {
            return target.Responses;
        }
        return info.Responses;
    }

    internal static Dictionary<uint, DialogueRecord>? Index(RecordCollection result,
        IEnumerable<DialogueRecord> owners)
    {
        if (result.Game != BethesdaGame.Starfield)
        {
            return null;
        }
        var shared = owners.Where(info => info.SharedInfoFormId is > 0)
            .Select(info => info.SharedInfoFormId!.Value).ToHashSet();
        if (shared.Count == 0)
        {
            return null;
        }
        return result.Dialogues.Where(info => shared.Contains(info.FormId))
            .DistinctBy(info => info.FormId).ToDictionary(info => info.FormId);
    }
}
