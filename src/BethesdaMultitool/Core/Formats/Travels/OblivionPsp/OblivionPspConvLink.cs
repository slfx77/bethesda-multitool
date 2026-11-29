namespace BethesdaMultitool.Core.Formats.Travels.OblivionPsp;

/// <summary>
///     A <c>CONV</c> Action of an Oblivion PSP conversation and the Choice tags filed under the tag it names
///     (<see cref="OblivionPspTextLinks.ConvLinks" />): an equality of stored texts, ordinal, between
///     <see cref="OblivionPspConvCommand.Tag" /> and <see cref="OblivionPspConversationChoice.FiledTag" />.
/// </summary>
/// <remarks>
///     Read (the program reading, rule 11, Read by both, 2007-4-27): the conversation manager files every Choice whose
///     tag has a space under the text after it, and the message's tag selects them exactly, case-sensitive; the word
///     exactly <c>ON</c> offers them and any other word withdraws them. Only resources registered before the message take
///     part, which depends on play: a link here is pack-wide and says nothing about order. Not read for any other build.
///     Open: <see cref="OblivionPspConversationAction.Parameter" /> keeps leading spaces, so <c>CONV  X ON</c> gives an
///     empty tag, which links a tag <c>CONV </c> whose filed text is empty. Rule 11 says "the message's first parameter
///     word"; whether the program skips leading spaces there is not read. Measured: no retail CONV Action text has two
///     spaces.
/// </remarks>
/// <param name="Command">The Action's text occurrence.</param>
/// <param name="Parsed">The command's tag and word.</param>
/// <param name="FiledChoices">The Choice tag occurrences filed under <see cref="OblivionPspConvCommand.Tag" />, in pack order; empty when none.</param>
internal sealed record OblivionPspConvLink(
    OblivionPspTextOccurrence Command,
    OblivionPspConvCommand Parsed,
    IReadOnlyList<OblivionPspTextOccurrence> FiledChoices);
