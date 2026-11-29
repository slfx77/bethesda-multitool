namespace BethesdaMultitool.Core.Formats.Travels.OblivionPsp;

/// <summary>
///     One distinct conversation of an Oblivion PSP pack: a name and one content (<see cref="OblivionPspContentKey" />),
///     with every place that stores it, in pack order. Little-endian data; the model is the first place's.
/// </summary>
/// <remarks>
///     <para>
///         Two places are one entry when their names are equal ordinally (byte for byte, case-sensitive) and their content
///         keys are equal byte for byte. A name stored with several contents gives several entries, numbered by position
///         in the pack: the content met first keeps variant 1, the next is variant 2, and so on. Measured (the identity
///         census of 2026-11-17): three names have two contents in each of 2007-1-11, 2007-1-31, 2007-2-1 and 2007-4-27
///         (Opening_Scene, Q2_TALK1, Q3_TALK1), none in 2006-11-21. Another build may store them in another order, so a
///         variant number is a position, never an identity of its own.
///     </para>
///     <para>
///         The index of a record built from an entry belongs to the records (it is not kept here).
///     </para>
/// </remarks>
internal sealed class OblivionPspConversationEntry
{
    /// <summary>Holds an entry.</summary>
    /// <param name="name">The stored name.</param>
    /// <param name="variant">The variant number, from 1.</param>
    /// <param name="variantCount">How many contents the name has in the pack.</param>
    /// <param name="places">Every place, in pack order (at least one).</param>
    /// <param name="resource">The resource of the first place.</param>
    /// <param name="conversation">The conversation at the first place.</param>
    /// <param name="content">The content key every place shares.</param>
    internal OblivionPspConversationEntry(string name, int variant, int variantCount,
        IReadOnlyList<OblivionPspPlace> places, OblivionPspConversationResource resource,
        OblivionPspConversation conversation, OblivionPspContentKey content)
    {
        Name = name;
        Variant = variant;
        VariantCount = variantCount;
        Places = places;
        Resource = resource;
        Conversation = conversation;
        Content = content;
    }

    /// <summary>The name at Conversation +0x08, as read (the bytes before its first 0x00, Latin-1).</summary>
    public string Name { get; }

    /// <summary>The variant number: 1 for the content met first in pack order, then 2, 3 and on.</summary>
    public int Variant { get; }

    /// <summary>How many contents the pack stores under this name (1 for most names).</summary>
    public int VariantCount { get; }

    /// <summary>Every place that stores this name with this content, in pack order.</summary>
    public IReadOnlyList<OblivionPspPlace> Places { get; }

    /// <summary>The place met first in pack order.</summary>
    public OblivionPspPlace FirstPlace => Places[0];

    /// <summary>The resource of the first place: its family, container and target helpers apply to <see cref="Conversation" />.</summary>
    public OblivionPspConversationResource Resource { get; }

    /// <summary>The conversation as read at the first place (every other place holds the same content).</summary>
    public OblivionPspConversation Conversation { get; }

    /// <summary>The content key the places share.</summary>
    public OblivionPspContentKey Content { get; }
}
