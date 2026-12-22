using System.Buffers.Binary;
using System.Globalization;
using BethesdaMultitool.Core.Formats.Travels.OblivionPsp;

namespace BethesdaMultitool.Core.Worlds.OblivionPsp;

/// <summary>
///     The placed spawners and the template members of one Oblivion PSP pack (<see cref="OblivionPspPlacedActor" />,
///     <see cref="OblivionPspActorTemplate" />), read from the stored entity commands, little-endian. Nothing here makes a
///     record or draws anything.
/// </summary>
/// <remarks>
///     <para>
///         <b>Walk</b>, the pack's members in record-table order, the token checked before each: a member whose name
///         starts with a template prefix (<see cref="OblivionPspSpawnerSections.TemplatePrefixes" />), or a member of at
///         least 12 bytes whose first u32 is the class registry chunk (<c>0x071C</c>), is read whole by the strict entry
///         reader (<see cref="OblivionPspEntryContent.TryRead" />); any other member is skipped without a note. A member over
///         the entry bound, or one the entry reader refuses, is a note with its reason.
///     </para>
///     <para>
///         <b>Placed spawners.</b> A member is a zone when its registry declares a <c>CZone</c>, the world catalog's own
///         rule. Every entity of class <c>CLootableSpawner</c> or <c>CGenericSpawner</c> of a zone is listed; one of any
///         other member is a note. <c>CPlayerSpawner</c> entities are never listed. Measured over the six retail builds:
///         7, 246, 492, 492, 492 and 36 placed spawners (2006-6-9 to 2007-4-27), each with one <c>CGenericSpawner</c>
///         layout of its build.
///     </para>
///     <para>
///         <b>Template members</b>: every member of a template prefix that the entry reader reads, with the entity read as
///         the template as <see cref="OblivionPspActorTemplate" /> states. Measured: 3, 43, 38, 38, 38 and 29 template
///         members.
///     </para>
///     <para>
///         <b>Bounds</b>: a member over <see cref="OblivionPspMemberCatalog.MaximumEntryBytes" /> (64 MiB; the largest
///         retail member is 6,363,052 bytes, Measured by the member census) is not read; an entity with more than
///         <see cref="MaximumCommandsPerEntity" /> commands is not read (the entity reader has no bound of its own; by the
///         measured section sets a placed spawner holds at most 200 commands, in 2007-4-27; Measured: the 2007-1-31 census,
///         whose script counts an entity past 4,096 commands as an entity error, counted 0 entity errors); past <see cref="DefaultMaximumActors" /> spawners or
///         <see cref="DefaultMaximumTemplates" /> templates one note is written and no more of that kind are listed. Each
///         is a note, never a throw.
///     </para>
/// </remarks>
internal sealed class OblivionPspActorSet
{
    /// <summary>The most placed spawners listed.</summary>
    public const int DefaultMaximumActors = 100_000;

    /// <summary>The most template members listed.</summary>
    public const int DefaultMaximumTemplates = 10_000;

    /// <summary>The most commands (every section together) an entity may hold to be read.</summary>
    public const int MaximumCommandsPerEntity = 4_096;

    /// <summary>The class whose presence in a member's registry makes the member a zone.</summary>
    public const string ZoneClass = "CZone";

    private const string Generic = OblivionPspSpawnerLayouts.Section;
    private const string BaseSpawner = OblivionPspSpawnerSections.BaseSpawner;
    private const string Lootable = OblivionPspSpawnerSections.LootableSpawner;

    private OblivionPspActorSet(IReadOnlyList<OblivionPspPlacedActor> actors,
        IReadOnlyList<OblivionPspActorTemplate> templates, IReadOnlyList<OblivionPspSparePartSet> spareParts,
        IReadOnlyList<OblivionPspActorNote> notes, int membersRead)
    {
        Actors = actors;
        Templates = templates;
        SpareParts = spareParts;
        Notes = notes;
        MembersRead = membersRead;
    }

