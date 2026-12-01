using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Tactics;
using BethesdaMultitool.Core.Vfs;

namespace BethesdaMultitool.Core.Formats.Classic;

/// <summary>
///     The template records of a Fallout Tactics install (TAC-RECORDS-2): one per <c>.ent</c> and <c>.chr</c> file the
///     mount resolves, the copy the game loads (a loose file over an archived one), read whole by
///     <see cref="TacticsPropertyBag" />. A <c>&lt;character&gt;</c> file is a <c>TCHR</c>, an entity of class
///     <c>Actor</c> a <c>TACR</c> (the entity templates an actor list needs) and every other entity a <c>TENT</c>; the
///     class is the bag's own type name, which the game itself checks ("entity '%s' should be type %s, exiting
///     override", <c>FUN_005e5bf0</c>). Measured on the Steam install: 1,537 files (1,498 <c>.ent</c>, 39 <c>.chr</c>),
///     all read; 531 <c>TACR</c>, 39 <c>TCHR</c>, 967 <c>TENT</c>; 107 loose copies of the 1.27 patch override an
///     archived one.
///     <para>
///         ⚠ No signature here is a plugin game's: <c>TACT</c>, the obvious name for an actor template, is the
///         Talking Activator of Fallout 3, New Vegas, Skyrim, Fallout 4, Fallout 76 and Starfield, and tables keyed by
///         the signature alone (the record tree's Talking Activators, RecordKindNames, ObjectBoundsIndex) would read a
///         Tactics actor template as one.
///     </para>
///     <para>
///         Fields: <c>Path</c> (the mounted path), <c>Class</c>, <c>Layer</c> (the file name of the layer the copy is
///         read from: an archive, or the loose root <c>core</c>), <c>Overrides</c> (the layers whose copies it hides),
///         <c>CharacterFlag</c> (a <c>.chr</c>'s flag byte), then the bag's properties
///         (<see cref="TacticsPropertyFields" />), and last <c>IdCollidesWith</c> when its path stepped past another's
///         index (<see cref="TacticsRecordIds" />). The editor ID is the file's stem, which is not unique: on Steam 172
///         of the 1,537 records share one of 78 editor IDs ignoring case (<c>fire_steady_orange</c> five times,
///         <c>cave</c> four), so a lookup by editor ID takes the first and the FormID names one; the full name is the
///         <c>Display Name</c> property as stored, which is the key of the game's text table (<c>name_doctorsBag</c> in
///         <c>locale\game\items.txt</c>), not yet looked up.
///     </para>
/// </summary>
internal static class TacticsTemplateRecords
{
    /// <summary>
    ///     Record type of a template whose class is <c>Actor</c> (never <c>TACT</c>: see the type remarks).
    /// </summary>
    public const string ActorRecordType = "TACR";

    /// <summary>Record type of a <c>&lt;character&gt;</c> file.</summary>
    public const string CharacterRecordType = "TCHR";

    /// <summary>Record type of every other entity template.</summary>
    public const string EntityRecordType = "TENT";

    /// <summary>The class of the templates that are <see cref="ActorRecordType" />.</summary>
    public const string ActorClass = "Actor";

    /// <summary>The property that names a template's own file, and an embedded or placed entity's template.</summary>
    public const string TemplatePathProperty = "EntPath";

    /// <summary>The property whose text is the template's name key.</summary>
    public const string DisplayNameProperty = "Display Name";

    /// <summary>Whether a mounted path names a template file (<c>.ent</c> or <c>.chr</c>).</summary>
    /// <param name="path">The path.</param>
    /// <returns>True for a template.</returns>
    public static bool IsTemplatePath(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        return path.EndsWith(".ent", StringComparison.OrdinalIgnoreCase) ||
               path.EndsWith(".chr", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>The record type of a bag (see the type remarks).</summary>
    /// <param name="bag">The bag.</param>
    /// <returns>The signature.</returns>
    public static string RecordTypeOf(TacticsPropertyBag bag)
    {
        ArgumentNullException.ThrowIfNull(bag);
        if (bag.IsCharacter)
        {
            return CharacterRecordType;
        }

        return string.Equals(bag.Kind, ActorClass, StringComparison.Ordinal) ? ActorRecordType : EntityRecordType;
    }

    /// <summary>
    ///     The layers of <paramref name="files" /> holding <paramref name="entry" />, by their labels' file names, the
    ///     winning layer first; for a mount of one layer, the entry's own source.
    /// </summary>
    /// <param name="files">The mount.</param>
    /// <param name="entry">The winning entry.</param>
    /// <returns>The layer names.</returns>
    public static IReadOnlyList<string> LayersOf(IGameFileSystem files, GameFileEntry entry)
    {
        ArgumentNullException.ThrowIfNull(files);
        ArgumentNullException.ThrowIfNull(entry);
        if (files is not LayeredGameFileSystem layered)
        {
            return [LayerName(entry.Source)];
        }

        var names = new List<string>();
        foreach (var layer in layered.Layers)
        {
            if (layer.Exists(entry.Path))
            {
                names.Add(LayerName(layer.Label));
            }
        }

        return names.Count > 0 ? names : [LayerName(entry.Source)];
    }

    /// <summary>
    ///     The record of one template without its FormID (<see cref="TacticsRecordIds.Stamp" /> gives it one): every
    ///     value a copy, nothing pointing into the file's bytes.
    /// </summary>
    /// <param name="path">The mounted path.</param>
    /// <param name="bag">The bag.</param>
    /// <param name="layers">The layers holding the path, the winning one first (<see cref="LayersOf" />).</param>
    /// <returns>The draft.</returns>
    public static GenericEsmRecord Draft(string path, TacticsPropertyBag bag, IReadOnlyList<string> layers)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(bag);
        ArgumentNullException.ThrowIfNull(layers);
        var normalized = VfsPath.Normalize(path);
        var fields = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["Path"] = normalized,
            ["Class"] = bag.Kind
        };
        if (layers.Count > 0)
        {
            fields["Layer"] = layers[0];
        }

        if (layers.Count > 1)
        {
            fields["Overrides"] = string.Join(", ", layers.Skip(1));
        }

        if (bag.CharacterFlag is { } flag)
        {
            fields["CharacterFlag"] = flag;
        }

        TacticsPropertyFields.Append(fields, bag.Properties);
        var displayName = bag.Find(DisplayNameProperty) is { } name &&
                          TacticsPropertyValues.TryText(name.Value.Span, out var text) && text.Length > 0
            ? text
            : null;
        return new GenericEsmRecord
        {
            RecordType = RecordTypeOf(bag),
            EditorId = ClassicRecordNaming.ToEditorId(Path.GetFileNameWithoutExtension(normalized)),
            FullName = displayName is null ? null : ClassicRecordNaming.Summarize(displayName),
            Fields = fields
        };
    }

    private static string LayerName(string label)
    {
        var name = Path.GetFileName(label.TrimEnd('\\', '/'));
        return name.Length > 0 ? name : label;
    }
}
