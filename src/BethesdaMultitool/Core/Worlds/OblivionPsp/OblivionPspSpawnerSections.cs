namespace BethesdaMultitool.Core.Worlds.OblivionPsp;

/// <summary>
///     The sections and command indices of an Oblivion PSP spawner and template entity that BMT names outside the
///     <c>CGenericSpawner</c> layouts (<see cref="OblivionPspSpawnerLayouts" />). Every name is BMT's label on a stored
///     position. A reading of the 2007-1-31 program gives most of them a meaning, noted on each; other
///     builds' programs were read for fewer or none (docs/formats/reference/oblivion-psp.md). Little-endian, as every
///     entity command.
/// </summary>
/// <remarks>
///     Measured over the six retail builds (the kinds from the stored bytes, as <see cref="OblivionPspCommandValue" />
///     states): <c>CBaseSpawner</c> holds 13 commands, 0 to 12, in every build, with texts at 2, 11 and 12;
///     <c>CLootableSpawner</c> holds 141 commands, 0 to 140, in the 2006-11-21 and later builds (the 2006-6-9 spawners have
///     none), with texts at 0 and 1 and from 13 a text at every odd index and a word at the even index after it, 64 such
///     pairs to 140; a <c>CEnemyBehaviourLoot</c> template section holds 140 commands (Measured in 2007-1-31) with a
///     text at 1 in the 2006-11-21, 2007-1-31 and 2007-4-27 builds, and from 12 a text at every even index and a word at
///     the odd index after it, 64 pairs to 139 (Measured in 2007-1-31).
/// </remarks>
internal static class OblivionPspSpawnerSections
{
    /// <summary>The spawner section with the message texts (13 commands).</summary>
    public const string BaseSpawner = "CBaseSpawner";

    /// <summary>
    ///     BMT's label: the trigger message, <c>CBaseSpawner</c> 2 (a text): the message the spawner creates its
    ///     character on (2007-1-31, read by both readers, rule Q4).
    /// </summary>
    public const int TriggerMessageIndex = 2;

    /// <summary>
    ///     BMT's label: the other message, <c>CBaseSpawner</c> 11 (a text): the message the created character sends
    ///     when it begins dying (2007-1-31, rule Q4s: the sending read by both readers, the moment by one reader).
    /// </summary>
    public const int OtherMessageIndex = 11;

    /// <summary>
    ///     BMT's label: the death message, <c>CBaseSpawner</c> 12 (a text): the message the created character sends
    ///     when it has died (2007-1-31, rule Q4s: the sending read by both readers, the moment by one reader).
    /// </summary>
    public const int DeathMessageIndex = 12;

    /// <summary>The spawner section with the tag, the shown-name key and the pairs (141 commands).</summary>
    public const string LootableSpawner = "CLootableSpawner";

    /// <summary>BMT's label: the loot tag, <c>CLootableSpawner</c> 0 (a text).</summary>
    public const int LootTagIndex = 0;

    /// <summary>
    ///     BMT's label: the shown-name key, <c>CLootableSpawner</c> 1 (a text): when not empty, it replaces the template's
    ///     as the created character's name key (2007-1-31, read by both readers, rule Q8).
    /// </summary>
    public const int ShownNameKeyIndex = 1;

    /// <summary>The text of the first pair of a spawner, <c>CLootableSpawner</c> 13.</summary>
    public const int FirstPairTextIndex = 13;

    /// <summary>The word of the last pair of a spawner, <c>CLootableSpawner</c> 140.</summary>
    public const int LastPairWordIndex = 140;

    /// <summary>The template section with the shown-name key and the pairs (140 commands).</summary>
    public const string TemplateLoot = "CEnemyBehaviourLoot";

    /// <summary>BMT's label: the template's shown-name key, <c>CEnemyBehaviourLoot</c> 1 (a text).</summary>
    public const int TemplateShownNameKeyIndex = 1;

    /// <summary>The text of the first pair of a template, <c>CEnemyBehaviourLoot</c> 12.</summary>
    public const int TemplateFirstPairTextIndex = 12;

    /// <summary>The word of the last pair of a template, <c>CEnemyBehaviourLoot</c> 139.</summary>
    public const int TemplateLastPairWordIndex = 139;

    /// <summary>The pairs of a section: 64, from the first pair text to the last pair word.</summary>
    public const int MaximumPairs = 64;

    /// <summary>The placed spawner class of the 2006-11-21 and later builds.</summary>
    public const string SpawnerClass = "CLootableSpawner";

    /// <summary>The placed spawner class of the 2006-6-9 build.</summary>
    public const string JuneSpawnerClass = "CGenericSpawner";

    /// <summary>
    ///     The name prefixes of the template members (ordinal): a pack member whose name starts with one of them is read
    ///     as a template. <c>CEnemyBehaviour.</c> names the 2006-6-9 templates.
    /// </summary>
    public static IReadOnlyList<string> TemplatePrefixes { get; } =
        ["CEnemyBehaviourLoot.", "CContainerBehaviour.", "CPlayerBehaviour.", "CEnemyBehaviour."];

    /// <summary>Whether a section index is the text of a pair: from the first text index, every second one.</summary>
    /// <param name="index">The command index.</param>
    /// <param name="firstText">The first pair's text index.</param>
    /// <param name="lastWord">The last pair's word index.</param>
    /// <returns>True for a pair text index.</returns>
    public static bool IsPairText(int index, int firstText, int lastWord)
    {
        return index >= firstText && index < lastWord && (index - firstText) % 2 == 0;
    }

    /// <summary>Whether a section index is the word of a pair: the index after each pair text index.</summary>
    /// <param name="index">The command index.</param>
    /// <param name="firstText">The first pair's text index.</param>
    /// <param name="lastWord">The last pair's word index.</param>
    /// <returns>True for a pair word index.</returns>
    public static bool IsPairWord(int index, int firstText, int lastWord)
    {
        return index > firstText && index <= lastWord && (index - firstText) % 2 == 1;
    }
}