    /// <summary>The placed spawners, in the zones' table order, then entity order.</summary>
    public IReadOnlyList<OblivionPspPlacedActor> Actors { get; }

    /// <summary>The template members, in table order.</summary>
    public IReadOnlyList<OblivionPspActorTemplate> Templates { get; }

    /// <summary>The spare-part sets (<see cref="OblivionPspSparePartSet" />) of the members read, in table order.</summary>
    public IReadOnlyList<OblivionPspSparePartSet> SpareParts { get; }

    /// <summary>The members and entities not listed, and the bounds reached.</summary>
    public IReadOnlyList<OblivionPspActorNote> Notes { get; }

    /// <summary>The members read whole and accepted by the strict entry reader.</summary>
    public int MembersRead { get; }

    /// <summary>How many placed spawners name a template member: an ordinal count over their template members.</summary>
    /// <param name="templateMember">The member's name.</param>
    /// <returns>The count.</returns>
    public int SpawnersNaming(string templateMember)
    {
        ArgumentNullException.ThrowIfNull(templateMember);
        return Actors.Count(actor => string.Equals(actor.TemplateMember, templateMember, StringComparison.Ordinal));
    }

    /// <summary>Reads a pack's placed spawners and template members under the default bounds (see the type remarks).</summary>
    /// <param name="pack">The pack.</param>
    /// <param name="cancellationToken">Checked before each member.</param>
    /// <returns>The set.</returns>
    public static OblivionPspActorSet Load(OblivionPspPackSource pack, CancellationToken cancellationToken)
    {
        return Load(pack, OblivionPspMemberCatalog.MaximumEntryBytes, DefaultMaximumActors, DefaultMaximumTemplates,
            cancellationToken);
    }

    /// <summary>Reads a pack's placed spawners and template members under the bounds given (tests).</summary>
    /// <param name="pack">The pack.</param>
    /// <param name="maximumEntryBytes">The largest member read.</param>
    /// <param name="maximumActors">The most placed spawners listed.</param>
    /// <param name="maximumTemplates">The most template members listed.</param>
    /// <param name="cancellationToken">Checked before each member.</param>
    /// <returns>The set.</returns>
    internal static OblivionPspActorSet Load(OblivionPspPackSource pack, long maximumEntryBytes, int maximumActors,
        int maximumTemplates, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(pack);
        ArgumentOutOfRangeException.ThrowIfNegative(maximumEntryBytes);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(maximumEntryBytes, (long)Array.MaxLength);
        ArgumentOutOfRangeException.ThrowIfNegative(maximumActors);
        ArgumentOutOfRangeException.ThrowIfNegative(maximumTemplates);
        var culture = CultureInfo.InvariantCulture;
        var entries = pack.Archive.Entries;
        var names = new MemberNames(entries);
        var actors = new List<OblivionPspPlacedActor>();
        var templates = new List<OblivionPspActorTemplate>();
        var spareParts = new List<OblivionPspSparePartSet>();
        var notes = new List<OblivionPspActorNote>();
        var membersRead = 0;
        var templateBoundNoted = false;
        var actorBoundNoted = false;
        var head = new byte[sizeof(uint)];
        // Bound: the pack's record table.
        foreach (var entry in entries)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var family = TemplateFamily(entry.Name);
            if (family is null && !OpensWithRegistry(pack, entry, head))
            {
                continue;
            }

            if (entry.Size > maximumEntryBytes)
            {
                notes.Add(new OblivionPspActorNote(entry.Name, entry.Index, null, string.Create(culture,
                    $"the member is {entry.Size} bytes, more than the reader's {maximumEntryBytes}-byte bound")));
                continue;
            }

            var bytes = new byte[entry.Size];
            pack.ReadAt(entry.Offset, bytes);
            var content = OblivionPspEntryContent.TryRead(bytes, out var error);
            if (content is null)
            {
                notes.Add(new OblivionPspActorNote(entry.Name, entry.Index, null,
                    "the member does not read strictly: " + error));
                continue;
            }

            membersRead++;
            if (family is not null)
            {
                if (templates.Count < maximumTemplates)
                {
                    templates.Add(ReadTemplate(entry, family, content));
                }
                else if (!templateBoundNoted)
                {
                    templateBoundNoted = true;
                    notes.Add(new OblivionPspActorNote(entry.Name, entry.Index, null,
                        string.Create(culture, $"the template bound {maximumTemplates} is reached")));
                }
            }

            ReadSpawners(entry, content, names, maximumActors, actors, notes, ref actorBoundNoted);
            if (OblivionPspSparePartSet.TryRead(entry.Name, entry.Index, content) is { } set)
            {
                spareParts.Add(set);
            }
        }

