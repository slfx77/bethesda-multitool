namespace BethesdaMultitool.Core.Worlds.OblivionPsp;

/// <summary>
///     One template member of an Oblivion PSP pack: a member whose name starts with one of
///     <see cref="OblivionPspSpawnerSections.TemplatePrefixes" />, the kind of member a placed spawner's
///     <c>CGenericSpawner</c> 0 names. The 2007-1-31 program (read by both readers, rule Q15) also loads some templates by name
///     outside the placed spawners (the player's, cloth sacks and goodies, the paper doll); other builds were not read.
/// </summary>
/// <remarks>
///     <para>
///         The entity read as the template: the member's only entity when it holds one; otherwise the FIRST entity whose
///         class is the text before the first dot of the member name (<c>CPlayerBehaviour</c> for
///         <c>CPlayerBehaviour.Oblivion</c>); when there is none, no entity is read and a note says so. Measured over the
///         six retail builds: <c>CPlayerBehaviour.Oblivion</c> holds 9 to 12 entities (in 2007-4-27 its first is a
///         <c>SlideySelector</c> and its second the <c>CPlayerBehaviour</c>); every other template member holds one.
///     </para>
///     <para>
///         The model is the one <see cref="OblivionPspPlacementRules.ChooseModel" /> chooses for that entity: its first
///         <c>rwID_CLUMP</c> attachment in stored order, else its first <c>rwID_RWS</c> attachment, each resolved to the
///         member's first resource of that GUID. The address is <see cref="OblivionPspMemberCatalog.AddressOf" /> of that
///         resource's ordinal among the member's resources.
///     </para>
/// </remarks>
/// <param name="MemberName">The member's name.</param>
/// <param name="MemberIndex">The member's index in the pack's record table.</param>
/// <param name="Family">The prefix without its dot (<c>CEnemyBehaviourLoot</c>).</param>
/// <param name="EntityClass">The class of the entity read as the template, or null.</param>
/// <param name="EntityCount">The member's entities.</param>
/// <param name="EntityClasses">The class of each entity, in stored order.</param>
/// <param name="TemplateEntityOrdinal">The ordinal of the entity read as the template, or null.</param>
/// <param name="Model">That entity's model, or null.</param>
/// <param name="ModelAddress">The model's address (<c>member/NNNN.clump</c> or <c>.rws</c>), or null.</param>
/// <param name="ResourcesByType">The member's resources per declared type, in first-occurrence order.</param>
/// <param name="ShownNameKeyText">The <c>CEnemyBehaviourLoot</c> 1 text of that entity, or null.</param>
/// <param name="Pairs">The <c>CEnemyBehaviourLoot</c> pairs whose text is not empty, in index order.</param>
/// <param name="Commands">Every command of that entity but the attachments and the matrix, in stored order.</param>
/// <param name="Notes">Why fields are null, and what did not read as its index names.</param>
internal sealed record OblivionPspActorTemplate(
    string MemberName,
    int MemberIndex,
    string Family,
    string? EntityClass,
    int EntityCount,
    IReadOnlyList<string> EntityClasses,
    int? TemplateEntityOrdinal,
    OblivionPspModelChoice? Model,
    string? ModelAddress,
    IReadOnlyList<(string TypeName, int Count)> ResourcesByType,
    string? ShownNameKeyText,
    IReadOnlyList<OblivionPspActorPair> Pairs,
    IReadOnlyList<OblivionPspCommandValue> Commands,
    IReadOnlyList<string> Notes);
