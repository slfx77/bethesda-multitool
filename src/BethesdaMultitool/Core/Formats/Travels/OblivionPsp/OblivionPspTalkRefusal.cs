namespace BethesdaMultitool.Core.Formats.Travels.OblivionPsp;

/// <summary>
///     A conversation or quest resource of an Oblivion PSP pack that <see cref="OblivionPspTalkResources" /> did not read,
///     and why: the reader's refusal (<see cref="OblivionPspConversationReader" />, <see cref="OblivionPspQuestReader" />),
///     or a content key that could not be made (<see cref="OblivionPspContentKey" />). A refused resource adds no place:
///     a resource is read whole or not at all.
/// </summary>
/// <param name="Payload">The scanned payload, with its member, member index and resource ordinal.</param>
/// <param name="Reason">The reason, one or two sentences.</param>
internal sealed record OblivionPspTalkRefusal(OblivionPspBlockPayload Payload, string Reason);
