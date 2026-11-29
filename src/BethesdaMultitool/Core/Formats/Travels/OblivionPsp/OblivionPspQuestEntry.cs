namespace BethesdaMultitool.Core.Formats.Travels.OblivionPsp;

/// <summary>
///     One distinct quest of an Oblivion PSP pack: a name and one content (<see cref="OblivionPspContentKey" />), with
///     every place that stores it, in pack order. Little-endian data; the model is the first place's.
/// </summary>
/// <remarks>
///     Two places are one entry when their names (the hashed name at Quest +0x00, the bytes before its first 0x00) are
///     equal ordinally and their content keys are equal byte for byte; a name with several contents gives variants
///     numbered by position in the pack, as <see cref="OblivionPspConversationEntry" /> says. Measured (the identity census
///     of 2026-11-17): no quest name has two contents in any build; QUEST1 is stored in two places in 2006-11-21, 2007-1-11,
///     2007-1-31 and 2007-2-1 with one content.
/// </remarks>
internal sealed class OblivionPspQuestEntry
{
    /// <summary>Holds an entry.</summary>
    /// <param name="name">The stored name.</param>
    /// <param name="variant">The variant number, from 1.</param>
    /// <param name="variantCount">How many contents the name has in the pack.</param>
    /// <param name="places">Every place, in pack order (at least one).</param>
    /// <param name="resource">The resource of the first place.</param>
    /// <param name="quest">The quest at the first place.</param>
    /// <param name="content">The content key every place shares.</param>
    internal OblivionPspQuestEntry(string name, int variant, int variantCount, IReadOnlyList<OblivionPspPlace> places,
        OblivionPspQuestResource resource, OblivionPspQuest quest, OblivionPspContentKey content)
    {
        Name = name;
        Variant = variant;
        VariantCount = variantCount;
        Places = places;
        Resource = resource;
        Quest = quest;
        Content = content;
    }

    /// <summary>The name of the hashed name at Quest +0x00, as read.</summary>
    public string Name { get; }

    /// <summary>The variant number: 1 for the content met first in pack order, then 2, 3 and on.</summary>
    public int Variant { get; }

    /// <summary>How many contents the pack stores under this name.</summary>
    public int VariantCount { get; }

    /// <summary>Every place that stores this name with this content, in pack order.</summary>
    public IReadOnlyList<OblivionPspPlace> Places { get; }

    /// <summary>The place met first in pack order.</summary>
    public OblivionPspPlace FirstPlace => Places[0];

    /// <summary>The resource of the first place.</summary>
    public OblivionPspQuestResource Resource { get; }

    /// <summary>The quest as read at the first place (every other place holds the same content).</summary>
    public OblivionPspQuest Quest { get; }

    /// <summary>The content key the places share.</summary>
    public OblivionPspContentKey Content { get; }
}
