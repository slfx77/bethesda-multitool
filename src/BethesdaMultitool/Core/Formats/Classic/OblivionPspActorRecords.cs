using System.Globalization;
using System.Numerics;
using System.Text;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Travels.OblivionPsp;
using BethesdaMultitool.Core.Worlds.OblivionPsp;

namespace BethesdaMultitool.Core.Formats.Classic;

/// <summary>
///     The records of the placed spawners (<c>OPAC</c>) and the template members (<c>OPTM</c>) of one Oblivion PSP pack,
///     made from the reader's set (<see cref="OblivionPspActorSet" />), and the fields they add to the pack entry records
///     (<c>OPAK</c>): <c>Template</c> on a template member, <c>Actors</c> on a member the set names. The commands are
///     stored little-endian; the values here are the reader's.
/// </summary>
/// <remarks>
///     <para>
///         <b>Identity.</b> An OPAC is keyed by its zone member's name and its entity GUID,
///         <c>&lt;zone&gt;/&lt;GUID "D" text&gt;</c>, hashed by <see cref="ClassicNameHash.Of" /> to 24 bits in domain
///         <see cref="OblivionPspRecordSource.ActorDomain" />; two identities of one index throw, they are never
///         renumbered (<see cref="EnsureUnique" />). An OPTM takes its member's OPAK index in domain
///         <see cref="OblivionPspRecordSource.TemplateDomain" />. The entity ordinal is a field, never part of an
///         identity, so <c>diff</c> pairs a spawner that moved or was renumbered with itself.
///     </para>
///     <para>
///         <b>EditorIDs.</b> OPAC: the zone's OPAK EditorID, an underscore and the first 8 hex digits of the GUID
///         (<c>Hub_1_c1f4db5b</c>); when another spawner of the load, or another record of the source, has that EditorID
///         (ignoring case), the whole GUID text is used instead and <c>EditorIdNote</c> says why. OPTM:
///         <see cref="TemplateEditorIdPrefix" /> and the member's OPAK EditorID.
///     </para>
///     <para>
///         <b>What a record says.</b> Up front, the thing itself in one short sentence or value; then <c>Rules</c>, each
///         rule a sentence uses quoted in full with its id and mark (docs/formats/reference/oblivion-psp.md, the rule
///         table), and <c>Basis</c>, the stored command behind each up-front line; then the details. A rule is used only
///         when the pack's directory names a build whose program was read for it AND the spawner's layout is the one the
///         rule's command indices belong to (SPAWN_G36 for 2007-1-31, SPAWN_G40 for 2007-4-27, SPAWN_G23 for
///         2006-11-21); otherwise the record states the stored value and that its use was not read. Field names never
///         change with the build or the layout. Each rule's parenthesis gives its marks per build and part
///         (<see cref="OblivionPspActorRuleMarks.BothReaders" />, <see cref="OblivionPspActorRuleMarks.OneReader" />)
///         from one table in this class.
///     </para>
///     <para>
///         <b>FULL name</b> (BMT's choice; the game's own order of keys was read in the 2007-1-31 program only): the read
///         string database's text of the spawner's <c>CLootableSpawner</c> 1 when that text is not empty, else of the
///         template's <c>CEnemyBehaviourLoot</c> 1 when not empty, else of <c>psp_name_character</c>; when the chosen key
///         has no string, the key text itself; with no key text and no string for <c>psp_name_character</c>, the
///         template text, else the zone's name. A key is folded from the text's Latin-1 bytes by the database's own rule.
///     </para>
///     <para>
///         <b>Budget.</b> Every multi-line field holds at most <see cref="FieldBudget" /> characters; one that would pass
///         it holds a sentence with its length, its entry count and the budget instead, and the member's
///         <c>Actors</c> field names the record.
///     </para>
/// </remarks>
internal static class OblivionPspActorRecords
{
    /// <summary>The most characters a multi-line field holds.</summary>
    public const int FieldBudget = 65_536;

    /// <summary>The EditorID prefix of a template record, before the member's OPAK EditorID.</summary>
    public const string TemplateEditorIdPrefix = "Template_";

    /// <summary>The OPAK field that names the actor records of a member, and what was not listed.</summary>
    public const string ActorsField = "Actors";

    /// <summary>The OPAK field of a template member: its OPTM EditorID.</summary>
    public const string TemplateField = "Template";

    /// <summary>The name key a character gets when neither the spawner nor the template holds one.</summary>
    public const string DefaultNameKey = "psp_name_character";

    private const string BaseSpawner = OblivionPspSpawnerSections.BaseSpawner;
    private const string Lootable = OblivionPspSpawnerSections.LootableSpawner;
    private const string TemplateLoot = OblivionPspSpawnerSections.TemplateLoot;
    private const string NoneItem = "<None>";
    private const string ZoneActivate = "ZoneActivate";
    private const string PaperDollMember = "CEnemyBehaviourLoot.PaperDoll";
    private const string ClothSackMember = "CContainerBehaviour.ClothSack";
    private const string PlayerMember = "CPlayerBehaviour.Oblivion";
    private const string January31 = "2007-1-31";
    private const string April27 = "2007-4-27";
    private const string November21 = "2006-11-21";
    private const string January11 = "2007-1-11";
    private const string February1 = "2007-2-1";
    private const string BothReaders = OblivionPspActorRuleMarks.BothReaders;
    private const string OneReader = OblivionPspActorRuleMarks.OneReader;
    private const string FieldWords = "Field names are BMT's labels for stored commands.";
    private const string OrderOfKeys = "by BMT's order of keys";

    private static readonly string[] GoodiesMembers =
        ["CContainerBehaviour.Goodies", "CContainerBehaviour.Goodies2", "CContainerBehaviour.Goodies3"];

    /// <summary>The rules a record may quote, in the order its <c>Rules</c> field lists them.</summary>
    private enum Rule
    {
        Q1a,
        Q1b,
        Q3,
        Q3e,
        Q4,
        Q4s,
        Q5,
        Q5d,
        Q6,
        Q7,
        Q8,
        Q10,
        Q15,
        Conversation12,
        Model
    }

    /// <summary>The builds whose program was read for the actors rules.</summary>
    private enum Program
    {
        None,
        January31,
        April27,
        November21
    }

    /// <summary>Where a character's name key comes from.</summary>
    private enum KeySource
    {
        Spawner,
        Template,
        Default
    }

    /// <summary>
    ///     The OPTM records (the template members in table order), then the OPAC records (the zones in table order, then
    ///     entity order), and the OPAK fields they add (see the type remarks).
    /// </summary>
    /// <param name="set">The pack's placed spawners and template members.</param>
    /// <param name="strings">The read string database, or null when the pack has none that reads.</param>
    /// <param name="buildLabel">The build the pack's directory names, or null for a pack outside the known six.</param>
    /// <param name="takenEditorIds">The EditorIDs of the source's other records (OPAK, OPST).</param>
    /// <param name="memberFields">Receives the OPAK fields.</param>
    /// <returns>The records.</returns>
    /// <exception cref="InvalidOperationException">Two spawner identities share a record index.</exception>
    public static IReadOnlyList<GenericEsmRecord> Build(OblivionPspActorSet set, OblivionPspStringDatabase? strings,
        string? buildLabel, IReadOnlySet<string> takenEditorIds, OblivionPspMemberFields memberFields)
    {
        return Build(set, strings, buildLabel, takenEditorIds, memberFields, FieldBudget);
    }

    /// <summary>
    ///     <see cref="Build(OblivionPspActorSet, OblivionPspStringDatabase, string, IReadOnlySet{string}, OblivionPspMemberFields)" />
    ///     with the field budget given (tests).
    /// </summary>
    /// <param name="set">The pack's placed spawners and template members.</param>
    /// <param name="strings">The read string database, or null.</param>
    /// <param name="buildLabel">The build the pack's directory names, or null.</param>
    /// <param name="takenEditorIds">The EditorIDs of the source's other records.</param>
    /// <param name="memberFields">Receives the OPAK fields.</param>
    /// <param name="fieldBudget">The most characters a multi-line field holds.</param>
    /// <returns>The records.</returns>
    internal static IReadOnlyList<GenericEsmRecord> Build(OblivionPspActorSet set, OblivionPspStringDatabase? strings,
        string? buildLabel, IReadOnlySet<string> takenEditorIds, OblivionPspMemberFields memberFields, int fieldBudget)
    {
        ArgumentNullException.ThrowIfNull(set);
        ArgumentNullException.ThrowIfNull(takenEditorIds);
        ArgumentNullException.ThrowIfNull(memberFields);
        ArgumentOutOfRangeException.ThrowIfLessThan(fieldBudget, 1);
        var context = new Context(set, strings, buildLabel, fieldBudget);
        var records = new List<GenericEsmRecord>(set.Templates.Count + set.Actors.Count);
        // Bound: the set's templates, at most OblivionPspActorSet.DefaultMaximumTemplates.
        foreach (var template in set.Templates)
        {
            var editorId = TemplateEditorIdPrefix + ClassicRecordNaming.ToEditorId(template.MemberName);
            records.Add(BuildTemplate(template, editorId, context));
            memberFields.Add(template.MemberIndex, TemplateField, editorId);
        }

        var indices = new (string Identity, uint Index)[set.Actors.Count];
        for (var position = 0; position < indices.Length; position++)
        {
            var identity = IdentityOf(set.Actors[position]);
            indices[position] = (identity, ClassicNameHash.Of(identity, 24));
        }

        EnsureUnique(indices);
        var editorIds = ActorEditorIds(set.Actors, takenEditorIds, context.TemplateEditorIds, out var editorIdNotes);
        // Bound: the set's actors, at most OblivionPspActorSet.DefaultMaximumActors.
        for (var position = 0; position < indices.Length; position++)
        {
            records.Add(BuildActor(set.Actors[position], indices[position].Index, editorIds[position],
                editorIdNotes[position], context));
        }

        AddActorsFields(set, editorIds, context, memberFields);
        return records.AsReadOnly();
    }

