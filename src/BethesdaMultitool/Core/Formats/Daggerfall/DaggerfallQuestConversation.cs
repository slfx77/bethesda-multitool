using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Vfs;
using Slfx77.Multitool.Core.Documents;

namespace BethesdaMultitool.Core.Formats.Daggerfall;

/// <summary>A quest's browsable steps. Message IDs are local to this quest.</summary>
internal sealed record DaggerfallQuestConversation(string Stem, string Title,
    IReadOnlyList<DaggerfallConversationStep> Steps)
{
    internal bool OffersOnLoadInGame { get; init; }

    /// <summary>Reads named loose pairs using the same admission checks as the asset preview.</summary>
    internal static List<DaggerfallQuestConversation> ReadOffers(string dataRoot, IReadOnlyList<string> quests,
        DaggerfallQbnBuild build, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var files = new LooseFileSystem(dataRoot);
        var counts = files.TryReadAllBytesBounded(DaggerfallQbnOpcodes.CountFileName,
            DaggerfallQuestPreviewLimits.CountBytes);
        var opcodes = counts is null
            ? DaggerfallQbnOpcodes.ForBuild(build)
            : DaggerfallQbnOpcodes.FromCountDat(counts.Data, build);
        var result = new List<DaggerfallQuestConversation>();
        foreach (var stem in quests)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!OffersOnLoad(stem))
            {
                continue;
            }

            try
            {
                var program = files.TryReadAllBytesBounded(stem + ".QBN", DaggerfallQuestPreviewLimits.HalfBytes);
                var text = files.TryReadAllBytesBounded(stem + ".QRC", DaggerfallQuestPreviewLimits.HalfBytes);
                if (program is null || text is null)
                {
                    continue;
                }

                DaggerfallQuestPreviewLimits.Measure(program.Data, text.Data, cancellationToken);
                var quest = DaggerfallQuestFile.Create(stem, text.Data, program.Data, opcodes);
                if (FromOffer(quest) is { } conversation)
                {
                    result.Add(conversation);
                }
            }
            catch (Exception exception) when (exception is InvalidDataException or IOException
                                               or UnauthorizedAccessException)
            {
                // One invalid or unavailable pair contributes no conversation.
            }
        }

        return result;
    }

    /// <summary>The later executable's loader tests the first and sixth characters of the eight-byte name.</summary>
    internal static bool OffersOnLoad(string stem)
    {
        ArgumentNullException.ThrowIfNull(stem);
        if (stem.Length != 8 || char.ToUpperInvariant(stem[0]) == 'S')
        {
            return false;
        }

        return "TUVWXYZ123456789".Contains(char.ToUpperInvariant(stem[0])) || char.ToUpperInvariant(stem[5]) == 'Y';
    }

    /// <summary>Projects the later program and its unambiguous authored messages.</summary>
    internal static DaggerfallQuestConversation? FromOffer(DaggerfallQuestFile quest)
    {
        ArgumentNullException.ThrowIfNull(quest);
        if (quest.Program is null || quest.Text is not { } text || !OffersOnLoad(quest.Name))
        {
            return null;
        }

        var messages = text.Records.Where(r => r.Id is 1000 or 1001 or 1002).ToLookup(r => r.Id);
        var offer = Variants(1000);
        if (offer.Count == 0)
        {
            return null;
        }

        List<DaggerfallConversationStep> steps = [];
        List<int> next = [];
        steps.Add(new DaggerfallConversationStep(1000, DocumentText.Resource("Dialogue_Daggerfall_Offer"),
            offer, next, DocumentText.Resource("Dialogue_Daggerfall_OnLoad")));
        AddOutcome(1002, "Dialogue_Daggerfall_Accept");
        AddOutcome(1001, "Dialogue_Daggerfall_Decline");
        return new DaggerfallQuestConversation(quest.Name, quest.Name, steps) { OffersOnLoadInGame = true };

        IReadOnlyList<string> Variants(int id)
        {
            var records = messages[id].Take(2).ToArray();
            return records.Length == 1 ? [.. records[0].Subrecords.Where(line => line.Length > 0)] : [];
        }

        void AddOutcome(int id, string labelKey)
        {
            if (Variants(id) is { Count: > 0 } variants)
            {
                steps.Add(new DaggerfallConversationStep(id, DocumentText.Resource(labelKey), variants, []));
                next.Add(id);
            }
        }
    }
}

/// <summary>A message's alternatives and choices, or a named topic without a spoken line.</summary>
internal sealed record DaggerfallConversationStep(int MessageId, DocumentText Label, IReadOnlyList<string> Variants,
    IReadOnlyList<int> NextMessages, DocumentText? Condition = null);
