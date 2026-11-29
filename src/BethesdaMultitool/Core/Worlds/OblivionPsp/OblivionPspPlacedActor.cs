using BethesdaMultitool.Core.Formats.Travels.OblivionPsp;

namespace BethesdaMultitool.Core.Worlds.OblivionPsp;

/// <summary>
///     One placed spawner of an Oblivion PSP zone member: an entity of class <c>CLootableSpawner</c> (2006-6-9:
///     <c>CGenericSpawner</c>) in a member whose class registry declares a <c>CZone</c>, with the stored values BMT
///     names. A spawner names a template member of the pack. As read in the 2007-1-31 program, it creates a character
///     from that template when it hears its trigger, at most a stored number of times, and its whole block becomes the
///     character's data; the 2007-4-27 and 2006-11-21 programs read the block into the character the same way. The
///     other builds' programs were not read for this (June: only that its spawn passes its block)
///     (docs/formats/reference/oblivion-psp.md, the rules Q1a, Q4 and Q5).
/// </summary>
/// <remarks>
///     Every named value is the stored value at its index, read in that index's kind (<see cref="OblivionPspCommandValue" />);
///     an empty text is null, except <c>TemplateText</c> (empty when stored empty, null without a layout) and
///     <c>FixedMessages</c> (every slot of the range, an empty one as an empty text). With no layout (<c>Layout</c> null) the <c>CGenericSpawner</c> values (the template, the
///     conversation name, the start message, the listener slots, the fixed messages, the despawn, behavior and effect
///     names) are null or empty and every command stays in <c>Commands</c> by section and index.
/// </remarks>
/// <param name="ZoneMember">The zone member's name.</param>
/// <param name="ZoneMemberIndex">The zone member's index in the pack's record table.</param>
/// <param name="EntityOrdinal">The entity's ordinal among the member's entities.</param>
/// <param name="EntityGuid">The entity's GUID.</param>
/// <param name="EntityClass">The entity's class.</param>
/// <param name="Name">The <c>CBaseBehaviour</c> 0 text as stored (<c>1</c> and <c>3</c> kept), empty when the entity has none.</param>
/// <param name="Matrix">The placement (<c>CSystemCommands</c> 1), or null.</param>
/// <param name="Layout">The <c>CGenericSpawner</c> layout, or null (the reason is in <paramref name="Notes" />).</param>
/// <param name="TemplateText">The <c>CGenericSpawner</c> 0 text as stored (empty when stored empty), or null without a layout.</param>
/// <param name="TemplateMember">The pack member that text names (ordinal, else ignoring case with a note), or null.</param>
/// <param name="ConversationName">The conversation name of the layout, or null.</param>
/// <param name="StartMessage">The start message of the layout, or null.</param>
/// <param name="Listeners">The non-empty listener slots in index order.</param>
/// <param name="FixedMessages">The fixed messages of the layout in index order, every slot, an empty one as an empty text.</param>
/// <param name="DespawnMessage">The despawn message of the layout, or null.</param>
/// <param name="BehaviourName">The behavior name of the layout, or null.</param>
/// <param name="EffectName">The effect name of the layout, or null.</param>
/// <param name="TriggerMessage">The <c>CBaseSpawner</c> 2 text, or null.</param>
/// <param name="OtherMessage">The <c>CBaseSpawner</c> 11 text, or null.</param>
/// <param name="DeathMessage">The <c>CBaseSpawner</c> 12 text, or null.</param>
/// <param name="LootTag">The <c>CLootableSpawner</c> 0 text, or null.</param>
/// <param name="ShownNameKeyText">The <c>CLootableSpawner</c> 1 text, or null.</param>
/// <param name="Pairs">The <c>CLootableSpawner</c> pairs whose text is not empty, in index order.</param>
/// <param name="Commands">Every command of every section but the matrix, in stored order.</param>
/// <param name="Notes">What did not read as its layout names, and how the template text was matched.</param>
internal sealed record OblivionPspPlacedActor(
    string ZoneMember,
    int ZoneMemberIndex,
    int EntityOrdinal,
    Guid EntityGuid,
    string EntityClass,
    string Name,
    OblivionPspMatrix? Matrix,
    OblivionPspSpawnerLayout? Layout,
    string? TemplateText,
    string? TemplateMember,
    string? ConversationName,
    string? StartMessage,
    IReadOnlyList<OblivionPspActorListener> Listeners,
    IReadOnlyList<string> FixedMessages,
    string? DespawnMessage,
    string? BehaviourName,
    string? EffectName,
    string? TriggerMessage,
    string? OtherMessage,
    string? DeathMessage,
    string? LootTag,
    string? ShownNameKeyText,
    IReadOnlyList<OblivionPspActorPair> Pairs,
    IReadOnlyList<OblivionPspCommandValue> Commands,
    IReadOnlyList<string> Notes);