    /// <summary>
    ///     Throws when two identities share a record index, naming both: the name hash must then be widened, never the
    ///     records renumbered.
    /// </summary>
    /// <param name="indices">Each identity with its index.</param>
    /// <exception cref="InvalidOperationException">Two identities share an index.</exception>
    internal static void EnsureUnique(IReadOnlyList<(string Identity, uint Index)> indices)
    {
        ArgumentNullException.ThrowIfNull(indices);
        var seen = new Dictionary<uint, string>();
        foreach (var (identity, index) in indices)
        {
            if (seen.TryGetValue(index, out var earlier))
            {
                throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture,
                    $"Oblivion PSP placed spawners '{earlier}' and '{identity}' hash to the same record index 0x{index:X6}; the name hash must be widened rather than renumbered."));
            }

            seen[index] = identity;
        }
    }

    /// <summary>A spawner's identity: its zone member's name, a slash and its GUID's "D" text.</summary>
    /// <param name="actor">The spawner.</param>
    /// <returns>The identity.</returns>
    internal static string IdentityOf(OblivionPspPlacedActor actor)
    {
        ArgumentNullException.ThrowIfNull(actor);
        return actor.ZoneMember + "/" + actor.EntityGuid.ToString("D", CultureInfo.InvariantCulture);
    }

    // ----- OPTM -----

    private static GenericEsmRecord BuildTemplate(OblivionPspActorTemplate template, string editorId, Context context)
    {
        // Templates were read in the 2007-1-31 program only: any other build's template states stored values.
        var labelProgram = ProgramOf(context.BuildLabel);
        var read = labelProgram == Program.January31;
        var reading = new Reading(read ? Program.January31 : Program.None, read, context.BuildLabel);
        var rules = new RuleSet();
        var basis = new List<string>();
        var front = new FieldList(context.Budget);
        front.Text("TemplateMember", TemplateSentence(template));

        // Rule Q8 was read in CEnemyBehaviourLoot's reader only: a template entity of another class states its key.
        var nameRead = read && string.Equals(template.EntityClass, TemplateLoot, StringComparison.Ordinal);
        var nameNotRead = read && !nameRead ? "not read for this class" : reading.NotRead;
        var name = TemplateName(template, context.Strings);
        front.Text("ShownName", ShownNameUpFront(name, nameRead, nameNotRead));
        basis.Add(TemplateShownNameBasis(name, nameRead, nameNotRead, rules));

        var count = context.Set.SpawnersNaming(template.MemberName);
        front.Text("SpawnedBy", SpawnedByUpFront(template.MemberName, count, read, reading.NotRead));
        basis.Add(SpawnedByBasis(template.MemberName, count, read, reading.NotRead, rules));

        front.Text("Model", ModelUpFront(template));
        if (ModelBasis(template, read, reading.NotRead, rules) is { } modelBasis)
        {
            basis.Add(modelBasis);
        }

        front.Text("Member", ClassicRecordNaming.ToEditorId(template.MemberName));
        string TemplateHowToRead(bool rulesCited)
        {
            return read || labelProgram == Program.None
                ? HowToRead(reading, false, rulesCited)
                : FieldWords +
                  " This build's program was read for its spawners, not for its templates: the record states stored values only.";
        }

        var details = new FieldList(context.Budget);
        var readPairs = read && template.Pairs.Count > 0;
        details.Lines("Pairs", PairLines(template.Pairs, TemplateLoot,
            OblivionPspSpawnerSections.TemplateFirstPairTextIndex, readPairs
                ? "Items a character made from it holds (" + rules.Cite(Rule.Q6) +
                  "): name and count from CEnemyBehaviourLoot 12; a spawner's own pairs follow them, or replace pair k where its CLootableSpawner 12 is not zero, and the list is cut to the loot kind's maximum."
                : null, readPairs ? rules : null, reading.NotRead));
        details.Lines("Resources", ResourceLines(template));
        details.Lines("Entities", EntityLines(template));
        details.Lines("Commands", CommandLines(template.Commands));
        details.Lines("Notes", [.. template.Notes]);

        var fields = Assemble(front, TemplateHowToRead, rules, basis, details, reading.Label, context.Budget,
            out var over);
        foreach (var (field, value) in OblivionPspActors.Fields(
                     OblivionPspActorBody.Resolve(template, context.Set.SpareParts, context.BuildLabel)))
        {
            fields[field] = value;
        }

        context.NoteOverBudget(template.MemberIndex, editorId, over);
        return OblivionPspRecordLinks.Attach(new GenericEsmRecord
        {
            FormId = MemberRecordId(template.MemberName, OblivionPspRecordSource.TemplateDomain),
            RecordType = OblivionPspRecordSource.TemplateRecordType,
            EditorId = editorId,
            FullName = name.FullName ?? template.MemberName,
            Fields = fields
        }, new OblivionPspRecordLinks
        {
            MemberRecordId = MemberRecordId(template.MemberName, OblivionPspRecordSource.Domain)
        });
    }

    private static string TemplateSentence(OblivionPspActorTemplate template)
    {
        var culture = CultureInfo.InvariantCulture;
        var member = template.MemberName;
        if (template.EntityCount == 0)
        {
            return "A template member (" + member + ") holding no entity: no entity is read as the template.";
        }

        if (template.EntityCount == 1)
        {
            var single = "A template member (" + member + ") holding one entity of class " + template.EntityClasses[0];
            return template.TemplateEntityOrdinal is null
                ? single + "; it is not read as the template (see Notes)."
                : single + ".";
        }

        return template.TemplateEntityOrdinal is { } ordinal
            ? string.Create(culture,
                $"A template member ({member}) holding {template.EntityCount} entities; entity {ordinal}, the first of class {template.Family}, the text before the first dot of its name, is read as the template.")
            : string.Create(culture,
                $"A template member ({member}) holding {template.EntityCount} entities, none of class {template.Family}, the text before the first dot of its name: no entity is read as the template.");
    }

    private static NameChoice TemplateName(OblivionPspActorTemplate template, OblivionPspStringDatabase? strings)
    {
        var (key, source) = template.ShownNameKeyText is { Length: > 0 } templateKey
            ? (templateKey, KeySource.Template)
            : (DefaultNameKey, KeySource.Default);
        var found = Find(strings, key);
        var text = found is { } entry ? Summary(entry.Entry.Text) : null;
        var fullName = text ?? (source == KeySource.Default ? null : Summary(key));
        return new NameChoice(key, source, found, text, fullName, strings is not null);
    }

    private static string TemplateShownNameBasis(NameChoice name, bool read, string notRead, RuleSet rules)
    {
        var stored = name.Source == KeySource.Template
            ? "CEnemyBehaviourLoot 1 " + Quote(name.Key)
            : "CEnemyBehaviourLoot 1 holds no key, so " + DefaultNameKey;
        if (read)
        {
            var subject = name.Source == KeySource.Template
                ? "ShownName: " + stored + ", the name key of a character made from it"
                : "ShownName: " + stored + " is the name key of a character made from it";
            return subject + " unless the spawner's CLootableSpawner 1 is not empty (" + rules.Cite(Rule.Q8) + ")" +
                   KeyClause(name) + ".";
        }

        return "ShownName: " + stored + ", " + OrderOfKeys + KeyClause(name) + "; " + notRead + ".";
    }

    private static string SpawnedByUpFront(string member, int count, bool read, string notRead)
    {
        if (count > 0)
        {
            return count == 1
                ? "1 spawner names it."
                : string.Create(CultureInfo.InvariantCulture, $"{count} spawners name it.");
        }

        if (!read)
        {
            return "No placed spawner names it; what else loads it: " + notRead + ".";
        }

        return OtherLoader(member) is { } loader
            ? "No placed spawner names it; " + loader + "."
            : "No placed spawner names it, and the template loader's other direct callers load other names.";
    }

    private static string SpawnedByBasis(string member, int count, bool read, string notRead, RuleSet rules)
    {
        var culture = CultureInfo.InvariantCulture;
        if (!read)
        {
            return "SpawnedBy: counted by BMT over the spawners' CGenericSpawner 0; " + notRead + ".";
        }

        if (count > 0)
        {
            var spawners = count == 1
                ? "1 spawner of this build names"
                : string.Create(culture, $"{count} spawners of this build name");
            return "SpawnedBy: " + spawners + " it in CGenericSpawner 0 (" + rules.Cite(Rule.Q3) + ").";
        }

        return OtherLoader(member) is { } loader
            ? "SpawnedBy: no spawner names it in CGenericSpawner 0; " + loader + " (" + rules.Cite(Rule.Q15) + ")."
            : "SpawnedBy: no spawner names it in CGenericSpawner 0, and the template loader's other direct callers in the 2007-1-31 program load other names (" +
              rules.Cite(Rule.Q15) + ").";
    }

    /// <summary>Who else loads a template in the 2007-1-31 program, by the reading's list of the loader's callers.</summary>
    private static string? OtherLoader(string member)
    {
        if (string.Equals(member, PaperDollMember, StringComparison.Ordinal))
        {
            return "the paper doll menu loads it";
        }

        if (string.Equals(member, ClothSackMember, StringComparison.Ordinal))
        {
            return "five other places in the program load it";
        }

        if (string.Equals(member, PlayerMember, StringComparison.Ordinal))
        {
            return "a loader outside the placed spawners loads it";
        }

        return GoodiesMembers.Contains(member, StringComparer.Ordinal)
            ? "one other place in the program loads it"
            : null;
    }

    private static string ModelUpFront(OblivionPspActorTemplate template)
    {
        if (template.TemplateEntityOrdinal is null)
        {
            return "No entity is read as the template.";
        }

        return template.ModelAddress ?? "No CLUMP or RWS attachment.";
    }

    private static string? ModelBasis(OblivionPspActorTemplate template, bool read, string notRead, RuleSet rules)
    {
        if (template.TemplateEntityOrdinal is null || template.Model is not { } model)
        {
            return null;
        }

        if (model.Kind == OblivionPspPlacedModelKind.Rws)
        {
            return "Model: the entity's first RWS attachment, as BMT chooses it when no CLUMP attachment resolves.";
        }

        return read
            ? "Model: the entity's first CLUMP attachment, the model the base attach clones (" + rules.Cite(Rule.Model) +
              ")."
            : "Model: the entity's first CLUMP attachment, as BMT chooses it; " + notRead + ".";
    }

    private static string[] ResourceLines(OblivionPspActorTemplate template)
    {
        return
        [
            .. template.ResourcesByType.Select(static resource =>
                string.Create(CultureInfo.InvariantCulture, $"{resource.TypeName}: {resource.Count}"))
        ];
    }

    private static string[] EntityLines(OblivionPspActorTemplate template)
    {
        var lines = new string[template.EntityClasses.Count];
        for (var ordinal = 0; ordinal < lines.Length; ordinal++)
        {
            var line = string.Create(CultureInfo.InvariantCulture, $"{ordinal}: {template.EntityClasses[ordinal]}");
            lines[ordinal] = template.TemplateEntityOrdinal == ordinal ? line + " (read as the template)" : line;
        }

        return lines;
    }

    // ----- OPAC -----

    private static GenericEsmRecord BuildActor(OblivionPspPlacedActor actor, uint index, string editorId,
        string? editorIdNote, Context context)
    {
        var layout = actor.Layout;
        var reading = ReadingOf(context.BuildLabel, layout);
        var january = reading.Program == Program.January31 && reading.Matches;
        var april = reading.Program == Program.April27 && reading.Matches;
        var november = reading.Program == Program.November21 && reading.Matches;
        var notRead = reading.NotRead;
        var template = actor.TemplateMember is { } member ? context.TemplateOf(member) : null;
        var rules = new RuleSet();
        var basis = new List<string>();
        var maximum = WordAt(actor, BaseSpawner, 4);
        var trigger = actor.TriggerMessage;

        var front = new FieldList(context.Budget);
        front.Text("Spawner", SpawnerUpFront(actor, reading, maximum));
        if (SpawnerBasis(actor, reading, maximum, rules) is { } spawnerBasis)
        {
            basis.Add(spawnerBasis);
        }

        var name = ActorName(actor, template, context.Strings);
        front.Text("ShownName", ShownNameUpFront(name, january, notRead));
        basis.Add(ActorShownNameBasis(name, january, notRead, rules));
        front.Text("Zone", ZoneUpFront(actor));
        if (TemplateUpFront(actor, context) is { } templateText)
        {
            front.Text("Template", templateText);
            basis.Add(TemplateBasis(actor, reading, rules));
        }

        if (template?.ModelAddress is { } address)
        {
            front.Text("Template Model", address);
        }

        if (actor.ConversationName is not null && layout?.ConversationIndex is { } conversationIndex)
        {
            front.Text("Conversation", actor.ConversationName);
            basis.Add(january || april || november
                ? string.Create(CultureInfo.InvariantCulture,
                    $"Conversation: CGenericSpawner {conversationIndex}, its character's conversation name ({rules.Cite(Rule.Q1b)}).")
                : string.Create(CultureInfo.InvariantCulture,
                    $"Conversation: CGenericSpawner {conversationIndex}; {notRead}."));
        }

        var spawnG36 = layout is not null && string.Equals(layout.Family, "SPAWN_G36", StringComparison.Ordinal);

        var details = new FieldList(context.Budget);
        details.Text("StartMessage", StartMessage(actor, january, april, november, notRead, rules));
        details.Lines("ListenerSlots", ListenerLines(actor, january, april, notRead, rules));
        details.Text("TriggerMessage", TriggerDetail(actor, trigger, maximum, january, notRead, rules));
        details.Text("DeathMessage", SentMessage(actor.DeathMessage, OblivionPspSpawnerSections.DeathMessageIndex,
            "when it has died", january, notRead, rules));
        details.Text("OtherMessage", SentMessage(actor.OtherMessage, OblivionPspSpawnerSections.OtherMessageIndex,
            "when it begins dying", january, notRead, rules));
        details.Lines("FixedMessages", FixedLines(actor, january, notRead, rules));
        details.Text("DespawnMessage", DespawnDetail(actor, april, notRead, rules));
        details.Text("BehaviourName", NamedText(actor.BehaviourName, layout?.BehaviourNameIndex,
            january && actor.BehaviourName is not null
                ? "kept by its character (" + rules.Cite(Rule.Q10) + "); its use: not read."
                : null, notRead));
        details.Text("EffectName", NamedText(actor.EffectName, layout?.EffectNameIndex,
            january && actor.EffectName is not null
                ? "a sound effect name its character keeps (" + rules.Cite(Rule.Q10) + ")."
                : null, notRead));
        details.Text("LootTag", actor.LootTag is { } tag ? Quote(tag) + " (CLootableSpawner 0)." : null);
        var readPairs = january && actor.Pairs.Count > 0;
        details.Lines("Pairs", PairLines(actor.Pairs, Lootable, OblivionPspSpawnerSections.FirstPairTextIndex,
            readPairs ? ActorPairsHeader(actor, rules) : null, readPairs ? rules : null, notRead));
        details.Text("Layout", LayoutSentence(actor));
        details.Text("Entity", EntitySentence(actor));
        details.Text("Matrix", MatrixText(actor.Matrix));
        details.Lines("Commands", CommandLines(actor.Commands));
        details.Lines("Notes", [.. actor.Notes]);
        details.Text("EditorIdNote", editorIdNote);

        var fields = Assemble(front, cited => HowToRead(reading, spawnG36, cited), rules, basis, details,
            reading.Label, context.Budget, out var over);
        context.NoteOverBudget(actor.ZoneMemberIndex, editorId, over);
        return OblivionPspRecordLinks.Attach(new GenericEsmRecord
        {
            FormId = ClassicFormIdScheme.Compose(OblivionPspRecordSource.ActorDomain, index),
            RecordType = OblivionPspRecordSource.ActorRecordType,
            EditorId = editorId,
            FullName = name.FullName ?? ActorFallbackName(actor),
            Fields = fields
        }, new OblivionPspRecordLinks
        {
            ZoneRecordId = MemberRecordId(actor.ZoneMember, OblivionPspRecordSource.Domain),
            MapPlacement = OblivionPspWorldMarkers.Position(actor.Matrix) is not null
                ? new OblivionPspMapPlacement(OblivionPspWorldIds.Zone(actor.ZoneMember),
                    OblivionPspWorldLegend.Element(actor.EntityOrdinal))
                : null,
            TemplateRecordId = actor.TemplateMember is { } templateMember
                ? MemberRecordId(templateMember,
                    template is null ? OblivionPspRecordSource.Domain : OblivionPspRecordSource.TemplateDomain)
                : null
        });
    }

    private static uint MemberRecordId(string name, byte domain) =>
        ClassicFormIdScheme.Compose(domain, ClassicNameHash.Of(name, 24));

    private static string SpawnerUpFront(OblivionPspPlacedActor actor, Reading reading, uint? maximum)
    {
        var layoutClause = LayoutClause(actor);
        if (reading.Program == Program.None)
        {
            return "A spawner; this build's program was not read." + layoutClause;
        }

        // Rule Q3 compares the name exactly: a text no member holds under that exact name creates nothing that was read.
        if (!string.IsNullOrEmpty(actor.TemplateText) &&
            !string.Equals(actor.TemplateText, actor.TemplateMember, StringComparison.Ordinal))
        {
            return "Names a template that no member of this pack has under that exact name.";
        }

        if (!reading.Matches)
        {
            return "Creates a character from a template." + layoutClause;
        }

        if (reading.Program == Program.November21)
        {
            return "Creates a character from a template. When and how often: not read for this build.";
        }

        if (string.IsNullOrEmpty(actor.TemplateText))
        {
            return "Names no template.";
        }

        if (reading.Program == Program.April27)
        {
            return "Creates a character from its template. When and how often: not read for this build.";
        }

        return actor.TriggerMessage is { } trigger
            ? "Creates a character from its template when it hears " + Quote(trigger) + AtMost(maximum) + "."
            : "Creates a character from its template when triggered; it names no trigger message.";
    }

    private static string LayoutClause(OblivionPspPlacedActor actor)
    {
        return actor.Layout switch
        {
            null => " Its commands match no known layout.",
            _ => string.Empty
        };
    }

    private static string AtMost(uint? maximum)
    {
        return maximum switch
        {
            null => string.Empty,
            1 => ", at most 1 time",
            _ => string.Create(CultureInfo.InvariantCulture, $", at most {maximum.Value} times")
        };
    }

    private static string? SpawnerBasis(OblivionPspPlacedActor actor, Reading reading, uint? maximum, RuleSet rules)
    {
        var culture = CultureInfo.InvariantCulture;
        if (reading.Program == Program.None)
        {
            return null;
        }

        if (!string.IsNullOrEmpty(actor.TemplateText) &&
            !string.Equals(actor.TemplateText, actor.TemplateMember, StringComparison.Ordinal))
        {
            return "Spawner: CGenericSpawner 0 " + Quote(actor.TemplateText) +
                   " names no member of this pack under that exact name; whether a character is created then is not read.";
        }

        if (!reading.Matches)
        {
            return actor.Layout is { } other
                ? "Spawner: the character takes this spawner's commands (" + rules.Cite(Rule.Q1a) +
                  "); its commands hold the layout " + other.Family +
                  ", not the one this build's program was read for, so which command names the template, and when and how often: not read for this layout."
                : "Spawner: the character takes this spawner's commands (" + rules.Cite(Rule.Q1a) +
                  "); which command names the template, and when and how often: not read for this layout.";
        }

        if (reading.Program == Program.November21)
        {
            return "Spawner: the character takes this spawner's commands (" + rules.Cite(Rule.Q1a) +
                   "); which command names the template, and when and how often: not read for this build.";
        }

        if (reading.Program == Program.April27)
        {
            return string.IsNullOrEmpty(actor.TemplateText)
                ? "Spawner: CGenericSpawner 0 is empty."
                : "Spawner: the character takes this spawner's commands (" + rules.Cite(Rule.Q1a) +
                  "); its trigger and count (CBaseSpawner 2 and 4): not read for this build.";
        }

        string first;
        if (string.IsNullOrEmpty(actor.TemplateText))
        {
            first = "CGenericSpawner 0 is empty, and the 2007-1-31 program loads no template for such a spawner (" +
                    rules.Cite(Rule.Q3e) + ").";
        }
        else if (actor.TriggerMessage is { } trigger)
        {
            first = "created when it hears CBaseSpawner 2 " + Quote(trigger) + " (" + rules.Cite(Rule.Q4) +
                    "), and the character takes this spawner's commands (" + rules.Cite(Rule.Q1a) + ").";
        }
        else
        {
            first = "its trigger message, CBaseSpawner 2, is empty (" + rules.Cite(Rule.Q4) +
                    "); the character takes this spawner's commands (" + rules.Cite(Rule.Q1a) + ").";
        }

        var count = maximum switch
        {
            null => string.Empty,
            1 => " At most CBaseSpawner 4 = 1 creation until its reset message, CBaseSpawner 3 (" + rules.Cite(Rule.Q5) +
                 ").",
            _ => string.Create(culture,
                $" At most CBaseSpawner 4 = {maximum.Value} creations until its reset message, CBaseSpawner 3 ({rules.Cite(Rule.Q5)}).")
        };
        return "Spawner: " + first + count;
    }

    private static NameChoice ActorName(OblivionPspPlacedActor actor, OblivionPspActorTemplate? template,
        OblivionPspStringDatabase? strings)
    {
        string key;
        KeySource source;
        if (actor.ShownNameKeyText is { Length: > 0 } spawnerKey)
        {
            key = spawnerKey;
            source = KeySource.Spawner;
        }
        else if (template?.ShownNameKeyText is { Length: > 0 } templateKey)
        {
            key = templateKey;
            source = KeySource.Template;
        }
        else
        {
            key = DefaultNameKey;
            source = KeySource.Default;
        }

        var found = Find(strings, key);
        var text = found is { } entry ? Summary(entry.Entry.Text) : null;
        var fullName = text ?? (source == KeySource.Default ? null : Summary(key));
        return new NameChoice(key, source, found, text, fullName, strings is not null);
    }

    private static string ActorFallbackName(OblivionPspPlacedActor actor)
    {
        return string.IsNullOrEmpty(actor.TemplateText)
            ? actor.ZoneMember
            : Summary(actor.TemplateText) ?? actor.ZoneMember;
    }

    /// <summary>The up-front ShownName: the text alone where the program was read, else with BMT's order stated.</summary>
    private static string ShownNameUpFront(NameChoice name, bool read, string notRead)
    {
        string core;
        if (name.Text is { } text)
        {
            core = text;
        }
        else if (name.Source == KeySource.Default)
        {
            core = "No name key.";
        }
        else
        {
            core = Quote(name.Key) + ": no string has this key.";
        }

        if (read)
        {
            return core;
        }

        var suffix = " (" + OrderOfKeys + "; " + notRead + ")";
        return core.EndsWith('.') ? core[..^1] + suffix + "." : core + suffix;
    }

    private static string ActorShownNameBasis(NameChoice name, bool read, string notRead, RuleSet rules)
    {
        var stored = name.Source switch
        {
            KeySource.Spawner => "CLootableSpawner 1 " + Quote(name.Key),
            KeySource.Template => "the template's CEnemyBehaviourLoot 1 " + Quote(name.Key),
            _ => DefaultNameKey
        };
        if (read)
        {
            var subject = name.Source switch
            {
                KeySource.Spawner => "ShownName: " + stored + ", the name key of its character",
                KeySource.Template => "ShownName: " + stored +
                                      ", the name key of its character since CLootableSpawner 1 is empty",
                _ => "ShownName: neither CLootableSpawner 1 nor the template's CEnemyBehaviourLoot 1 holds a key, so the game uses " +
                     stored
            };
            return subject + " (" + rules.Cite(Rule.Q8) + ")" + KeyClause(name) + ".";
        }

        return "ShownName: BMT's order of keys (the spawner's CLootableSpawner 1, else the template's CEnemyBehaviourLoot 1, else " +
               DefaultNameKey + ") gives " + stored + KeyClause(name) + "; " + notRead + ".";
    }

    /// <summary>What the read database holds for the chosen key.</summary>
    private static string KeyClause(NameChoice name)
    {
        if (name.Found is { } found)
        {
            return string.Create(CultureInfo.InvariantCulture,
                $"; its string has the key 0x{found.Key:X8} by the read database's own key rule (which hash the game looks it up by is not read)");
        }

        return name.HasDatabase
            ? "; no string of the read database has its key"
            : "; no string database was read";
    }

    private static string ZoneUpFront(OblivionPspPlacedActor actor)
    {
        var editorId = ClassicRecordNaming.ToEditorId(actor.ZoneMember);
        var zone = string.Equals(editorId, actor.ZoneMember, StringComparison.Ordinal)
            ? actor.ZoneMember
            : actor.ZoneMember + " (record " + editorId + ")";
        return actor.Matrix is { } matrix
            ? zone + ", at " + Vector(matrix.Position) + "."
            : zone + "; it holds no placement.";
    }

    private static string? TemplateUpFront(OblivionPspPlacedActor actor, Context context)
    {
        if (actor.Layout is null || string.IsNullOrEmpty(actor.TemplateText))
        {
            return null;
        }

        if (actor.TemplateMember is not { } member)
        {
            return OblivionPspStringDatabase.Escape(actor.TemplateText) + ": no member of this pack has that name.";
        }

        if (context.TemplateEditorId(member) is { } templateRecord)
        {
            return member + " (record " + templateRecord + ")";
        }

        var entryRecord = ClassicRecordNaming.ToEditorId(member);
        return string.Equals(entryRecord, member, StringComparison.Ordinal)
            ? member
            : member + " (record " + entryRecord + ")";
    }

    private static string TemplateBasis(OblivionPspPlacedActor actor, Reading reading, RuleSet rules)
    {
        var text = actor.TemplateText ?? string.Empty;
        if (actor.TemplateMember is not { } member)
        {
            return "Template: CGenericSpawner 0 " + Quote(text) + " names no member of this pack.";
        }

        var exact = string.Equals(text, member, StringComparison.Ordinal);
        if (reading.Program == Program.January31 && reading.Matches)
        {
            return exact
                ? "Template: named by CGenericSpawner 0, compared exactly (" + rules.Cite(Rule.Q3) + ")."
                : "Template: named by CGenericSpawner 0 " + Quote(text) + ", which matches the member " + member +
                  " only ignoring case; the 2007-1-31 program compares names exactly (" + rules.Cite(Rule.Q3) + ").";
        }

        var caseClause = exact
            ? string.Empty
            : " The stored text " + Quote(text) + " matches the member " + member + " only ignoring case.";
        return reading.Program == Program.April27 && reading.Matches
            ? "Template: named by CGenericSpawner 0, which the 2007-4-27 program keeps as the template's name (" +
              rules.Cite(Rule.Q3) + ")." + caseClause
            : "Template: named by CGenericSpawner 0; " + reading.NotRead + "." + caseClause;
    }

    /// <summary>
    ///     HowToRead: for a read build, the reading sentence when the record cites a rule, else the stored-values
    ///     sentence; for any other build, that its program was not read.
    /// </summary>
    private static string HowToRead(Reading reading, bool spawnG36, bool rulesCited)
    {
        if (reading.Program != Program.None)
        {
            return rulesCited
                ? FieldWords + " What this record says the game does was read in the " + reading.Label +
                  " program; each rule's mark in Rules says whether one reader or two read it. Basis names the stored commands behind the lines above."
                : FieldWords + " This record states stored values only.";
        }

        var text = FieldWords + " This build's program was not read: the record states stored values only.";
        if (spawnG36 && (string.Equals(reading.Label, January11, StringComparison.Ordinal) ||
                         string.Equals(reading.Label, February1, StringComparison.Ordinal)))
        {
            text += " This build's spawners hold the layout SPAWN_G36 of the 2007-1-31 build, whose program was read; that the two programs agree is not read.";
        }

        return text;
    }

    private static string? StartMessage(OblivionPspPlacedActor actor, bool january, bool april, bool november,
        string notRead, RuleSet rules)
    {
        if (actor.StartMessage is not { } text || actor.Layout?.StartMessageIndex is not { } at)
        {
            return null;
        }

        var culture = CultureInfo.InvariantCulture;
        if (january)
        {
            return string.Create(culture,
                $"{Quote(text)} (CGenericSpawner {at}): on this message its character opens its conversation, when its conversation's state allows ({rules.Cite(Rule.Q10)}).");
        }

        if (november)
        {
            return string.Create(culture,
                $"{Quote(text)} (CGenericSpawner {at}): a name its character listens for ({rules.Cite(Rule.Q1b)}); what it does on it: not read for this build.");
        }

        return april
            ? string.Create(culture,
                $"{Quote(text)} (CGenericSpawner {at}): a name its character listens for ({rules.Cite(Rule.Q10)}); what it does on it: not read for this build.")
            : string.Create(culture, $"{Quote(text)} at CGenericSpawner {at}; {notRead}.");
    }

    private static string[] ListenerLines(OblivionPspPlacedActor actor, bool january, bool april, string notRead,
        RuleSet rules)
    {
        if (actor.Listeners.Count == 0)
        {
            return [];
        }

        var culture = CultureInfo.InvariantCulture;
        var lines = new List<string>(actor.Listeners.Count + 1);
        foreach (var listener in actor.Listeners)
        {
            var slot = string.Create(culture, $"CGenericSpawner {listener.CommandIndex} {Quote(listener.Text)}");
            if (january)
            {
                var number = listener.Number is { } stored
                    ? ", and the stored " + OblivionPspStringDatabase.Escape(stored) + " is not used"
                    : string.Empty;
                lines.Add(slot + ": its character listens for " + OblivionPspStringDatabase.Escape(listener.Name) +
                          "; when that message comes, the state number used is the sender's" + number + " (" +
                          rules.Cite(Rule.Q7) + ").");
            }
            else if (april)
            {
                lines.Add(slot + ": one of the 8 names its character listens for (" + rules.Cite(Rule.Q1b) + ", " +
                          rules.Cite(Rule.Conversation12) +
                          "); how this build splits the text at its space: not read for this build.");
            }
            else
            {
                lines.Add(slot + "; " + notRead + ".");
            }
        }

        if (january)
        {
            lines.Add("The state it sets is its conversation's current State (" + rules.Cite(Rule.Conversation12) + ").");
        }

        return [.. lines];
    }

    private static string? TriggerDetail(OblivionPspPlacedActor actor, string? trigger, uint? maximum, bool january,
        string notRead, RuleSet rules)
    {
        if (trigger is null)
        {
            return null;
        }

        if (!january)
        {
            return Quote(trigger) + " at CBaseSpawner 2; " + notRead + ".";
        }

        var culture = CultureInfo.InvariantCulture;
        var builder = new StringBuilder("Acts on ").Append(Quote(trigger)).Append(" (CBaseSpawner 2)");
        if (string.Equals(trigger, ZoneActivate, StringComparison.Ordinal))
        {
            builder.Append(", which a zone sends as it goes live; it hears any zone's, as the trigger is not filtered by zone");
        }

        builder.Append(" (").Append(rules.Cite(Rule.Q4)).Append(").");
        if (WordAt(actor, BaseSpawner, 6) is { } waitWord)
        {
            var wait = BitConverter.UInt32BitsToSingle(waitWord);
            if (wait == 0f)
            {
                builder.Append(" Wait CBaseSpawner 6 = 0: none.");
            }
            else if (wait < 0f)
            {
                builder.Append(string.Create(culture,
                    $" Wait CBaseSpawner 6 = {wait.ToString("R", culture)} seconds: 0 or less, none."));
            }
            else
            {
                builder.Append(string.Create(culture, $" Wait CBaseSpawner 6 = {wait.ToString("R", culture)} seconds."));
            }
        }

        if (maximum is { } most)
        {
            builder.Append(culture, $" At most {most} (CBaseSpawner 4, {rules.Cite(Rule.Q5)}).");
        }

        var pause = TextAt(actor, BaseSpawner, 0) ?? string.Empty;
        var resume = TextAt(actor, BaseSpawner, 1) ?? string.Empty;
        var reset = TextAt(actor, BaseSpawner, 3) ?? string.Empty;
        builder.Append(pause.Length == 0 && resume.Length == 0 && reset.Length == 0
            ? " Pause, resume and reset messages (CBaseSpawner 0, 1, 3): empty."
            : " Pause " + Quote(pause) + ", resume " + Quote(resume) + ", reset " + Quote(reset) +
              " (CBaseSpawner 0, 1, 3).");
        if (resume.Length > 0 && WordAt(actor, BaseSpawner, 9) is { } pending)
        {
            builder.Append(culture,
                $" Resume acts on a pending trigger only when CBaseSpawner 9 is not zero; it holds {pending}.");
        }

        if (reset.Length > 0)
        {
            builder.Append(" A reset also cancels a running wait.");
        }

        if (WordAt(actor, BaseSpawner, 8) is { } group)
        {
            builder.Append(culture,
                $" Group CBaseSpawner 8 = {group}: a group of that number, if one exists, may refuse ({rules.Cite(Rule.Q4)}).");
        }

        return builder.ToString();
    }

    private static string? SentMessage(string? text, int index, string moment, bool january, string notRead,
        RuleSet rules)
    {
        if (text is null)
        {
            return null;
        }

        var culture = CultureInfo.InvariantCulture;
        return january
            ? string.Create(culture,
                $"{Quote(text)} (CBaseSpawner {index}): its character sends it {moment} ({rules.Cite(Rule.Q4s)}).")
            : string.Create(culture, $"{Quote(text)} at CBaseSpawner {index}; {notRead}.");
    }

    private static string[] FixedLines(OblivionPspPlacedActor actor, bool january, string notRead, RuleSet rules)
    {
        if (actor.Layout?.FirstFixedMessageIndex is not { } first || actor.FixedMessages.Count == 0)
        {
            return [];
        }

        var culture = CultureInfo.InvariantCulture;
        var lines = new List<string>(actor.FixedMessages.Count + 1);
        if (january)
        {
            lines.Add("Names its character listens for (" + rules.Cite(Rule.Q10) + "):");
        }

        for (var slot = 0; slot < actor.FixedMessages.Count; slot++)
        {
            var index = first + slot;
            var line = string.Create(culture, $"CGenericSpawner {index} {Quote(actor.FixedMessages[slot])}");
            if (january)
            {
                if (actor.FixedMessages[slot].Length == 0)
                {
                    line += ": empty";
                }
                else
                {
                    line += index switch
                    {
                        1 => ": turns its movement off",
                        2 => ": turns its movement on",
                        _ => ": its effect is not read"
                    };
                }
            }

            lines.Add(line);
        }

        if (!january)
        {
            lines.Add("Their use: " + notRead + ".");
        }

        return [.. lines];
    }

    private static string? DespawnDetail(OblivionPspPlacedActor actor, bool april, string notRead, RuleSet rules)
    {
        if (actor.DespawnMessage is not { } text || actor.Layout?.DespawnMessageIndex is not { } at)
        {
            return null;
        }

        var culture = CultureInfo.InvariantCulture;
        return april
            ? string.Create(culture,
                $"{Quote(text)} (CGenericSpawner {at}): its character listens for it and then asks for its state 5 ({rules.Cite(Rule.Q5d)}); that this removes it is Inferred, not read.")
            : string.Create(culture, $"{Quote(text)} at CGenericSpawner {at}; {notRead}.");
    }

    private static string? NamedText(string? text, int? index, string? readTail, string notRead)
    {
        if (text is null || index is not { } at)
        {
            return null;
        }

        var culture = CultureInfo.InvariantCulture;
        return readTail is null
            ? string.Create(culture, $"{Quote(text)} at CGenericSpawner {at}; {notRead}.")
            : string.Create(culture, $"{Quote(text)} (CGenericSpawner {at}), {readTail}");
    }

    private static string ActorPairsHeader(OblivionPspPlacedActor actor, RuleSet rules)
    {
        return WordAt(actor, Lootable, 12) switch
        {
            0 => "Items its character holds, added after its template's and then cut to its loot kind's maximum (" +
                 rules.Cite(Rule.Q6) + "): name and count from CLootableSpawner 13.",
            { } flag => string.Create(CultureInfo.InvariantCulture,
                $"Items its character holds: CLootableSpawner 12 = {flag}, so pair k replaces the template's pair k; the list is then cut to its loot kind's maximum ({rules.Cite(Rule.Q6)})."),
            null => "Items its character holds (" + rules.Cite(Rule.Q6) +
                    "): name and count from CLootableSpawner 13; CLootableSpawner 12 holds no word, so whether they replace the template's is not read; the list is then cut to its loot kind's maximum."
        };
    }

    /// <summary>
    ///     A pair field: the read header and the pairs with the game's count and skip rules, or the stored pairs with
    ///     the not-read header (<paramref name="readHeader" /> null).
    /// </summary>
    private static string[] PairLines(IReadOnlyList<OblivionPspActorPair> pairs, string section, int firstText,
        string? readHeader, RuleSet? rules, string notRead)
    {
        if (pairs.Count == 0)
        {
            return [];
        }

        var culture = CultureInfo.InvariantCulture;
        var lines = new string[pairs.Count + 1];
        lines[0] = readHeader ?? string.Create(culture,
            $"Texts and the word after each, from {section} {firstText}; {notRead}.");
        for (var position = 0; position < pairs.Count; position++)
        {
            var pair = pairs[position];
            var line = string.Create(culture,
                $"{pair.TextIndex}/{pair.TextIndex + 1}: {OblivionPspStringDatabase.Escape(pair.Text)}, {pair.Word}");
            if (rules is not null && string.Equals(pair.Text, NoneItem, StringComparison.Ordinal))
            {
                line += " (skipped by the game, " + rules.Cite(Rule.Q6) + ")";
            }
            else if (rules is not null && pair.Word == 0)
            {
                line += " (counted as 1, " + rules.Cite(Rule.Q6) + ")";
            }

            lines[position + 1] = line;
        }

        return lines;
    }

    private static string LayoutSentence(OblivionPspPlacedActor actor)
    {
        if (actor.Layout is not { } layout)
        {
            return actor.Notes.Count > 0 ? "No layout: " + actor.Notes[0] + "." : "No layout.";
        }

        var culture = CultureInfo.InvariantCulture;
        var anchors = string.Join(", ", layout.Anchors.Select(anchor => anchor.Index.ToString(culture)));
        var anchorWords = layout.Anchors.Count == 1 ? "the anchor " + anchors + " holds" : "anchors " + anchors + " hold";
        return string.Create(culture,
            $"{layout.Family}: {layout.CommandCount} CGenericSpawner commands, indices 0 to {layout.CommandCount - 1}, {anchorWords}.");
    }

    private static string EntitySentence(OblivionPspPlacedActor actor)
    {
        var name = actor.Name.Length == 0 ? "empty" : Quote(actor.Name);
        return string.Create(CultureInfo.InvariantCulture,
            $"class {actor.EntityClass}, entity {actor.EntityOrdinal} of {actor.ZoneMember}, GUID {actor.EntityGuid:D}, CBaseBehaviour 0 {name}");
    }

    private static string MatrixText(OblivionPspMatrix? matrix)
    {
        return matrix is { } value
            ? "right " + Vector(value.Right) + ", up " + Vector(value.Up) + ", at " + Vector(value.At) + ", position " +
              Vector(value.Position)
            : "none";
    }

    private static string Vector(Vector3 value)
    {
        var culture = CultureInfo.InvariantCulture;
        return "(" + value.X.ToString("0.###", culture) + ", " + value.Y.ToString("0.###", culture) + ", " +
               value.Z.ToString("0.###", culture) + ")";
    }

    private static string[] CommandLines(IReadOnlyList<OblivionPspCommandValue> commands)
    {
        var lines = new string[commands.Count];
        for (var position = 0; position < lines.Length; position++)
        {
            var command = commands[position];
            lines[position] = string.Create(CultureInfo.InvariantCulture,
                $"{command.Section} {command.Index} = {command.Render()}");
        }

        return lines;
    }

    // ----- Shared -----

    /// <summary>
    ///     The record's fields: the up-front block, HowToRead last of it (written once the record's rules are known),
    ///     then Rules and Basis, then the details.
    /// </summary>
    private static Dictionary<string, object?> Assemble(FieldList front, Func<bool, string> howToRead,
        RuleSet rules, List<string> basis, FieldList details, string? label, int budget, out List<string> overBudget)
    {
        var ruleLines = rules.Lines(label);
        front.Text("HowToRead", howToRead(ruleLines.Length > 0));
        var head = new FieldList(budget);
        head.Lines("Rules", ruleLines);
        head.Lines("Basis", [.. basis]);
        var fields = new Dictionary<string, object?>(StringComparer.Ordinal);
        overBudget = [];
        foreach (var part in new[] { front, head, details })
        {
            foreach (var (field, value) in part.Items)
            {
                fields[field] = value;
            }

            overBudget.AddRange(part.OverBudget);
        }

        return fields;
    }

    private static Reading ReadingOf(string? label, OblivionPspSpawnerLayout? layout)
    {
        var program = ProgramOf(label);
        var family = program switch
        {
            Program.January31 => "SPAWN_G36",
            Program.April27 => "SPAWN_G40",
            Program.November21 => "SPAWN_G23",
            _ => null
        };
        var matches = family is not null && layout is not null &&
                      string.Equals(layout.Family, family, StringComparison.Ordinal);
        return new Reading(program, matches, label);
    }

    private static Program ProgramOf(string? label)
    {
        return label switch
        {
            January31 => Program.January31,
            April27 => Program.April27,
            November21 => Program.November21,
            _ => Program.None
        };
    }

    private static OblivionPspCommandValue? CommandAt(OblivionPspPlacedActor actor, string section, int index)
    {
        return actor.Commands.FirstOrDefault(command =>
            command.Index == (uint)index && string.Equals(command.Section, section, StringComparison.Ordinal));
    }

    private static uint? WordAt(OblivionPspPlacedActor actor, string section, int index)
    {
        return CommandAt(actor, section, index) is
        {
            Kind: OblivionPspCommandKind.Word or OblivionPspCommandKind.Ambiguous, Word: { } word
        }
            ? word
            : null;
    }

    private static string? TextAt(OblivionPspPlacedActor actor, string section, int index)
    {
        return CommandAt(actor, section, index) is { Kind: OblivionPspCommandKind.Text, Text: { } text }
            ? text
            : null;
    }

    /// <summary>
    ///     A rule's full quote: its id, the parenthesis built from every row of <see cref="Marks" /> for that rule (the
    ///     whole-rule rows grouped by mark, then each part with its mark), and its text.
    /// </summary>
    /// <exception cref="InvalidOperationException">The table holds no row of the rule for the record's build.</exception>
    private static string RuleQuote(Rule rule, string? label)
    {
        var rows = Marks.Where(row => row.Rule == rule).ToArray();
        if (label is null || !rows.Any(row => row.Builds.Contains(label, StringComparer.Ordinal)))
        {
            throw new InvalidOperationException(
                "The mark table holds no row of " + RuleId(rule) + " for the build " + (label ?? "(none)") + ".");
        }

        var pieces = new List<string>();
        foreach (var mark in rows.Where(static row => row.Part is null).Select(static row => row.Mark).Distinct())
        {
            var builds = rows.Where(row => row.Part is null && string.Equals(row.Mark, mark, StringComparison.Ordinal))
                .SelectMany(static row => row.Builds).ToArray();
            pieces.Add(mark + " in the " + JoinBuilds(builds) + (builds.Length == 1 ? " program" : " programs"));
        }

        foreach (var row in rows.Where(static row => row.Part is not null))
        {
            pieces.Add(row.Part + ": " + row.Mark);
        }

        return RuleId(rule) + " (" + string.Join("; ", pieces) + "): " + RuleText(rule);
    }

    private static string JoinBuilds(string[] builds)
    {
        return builds.Length switch
        {
            1 => builds[0],
            2 => builds[0] + " and " + builds[1],
            _ => string.Join(", ", builds[..^1]) + " and " + builds[^1]
        };
    }

    /// <summary>The text of a rule after its parenthesis (docs/formats/reference/oblivion-psp.md, the rule table).</summary>
    private static string RuleText(Rule rule)
    {
        return rule switch
        {
            Rule.Q1a => "a spawner's character is made from its template: the template's own readers run as the character is made, then the spawner's whole block and the template's are read into it by the same readers, each finding its section by class name, so the spawner's commands become the character's. Where one reader writes a field from both blocks, the spawner's value is written last; that is not true across readers. Before the character is made, a test on the template's data can stop the creation; what it tests is not read. A template loaded ahead of its use is parsed without making a character.",
            Rule.Q1b => "the character's conversation name is CGenericSpawner 15 (2007-4-27: 7; 2006-11-21: 1) and the names it listens for are 17 to 24 (2007-4-27: 9 to 16); in 2006-11-21, CGenericSpawner 2 is a name it listens for.",
            Rule.Q3 => "CGenericSpawner 0 names the template, compared exactly (case-sensitive); each template is loaded once and shared by every spawner naming it while a zone that needs it is cached. How the pack member is opened by that name is not read.",
            Rule.Q3e => "an empty CGenericSpawner 0 keeps no name, and such a spawner loads no template. What happens if it is triggered anyway is not read.",
            Rule.Q4 => "a spawner listens for the messages named by its CBaseSpawner 0 to 3: 0 pauses it (when not paused), 1 resumes it (when paused), 2 triggers it, 3 resets its count and also cancels a running wait. On its trigger it waits CBaseSpawner 6 seconds (0 or less: no wait) and then creates; a trigger during that wait is ignored. A trigger while paused is kept as pending (a second one is ignored) and is acted on at resume only when CBaseSpawner 9 is not zero; otherwise it stays pending. CBaseSpawner 8 is a group number whose group, if one exists, may refuse. A zone sends ZoneActivate as it goes live, and every resident spawner hears it, whatever its zone.",
            Rule.Q4s => "CBaseSpawner 11 is the message the created character sends when it begins dying, and 12 the one it sends when it has died, together with the game's enemy-died statistics message.",
            Rule.Q5 => "each time it acts, a spawner whose count since its last reset is below CBaseSpawner 4 makes one character for each entity of its template, unless its group refuses (when paused it only marks the trigger pending). Every template a placed spawner names holds one entity. How many are made depends on play.",
            Rule.Q5d => "CGenericSpawner 1 is a name the created character listens for; on it the character asks for its state 5. What state 5 does is not read.",
            Rule.Q6 => "the pairs are an item name and a count; the template's CEnemyBehaviourLoot pairs, then the spawner's CLootableSpawner pairs, are looked up by name in the item table and put in the created character's own item list; a count of 0 counts as 1; a name that is <None> is skipped; if CLootableSpawner 12 is not zero, the spawner's pair k replaces the template's pair k instead of being added. Last, the list is cut to a maximum set by the character's loot kind. The character holds the items; how the player gets them (from the body, a dropped sack or a shop) is not read.",
            Rule.Q7 => "a listener slot's text is split at its first space and the character listens for the part before it; when that message arrives, the state number used is the sender's (the part after the sender's first space), and the slot's own number is not used.",
            Rule.Q8 => "the created character's name key is the template's CEnemyBehaviourLoot 1, replaced by the spawner's CLootableSpawner 1 when that text is not empty; with neither, psp_name_character. The game fetches that key in the player's HUD code and for the \"unconscious\" message and shows its string there. Whether the talk menu shows it is not read.",
            Rule.Q10 => "every CGenericSpawner command is the created character's data; 1 turns its movement off and 2 on (3 to 8: their effect is not read); 16 is a message on which it opens its conversation when its conversation's state allows; 25 is a text it keeps and 30 a sound effect name it keeps.",
            Rule.Q15 => "outside the placed spawners, the template loader is called for CPlayerBehaviour.Oblivion, CHellBike, CContainerBehaviour.ClothSack (five places), CContainerBehaviour.Goodies, Goodies2 and Goodies3 (one place, in turn) and CEnemyBehaviourLoot.PaperDoll (the paper doll menu).",
            Rule.Conversation12 => "a character listens to up to 8 names; on one, the number a sender's message carries becomes its conversation's current State.",
            _ => "a body is the base attach's clone of the entity's first CLUMP attachment."
        };
    }

    /// <summary>
    ///     The marks of the rules, one row per rule, builds and part (null for the whole rule): the programs read for
    ///     each and by how many readers (docs/formats/reference/oblivion-psp.md, the rule table). A sentence that cites a
    ///     rule for a build with no row here throws.
    /// </summary>
    private static readonly MarkRow[] Marks =
    [
        new(Rule.Q1a, [January31], null, BothReaders),
        new(Rule.Q1a, [April27, November21],
            "in the 2007-4-27 and 2006-11-21 programs, the same order of reads with the spawner's kept block", BothReaders),
        new(Rule.Q1a, [January31], "that a template loaded ahead of its use is parsed without making a character",
            OneReader),
        new(Rule.Q1a, [January31],
            "that a test on the template's data can stop the creation, and that the spawner's value is not written last across readers",
            OneReader),
        new(Rule.Q1b, [January31], null, BothReaders),
        new(Rule.Q1b, [November21], null, OneReader),
        new(Rule.Q1b, [April27], "in the 2007-4-27 program, 9 to 16 as the names it listens for", OneReader),
        new(Rule.Q1b, [April27], "in the 2007-4-27 program, 7 as its conversation name", OneReader),
        new(Rule.Q3, [January31], null, BothReaders),
        new(Rule.Q3, [April27], "in the 2007-4-27 program only that command 0 is kept as the name", OneReader),
        new(Rule.Q3e, [January31], null, BothReaders),
        new(Rule.Q4, [January31], null, BothReaders),
        new(Rule.Q4, [January31],
            "the conditions of 0 and 1, the second pending trigger ignored, a pending trigger kept when 9 is zero, and 3 cancelling a running wait",
            OneReader),
        new(Rule.Q4s, [January31], null, BothReaders),
        new(Rule.Q4s, [January31], "the moments it is sent", OneReader),
        new(Rule.Q5, [January31], null, BothReaders),
        new(Rule.Q5d, [April27], null, OneReader),
        new(Rule.Q6, [January31], null, BothReaders),
        new(Rule.Q6, [January31], "the cut to the loot kind's maximum and that the character holds the items",
            OneReader),
        new(Rule.Q7, [January31], null, BothReaders),
        new(Rule.Q8, [January31], null, BothReaders),
        new(Rule.Q8, [January31], "where the game fetches and shows it", OneReader),
        new(Rule.Q10, [January31], null, BothReaders),
        new(Rule.Q10, [April27],
            "in the 2007-4-27 program only that CGenericSpawner 1, 8, 9 to 16 and 34 are names the character listens for and 7 its conversation name, of which 8",
            BothReaders),
        new(Rule.Q10, [April27], "9 to 16, 34, 1 and 7", OneReader),
        new(Rule.Q15, [January31], null, BothReaders),
        new(Rule.Conversation12, [January31], null, BothReaders),
        new(Rule.Conversation12, [April27], null, OneReader),
        new(Rule.Model, [January31], null, BothReaders)
    ];

    private static string RuleId(Rule rule)
    {
        return rule switch
        {
            Rule.Conversation12 => "conversation rule 12",
            Rule.Model => "the model rule",
            _ => "rule " + rule.ToString()
        };
    }

    /// <summary>
    ///     The EditorID of each spawner: the short form, or the whole GUID when another spawner of the load or another
    ///     record of the source has the short form, ignoring case (the reason in <paramref name="notes" />).
    /// </summary>
    private static string[] ActorEditorIds(IReadOnlyList<OblivionPspPlacedActor> actors,
        IReadOnlySet<string> takenEditorIds, Dictionary<string, string>.ValueCollection templateEditorIds,
        out string?[] notes)
    {
        var culture = CultureInfo.InvariantCulture;
        var shortForms = new string[actors.Count];
        var counts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (var position = 0; position < shortForms.Length; position++)
        {
            var shortForm = ClassicRecordNaming.ToEditorId(actors[position].ZoneMember) + "_" +
                            actors[position].EntityGuid.ToString("N", culture)[..8];
            shortForms[position] = shortForm;
            counts[shortForm] = counts.GetValueOrDefault(shortForm) + 1;
        }

        var others = new HashSet<string>(takenEditorIds, StringComparer.OrdinalIgnoreCase);
        others.UnionWith(templateEditorIds);
        var editorIds = new string[actors.Count];
        notes = new string?[actors.Count];
        for (var position = 0; position < shortForms.Length; position++)
        {
            var shortForm = shortForms[position];
            var count = counts[shortForm];
            var whole = ClassicRecordNaming.ToEditorId(actors[position].ZoneMember) + "_" +
                        ClassicRecordNaming.ToEditorId(actors[position].EntityGuid.ToString("D", culture));
            if (count > 1)
            {
                editorIds[position] = whole;
                notes[position] = count == 2
                    ? "two spawners share the short form " + shortForm + "; the whole GUID is used"
                    : string.Create(culture, $"{count} spawners share the short form {shortForm}; the whole GUID is used");
            }
            else if (others.Contains(shortForm))
            {
                editorIds[position] = whole;
                notes[position] = "another record of this source has the EditorID " + shortForm +
                                  ", ignoring case; the whole GUID is used";
            }
            else
            {
                editorIds[position] = shortForm;
            }
        }

        return editorIds;
    }

    /// <summary>
    ///     The <c>Actors</c> field of each member the set names: the spawner records of a zone, what the reader did not
    ///     list (the set's notes), and the records of the member that hold a field over its budget.
    /// </summary>
    private static void AddActorsFields(OblivionPspActorSet set, string[] editorIds, Context context,
        OblivionPspMemberFields memberFields)
    {
        var culture = CultureInfo.InvariantCulture;
        var lines = new Dictionary<int, List<string>>();
        var byZone = new Dictionary<int, List<string>>();
        for (var position = 0; position < editorIds.Length; position++)
        {
            LinesOf(byZone, set.Actors[position].ZoneMemberIndex).Add(editorIds[position]);
        }

        foreach (var (member, records) in byZone)
        {
            LinesOf(lines, member).Add(ZoneSummary(records, context.Budget));
        }

        foreach (var note in set.Notes)
        {
            LinesOf(lines, note.MemberIndex).Add(note.EntityOrdinal is { } ordinal
                ? string.Create(culture, $"entity {ordinal}: {note.Reason}")
                : note.Reason);
        }

        foreach (var (member, overBudget) in context.OverBudget)
        {
            LinesOf(lines, member).AddRange(overBudget);
        }

        foreach (var (member, memberLines) in lines)
        {
            memberFields.Add(member, ActorsField, Bounded(ActorsField, [.. memberLines], context.Budget, out _));
        }
    }

    private static List<string> LinesOf(Dictionary<int, List<string>> lines, int member)
    {
        if (!lines.TryGetValue(member, out var list))
        {
            list = [];
            lines[member] = list;
        }

        return list;
    }

    /// <summary>A zone's spawner records, named while the text stays well inside the budget, then counted.</summary>
    private static string ZoneSummary(List<string> records, int budget)
    {
        var culture = CultureInfo.InvariantCulture;
        var type = OblivionPspRecordSource.ActorRecordType;
        if (records.Count == 1)
        {
            return string.Create(culture, $"1 placed spawner, {type} record: {records[0]}.");
        }

        var builder = new StringBuilder();
        builder.Append(culture, $"{records.Count} placed spawners, {type} records: ");
        var limit = Math.Max(0, budget / 2);
        for (var position = 0; position < records.Count; position++)
        {
            if (position > 0 && builder.Length + records[position].Length + 2 > limit)
            {
                builder.Append(culture, $", and {records.Count - position} more");
                break;
            }

            if (position > 0)
            {
                builder.Append(", ");
            }

            builder.Append(records[position]);
        }

        return builder.Append('.').ToString();
    }

    private static string Bounded(string field, string[] lines, int budget, out bool over)
    {
        var text = string.Join("\n", lines);
        over = text.Length > budget;
        return over
            ? string.Create(CultureInfo.InvariantCulture,
                $"{field}: {text.Length:N0} characters in {lines.Length:N0} entries, over this field's budget of {budget:N0}; not shown")
            : text;
    }

    private static KeyedString? Find(OblivionPspStringDatabase? strings, string keyText)
    {
        if (strings is null)
        {
            return null;
        }

        // A stored text is Latin-1: its bytes are the text's units, so a unit of 0x80 or above folds as stored.
        var key = OblivionPspKeyHash.KeyOf(strings.Rule, Encoding.Latin1.GetBytes(keyText));
        return strings.Find(key) is { } entry ? new KeyedString(key, entry) : null;
    }

    private static string? Summary(string text)
    {
        var summary = ClassicRecordNaming.Summarize(text);
        return summary.Length == 0 ? null : summary;
    }

    private static string Quote(string text)
    {
        return "\"" + OblivionPspStringDatabase.Escape(text) + "\"";
    }

    /// <summary>A string of the read database and the key it was found by.</summary>
    private readonly record struct KeyedString(uint Key, OblivionPspStringEntry Entry);

    /// <summary>One row of the mark table: a rule, the builds a row covers, the part (null for the whole rule), the mark.</summary>
    private sealed record MarkRow(Rule Rule, string[] Builds, string? Part, string Mark);

    /// <summary>
    ///     The name key a character gets, where it comes from, its string if the read database holds one, and the FULL
    ///     name it gives (null when the caller falls back further).
    /// </summary>
    private sealed record NameChoice(
        string Key,
        KeySource Source,
        KeyedString? Found,
        string? Text,
        string? FullName,
        bool HasDatabase);

    /// <summary>
    ///     Which program reading a record may use: the build's, and whether the record's layout is the one that reading's
    ///     command indices belong to.
    /// </summary>
    private readonly record struct Reading(Program Program, bool Matches, string? Label)
    {
        /// <summary>The words for a use that was not read: for this build, or for this layout of a read build.</summary>
        public string NotRead => Program != Program.None && !Matches
            ? "not read for this layout"
            : "not read for this build";
    }

    /// <summary>The rules a record's sentences cite, each written once in its <c>Rules</c> field.</summary>
    private sealed class RuleSet
    {
        private readonly SortedSet<Rule> _used = [];

        /// <summary>Records a rule as used and returns its id as a sentence cites it.</summary>
        public string Cite(Rule rule)
        {
            _used.Add(rule);
            return RuleId(rule);
        }

        /// <summary>The full quote of every rule used, in rule order.</summary>
        public string[] Lines(string? label)
        {
            return [.. _used.Select(rule => RuleQuote(rule, label))];
        }
    }

    /// <summary>Fields in their order; a multi-line field over the budget holds the budget sentence.</summary>
    private sealed class FieldList(int budget)
    {
        public List<KeyValuePair<string, object?>> Items { get; } = [];

        public List<string> OverBudget { get; } = [];

        public void Text(string field, string? value)
        {
            if (value is not null)
            {
                Items.Add(new KeyValuePair<string, object?>(field, value));
            }
        }

        public void Lines(string field, string[] lines)
        {
            if (lines.Length == 0)
            {
                return;
            }

            Items.Add(new KeyValuePair<string, object?>(field, Bounded(field, lines, budget, out var over)));
            if (over)
            {
                OverBudget.Add(field);
            }
        }
    }

    /// <summary>What every record of one build needs: the set, the strings, the build and the budget.</summary>
    private sealed class Context
    {
        private readonly Dictionary<string, OblivionPspActorTemplate> _templates = new(StringComparer.Ordinal);
        private readonly Dictionary<string, string> _templateEditorIds = new(StringComparer.Ordinal);

        public Context(OblivionPspActorSet set, OblivionPspStringDatabase? strings, string? buildLabel, int budget)
        {
            Set = set;
            Strings = strings;
            BuildLabel = buildLabel;
            Budget = budget;
            foreach (var template in set.Templates)
            {
                _templates.TryAdd(template.MemberName, template);
                _templateEditorIds.TryAdd(template.MemberName,
                    TemplateEditorIdPrefix + ClassicRecordNaming.ToEditorId(template.MemberName));
            }
        }

        public OblivionPspActorSet Set { get; }

        public OblivionPspStringDatabase? Strings { get; }

        public string? BuildLabel { get; }

        public int Budget { get; }

        public Dictionary<string, string>.ValueCollection TemplateEditorIds => _templateEditorIds.Values;

        /// <summary>Per member index, the sentences that name its records holding a field over the budget.</summary>
        public Dictionary<int, List<string>> OverBudget { get; } = new();

        public OblivionPspActorTemplate? TemplateOf(string member)
        {
            return _templates.GetValueOrDefault(member);
        }

        public string? TemplateEditorId(string member)
        {
            return _templateEditorIds.GetValueOrDefault(member);
        }

        public void NoteOverBudget(int memberIndex, string editorId, List<string> fields)
        {
            if (fields.Count == 0)
            {
                return;
            }

            var sentence = string.Create(CultureInfo.InvariantCulture,
                $"The record {editorId} holds fields over their budget of {Budget:N0} characters: {string.Join(", ", fields)}.");
            if (!OverBudget.TryGetValue(memberIndex, out var list))
            {
                list = [];
                OverBudget[memberIndex] = list;
            }

            list.Add(sentence);
        }
    }
}