        return new OblivionPspActorSet(actors.AsReadOnly(), templates.AsReadOnly(), spareParts.AsReadOnly(),
            notes.AsReadOnly(), membersRead);
    }

    /// <summary>The template prefix a member name starts with, without its dot, or null.</summary>
    private static string? TemplateFamily(string name)
    {
        foreach (var prefix in OblivionPspSpawnerSections.TemplatePrefixes)
        {
            if (name.StartsWith(prefix, StringComparison.Ordinal))
            {
                return prefix[..^1];
            }
        }

        return null;
    }

    private static bool OpensWithRegistry(OblivionPspPackSource pack, OblivionPspArchiveEntry entry, byte[] head)
    {
        if (entry.Size < OblivionPspResourceReader.ChunkHeaderLength)
        {
            return false;
        }

        pack.ReadAt(entry.Offset, head);
        return BinaryPrimitives.ReadUInt32LittleEndian(head) == OblivionPspResourceReader.ClassRegistryChunk;
    }

    private static void ReadSpawners(OblivionPspArchiveEntry entry, OblivionPspEntryContent content, MemberNames names,
        int maximumActors, List<OblivionPspPlacedActor> actors, List<OblivionPspActorNote> notes, ref bool boundNoted)
    {
        var culture = CultureInfo.InvariantCulture;
        var isZone = content.Registry is { } registry && registry.Count(ZoneClass) > 0;
        // Bound: the member's entities.
        foreach (var entity in content.Entities)
        {
            if (!IsSpawnerClass(entity.ClassName))
            {
                continue;
            }

            if (!isZone)
            {
                notes.Add(new OblivionPspActorNote(entry.Name, entry.Index, entity.Ordinal,
                    "a spawner outside a zone member is not listed"));
                continue;
            }

            var commandCount = CommandCount(entity);
            if (commandCount > MaximumCommandsPerEntity)
            {
                notes.Add(new OblivionPspActorNote(entry.Name, entry.Index, entity.Ordinal, string.Create(culture,
                    $"the entity holds {commandCount} commands, more than the reader's {MaximumCommandsPerEntity}; it is not read")));
                continue;
            }

            if (actors.Count >= maximumActors)
            {
                if (!boundNoted)
                {
                    boundNoted = true;
                    notes.Add(new OblivionPspActorNote(entry.Name, entry.Index, entity.Ordinal,
                        string.Create(culture, $"the actor bound {maximumActors} is reached")));
                }

                return;
            }

            actors.Add(ReadActor(entry, entity, names));
        }
    }

    private static bool IsSpawnerClass(string className)
    {
        return string.Equals(className, OblivionPspSpawnerSections.SpawnerClass, StringComparison.Ordinal) ||
               string.Equals(className, OblivionPspSpawnerSections.JuneSpawnerClass, StringComparison.Ordinal);
    }

    private static int CommandCount(OblivionPspEntity entity)
    {
        return entity.Sections.Sum(static section => section.Commands.Count);
    }

    private static OblivionPspPlacedActor ReadActor(OblivionPspArchiveEntry entry, OblivionPspEntity entity,
        MemberNames names)
    {
        var notes = new List<string>();
        var layout = OblivionPspSpawnerLayouts.Match(entity, out var layoutNote);
        if (layoutNote is not null)
        {
            notes.Add(layoutNote);
        }

        var commands = ReadSpawnerCommands(entity, layout, notes);
        var values = Lookup(commands);
        string? templateText = null;
        string? templateMember = null;
        var listeners = new List<OblivionPspActorListener>();
        var fixedMessages = new List<string>();
        if (layout is not null)
        {
            templateText = TextAt(values, Generic, layout.TemplateIndex);
            templateMember = ResolveTemplate(templateText, names, notes);
            if (layout.FirstListenerIndex is { } firstListener)
            {
                for (var slot = 0; slot < layout.ListenerCount; slot++)
                {
                    if (NonEmpty(TextAt(values, Generic, firstListener + slot)) is { } text)
                    {
                        listeners.Add(Listener(firstListener + slot, text));
                    }
                }
            }

            if (layout.FirstFixedMessageIndex is { } firstFixed)
            {
                for (var slot = 0; slot < layout.FixedMessageCount; slot++)
                {
                    fixedMessages.Add(TextAt(values, Generic, firstFixed + slot) ?? string.Empty);
                }
            }
        }

        return new OblivionPspPlacedActor(entry.Name, entry.Index, entity.Ordinal, entity.Guid, entity.ClassName,
            entity.Name ?? string.Empty, entity.Matrix, layout, templateText, templateMember,
            LayoutText(values, layout?.ConversationIndex), LayoutText(values, layout?.StartMessageIndex),
            listeners.AsReadOnly(), fixedMessages.AsReadOnly(), LayoutText(values, layout?.DespawnMessageIndex),
            LayoutText(values, layout?.BehaviourNameIndex), LayoutText(values, layout?.EffectNameIndex),
            NonEmpty(TextAt(values, BaseSpawner, OblivionPspSpawnerSections.TriggerMessageIndex)),
            NonEmpty(TextAt(values, BaseSpawner, OblivionPspSpawnerSections.OtherMessageIndex)),
            NonEmpty(TextAt(values, BaseSpawner, OblivionPspSpawnerSections.DeathMessageIndex)),
            NonEmpty(TextAt(values, Lootable, OblivionPspSpawnerSections.LootTagIndex)),
            NonEmpty(TextAt(values, Lootable, OblivionPspSpawnerSections.ShownNameKeyIndex)),
            Pairs(values, Lootable, OblivionPspSpawnerSections.FirstPairTextIndex, notes), commands, notes.AsReadOnly());
    }

    private static OblivionPspActorTemplate ReadTemplate(OblivionPspArchiveEntry entry, string family,
        OblivionPspEntryContent content)
    {
        var culture = CultureInfo.InvariantCulture;
        var notes = new List<string>();
        var classes = content.Entities.Select(static candidate => candidate.ClassName).ToArray();
        OblivionPspEntity? entity = null;
        if (classes.Length == 1)
        {
            entity = content.Entities[0];
        }
        else if (classes.Length == 0)
        {
            notes.Add("this template member holds no entity");
        }
        else
        {
            entity = content.Entities.FirstOrDefault(candidate =>
                string.Equals(candidate.ClassName, family, StringComparison.Ordinal));
            notes.Add(entity is null
                ? string.Create(culture,
                    $"this template member holds {classes.Length} entities and none of class {family}, the text before the first dot of its name; no entity is read as the template")
                : string.Create(culture,
                    $"this template member holds {classes.Length} entities; entity {entity.Ordinal}, the first of class {family}, the text before the first dot of its name, is read as the template"));
        }

        if (entity is not null && CommandCount(entity) > MaximumCommandsPerEntity)
        {
            notes.Add(string.Create(culture,
                $"entity {entity.Ordinal} holds {CommandCount(entity)} commands, more than the reader's {MaximumCommandsPerEntity}; it is not read"));
            entity = null;
        }

        OblivionPspModelChoice? model = null;
        string? address = null;
        string? shownNameKey = null;
        OblivionPspActorPair[] pairs = [];
        OblivionPspCommandValue[] commands = [];
        if (entity is not null)
        {
            model = OblivionPspPlacementRules.ChooseModel(entity, content.FindResource);
            if (model is not null)
            {
                var role = model.Kind == OblivionPspPlacedModelKind.Rws
                    ? OblivionPspMemberRole.Rws
                    : OblivionPspMemberRole.Clump;
                address = OblivionPspMemberCatalog.AddressOf(entry.Name, OrdinalOf(content, model.Resource), role);
            }

            commands = ReadTemplateCommands(entity, notes);
            var values = Lookup(commands);
            shownNameKey = NonEmpty(TextAt(values, OblivionPspSpawnerSections.TemplateLoot,
                OblivionPspSpawnerSections.TemplateShownNameKeyIndex));
            pairs = Pairs(values, OblivionPspSpawnerSections.TemplateLoot,
                OblivionPspSpawnerSections.TemplateFirstPairTextIndex, notes);
        }

        return new OblivionPspActorTemplate(entry.Name, entry.Index, family, entity?.ClassName, classes.Length,
            classes, entity?.Ordinal, model, address, ResourcesByType(content), shownNameKey, pairs, commands,
            notes.AsReadOnly());
    }

    /// <summary>Every command of a spawner but the matrix, each read in the kind its index names.</summary>
    private static OblivionPspCommandValue[] ReadSpawnerCommands(OblivionPspEntity entity,
        OblivionPspSpawnerLayout? layout, List<string> notes)
    {
        var values = new List<OblivionPspCommandValue>();
        // Bound: the entity's commands, at most MaximumCommandsPerEntity (checked by the caller).
        foreach (var section in entity.Sections)
        {
            var name = section.ClassName;
            foreach (var command in section.Commands)
            {
                if (IsSystem(name, OblivionPspEntity.MatrixCommand, command.Index))
                {
                    continue;
                }

                var index = IndexOf(command);
                var named = SpawnerKind(name, index, layout);
                values.Add(Read(name, command, named,
                    layout is not null && string.Equals(name, OblivionPspSpawnerLayouts.Section, StringComparison.Ordinal) &&
                    layout.IsSingleIndex(index), notes));
            }
        }

        return [.. values];
    }

    /// <summary>Every command of a template entity but the attachments and the matrix.</summary>
    private static OblivionPspCommandValue[] ReadTemplateCommands(OblivionPspEntity entity, List<string> notes)
    {
        var values = new List<OblivionPspCommandValue>();
        // Bound: the entity's commands, at most MaximumCommandsPerEntity (checked by the caller).
        foreach (var section in entity.Sections)
        {
            var name = section.ClassName;
            foreach (var command in section.Commands)
            {
                if (IsSystem(name, OblivionPspEntity.AttachCommand, command.Index) ||
                    IsSystem(name, OblivionPspEntity.MatrixCommand, command.Index))
                {
                    continue;
                }

                var index = IndexOf(command);
                var named = string.Equals(name, OblivionPspSpawnerSections.TemplateLoot, StringComparison.Ordinal)
                    ? LootKind(index, OblivionPspSpawnerSections.TemplateShownNameKeyIndex, null,
                        OblivionPspSpawnerSections.TemplateFirstPairTextIndex,
                        OblivionPspSpawnerSections.TemplateLastPairWordIndex)
                    : null;
                values.Add(Read(name, command, named, false, notes));
            }
        }

        return [.. values];
    }

    /// <summary>A command's index as an int; an index above <see cref="int.MaxValue" /> is -1, which no layout names.</summary>
    private static int IndexOf(OblivionPspEntityCommand command)
    {
        return command.Index <= int.MaxValue ? (int)command.Index : -1;
    }

    private static bool IsSystem(string section, uint command, uint index)
    {
        return index == command && string.Equals(section, OblivionPspEntity.SystemCommandsSection, StringComparison.Ordinal);
    }

    /// <summary>The kind a spawner index is named with, or null for an unnamed index.</summary>
    private static OblivionPspCommandKind? SpawnerKind(string section, int index, OblivionPspSpawnerLayout? layout)
    {
        if (string.Equals(section, OblivionPspSpawnerLayouts.Section, StringComparison.Ordinal))
        {
            if (layout is null)
            {
                return null;
            }

            if (layout.IsTextIndex(index))
            {
                return OblivionPspCommandKind.Text;
            }

            return layout.IsWordIndex(index) ? OblivionPspCommandKind.Word : null;
        }

        if (string.Equals(section, OblivionPspSpawnerSections.BaseSpawner, StringComparison.Ordinal))
        {
            return index is OblivionPspSpawnerSections.TriggerMessageIndex or OblivionPspSpawnerSections.OtherMessageIndex
                or OblivionPspSpawnerSections.DeathMessageIndex
                ? OblivionPspCommandKind.Text
                : null;
        }

        return string.Equals(section, OblivionPspSpawnerSections.LootableSpawner, StringComparison.Ordinal)
            ? LootKind(index, OblivionPspSpawnerSections.ShownNameKeyIndex, OblivionPspSpawnerSections.LootTagIndex,
                OblivionPspSpawnerSections.FirstPairTextIndex, OblivionPspSpawnerSections.LastPairWordIndex)
            : null;
    }

    /// <summary>The kind of a pair section's index: the key and tag texts, the pair texts and the pair words.</summary>
    private static OblivionPspCommandKind? LootKind(int index, int keyIndex, int? tagIndex, int firstPairText,
        int lastPairWord)
    {
        if (index == keyIndex || index == tagIndex ||
            OblivionPspSpawnerSections.IsPairText(index, firstPairText, lastPairWord))
        {
            return OblivionPspCommandKind.Text;
        }

        return OblivionPspSpawnerSections.IsPairWord(index, firstPairText, lastPairWord)
            ? OblivionPspCommandKind.Word
            : null;
    }

    private static OblivionPspCommandValue Read(string section, OblivionPspEntityCommand command,
        OblivionPspCommandKind? named, bool single, List<string> notes)
    {
        string? note = null;
        var value = named switch
        {
            OblivionPspCommandKind.Text => OblivionPspCommandValue.AsText(section, command.Index, command.Data, out note),
            OblivionPspCommandKind.Word when single => OblivionPspCommandValue.AsSingle(section, command.Index,
                command.Data, out note),
            OblivionPspCommandKind.Word => OblivionPspCommandValue.AsWord(section, command.Index, command.Data, out note),
            _ => OblivionPspCommandValue.Classify(section, command.Index, command.Data)
        };
        if (note is not null)
        {
            notes.Add(note);
        }

        return value;
    }

    /// <summary>The first command of each section and index.</summary>
    private static Dictionary<(string Section, uint Index), OblivionPspCommandValue> Lookup(
        OblivionPspCommandValue[] commands)
    {
        var values = new Dictionary<(string Section, uint Index), OblivionPspCommandValue>();
        foreach (var value in commands)
        {
            values.TryAdd((value.Section, value.Index), value);
        }

        return values;
    }

    /// <summary>The text at a section and index, or null when the command is absent or did not read as a text.</summary>
    private static string? TextAt(Dictionary<(string Section, uint Index), OblivionPspCommandValue> values,
        string section, int index)
    {
        return values.TryGetValue((section, (uint)index), out var value) && value.Kind == OblivionPspCommandKind.Text
            ? value.Text
            : null;
    }

    private static string? LayoutText(Dictionary<(string Section, uint Index), OblivionPspCommandValue> values,
        int? index)
    {
        return index is { } at ? NonEmpty(TextAt(values, OblivionPspSpawnerLayouts.Section, at)) : null;
    }

    private static string? NonEmpty(string? text)
    {
        return string.IsNullOrEmpty(text) ? null : text;
    }

    private static string? ResolveTemplate(string? text, MemberNames names, List<string> notes)
    {
        if (string.IsNullOrEmpty(text))
        {
            return null;
        }

        if (names.Exact(text) is { } exact)
        {
            return exact;
        }

        if (names.IgnoringCase(text) is { } folded)
        {
            notes.Add("CGenericSpawner 0 \"" + OblivionPspStringDatabase.Escape(text) + "\" matched the member " + folded +
                      " ignoring case");
            return folded;
        }

        notes.Add("no member of this pack is named \"" + OblivionPspStringDatabase.Escape(text) + "\"");
        return null;
    }

    private static OblivionPspActorListener Listener(int commandIndex, string text)
    {
        var space = text.IndexOf(' ', StringComparison.Ordinal);
        return space < 0
            ? new OblivionPspActorListener(commandIndex, text, text, null)
            : new OblivionPspActorListener(commandIndex, text, text[..space], text[(space + 1)..]);
    }

    private static OblivionPspActorPair[] Pairs(Dictionary<(string Section, uint Index), OblivionPspCommandValue> values,
        string section, int firstText, List<string> notes)
    {
        var pairs = new List<OblivionPspActorPair>();
        // Bound: MaximumPairs.
        for (var pair = 0; pair < OblivionPspSpawnerSections.MaximumPairs; pair++)
        {
            var textIndex = firstText + 2 * pair;
            if (NonEmpty(TextAt(values, section, textIndex)) is not { } text)
            {
                continue;
            }

            var word = 0u;
            if (values.TryGetValue((section, (uint)(textIndex + 1)), out var stored) &&
                stored.Kind == OblivionPspCommandKind.Word)
            {
                word = stored.Word ?? 0;
            }
            else
            {
                notes.Add(string.Create(CultureInfo.InvariantCulture,
                    $"{section} {textIndex + 1}, the word of the pair at {textIndex}, is absent or not a word; 0 is listed"));
            }

            pairs.Add(new OblivionPspActorPair(textIndex, text, word));
        }

        return [.. pairs];
    }

    private static int OrdinalOf(OblivionPspEntryContent content, OblivionPspResourceWrapper resource)
    {
        for (var ordinal = 0; ordinal < content.Resources.Count; ordinal++)
        {
            if (ReferenceEquals(content.Resources[ordinal], resource))
            {
                return ordinal;
            }
        }

        throw new InvalidOperationException("The chosen model is not a resource of its member.");
    }

    private static (string TypeName, int Count)[] ResourcesByType(OblivionPspEntryContent content)
    {
        var order = new List<string>();
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var resource in content.Resources)
        {
            if (counts.TryGetValue(resource.TypeName, out var count))
            {
                counts[resource.TypeName] = count + 1;
            }
            else
            {
                counts[resource.TypeName] = 1;
                order.Add(resource.TypeName);
            }
        }

        return order.Select(type => (TypeName: type, Count: counts[type])).ToArray();
    }

    /// <summary>The pack's member names, for the template text: ordinal first, then ignoring case, the first in table order.</summary>
    private sealed class MemberNames
    {
        private readonly Dictionary<string, string> _exact = new(StringComparer.Ordinal);
        private readonly Dictionary<string, string> _folded = new(StringComparer.OrdinalIgnoreCase);

        public MemberNames(IReadOnlyList<OblivionPspArchiveEntry> entries)
        {
            foreach (var entry in entries)
            {
                _exact.TryAdd(entry.Name, entry.Name);
                _folded.TryAdd(entry.Name, entry.Name);
            }
        }

        public string? Exact(string text)
        {
            return _exact.GetValueOrDefault(text);
        }

        public string? IgnoringCase(string text)
        {
            return _folded.GetValueOrDefault(text);
        }
    }
}
