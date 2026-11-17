using System.Globalization;
using BethesdaMultitool.Core.Formats.Travels.OblivionPsp;

namespace BethesdaMultitool.Core.Worlds.OblivionPsp;

/// <summary>Which texture context a pack member's model reads in (<see cref="OblivionPspMemberTextureContext" />).</summary>
internal enum OblivionPspMemberFamily
{
    /// <summary>A member whose class registry declares a <c>CZone</c>: the zone path's chain.</summary>
    Zone,

    /// <summary>A member the recognized pack's boot loads as a persistent stream.</summary>
    PersistentStream,

    /// <summary>Every other member: class streams, registry-less entries, UI and boot streams.</summary>
    Other
}

/// <summary>The texture context of one model of a pack member (<see cref="OblivionPspMemberTextureContext.Build" />).</summary>
/// <param name="Family">The member's family.</param>
/// <param name="LoadIndex">The member's index in the boot's load order for a persistent stream; -1 otherwise.</param>
/// <param name="Chain">The chain the model's names bind through.</param>
/// <param name="Resolver">The resolver over that chain, in the member context.</param>
/// <param name="Note">The context in words, for the document's information row (at most 1,500 characters).</param>
internal sealed record OblivionPspMemberTextures(
    OblivionPspMemberFamily Family,
    int LoadIndex,
    OblivionPspTextureChain Chain,
    OblivionPspZoneTextures Resolver,
    string Note);

/// <summary>
///     The texture context of a model read alone from a GR.ARC member, outside a zone's placed and sky atomics: the
///     game's own rule for a persistent stream (read in three builds' programs, Inferred in the others), a stated
///     approximation for every other member (see the remarks).
/// </summary>
/// <remarks>
///     <para>
///         <b>Known</b> (docs/formats/reference/oblivion-psp.md, TEXTURE BINDING): a material binds once, at its stream
///         read, through every live dictionary newest first; the boot loads each persistent stream once, in load order;
///         class and UI streams load after the boot streams. <b>Built here</b>, by family: a zone member takes the zone
///         path's chain (its own dictionaries, every persistent stream, its loose <c>NAME.txd</c> as G); a persistent
///         stream takes its own dictionaries stored BEFORE the model (resource ordinal smaller than the model's) and then
///         only the persistent streams loaded before it (<see cref="OblivionPspPersistentDictionaries.From" /> over the
///         load order filtered to the smaller stream ordinals), so no stream the game has not loaded yet is searched;
///         every other member takes its own dictionaries and every persistent stream (all are loaded at boot, before it).
///         A pack outside the persistent stream table keeps the own dictionaries (and a zone's loose one) only.
///     </para>
///     <para>
///         <b>Read</b> for a persistent stream in the programs of 2006-11-21, 2007-1-31 and 2007-4-27 (the program
///         reading of the boot images, two readers; docs/formats/reference/oblivion-psp.md, member models): the boot reads
///         its persistent streams one after another, synchronously, each stream's chunks in stored order, and a clump's
///         materials bind when its chunk is read, so a dictionary stored after the model and a later stream cannot bind
///         it: the walk is the stream's own dictionaries stored before the model, then the streams loaded before it,
///         newest first (G, created before them, holds nothing in the five builds that ship no .txd file and is not
///         searched here). Near miss, scored on the 2007-1-31 pack: walking them oldest first would change
///         <c>boots</c> (to Body2's <c>Boots</c>) and neither <c>plece</c> nor <c>sukna</c>. The stream read of the
///         2006-6-9, 2007-1-11 and 2007-2-1 programs was not read: there the rule is Inferred, and the note says so
///         (it tells the builds apart by <see cref="OblivionPspPersistentStreamList.Build" />, for its wording only).
///         <b>Inferred</b> for every other member: class streams are loaded by game code at run time (read in
///         2007-1-31, the inventory paper doll's among them), and one loaded during a zone may also see that zone's
///         dictionaries and other live class streams before the persistent ones, which BMT does not search. A zone
///         member's context stays the stated approximation it was.
///     </para>
///     <para>
///         Every family resolves in the member context (<see cref="OblivionPspTextureContext.Member" />): a name that binds
///         nowhere is a warning with the name, never "unbound", because the measurement that admits Unbound covers only a
///         zone's placed and sky atomics. Measured over the six retail builds (the Oblivion PSP member census, M2 and
///         M12): the persistent rule leaves no name without a binding that a chain over every persistent stream binds, and it takes
///         another dictionary than such a chain for 55 names in 2006-11-21 and 74 in each 2007-1 and 2007-2 build; for 2
///         of the 55 and 27 of the 74 the two rasters decode to different pictures (measured by the same census).
///     </para>
/// </remarks>
internal static class OblivionPspMemberTextureContext
{
    /// <summary>The note's bound in characters (below the export's 2,048-character diagnostic limit).</summary>
    public const int MaximumNoteCharacters = 1500;

    /// <summary>How many searched dictionaries the note lists before "and N more".</summary>
    public const int MaximumNoteDictionaries = 12;

    /// <summary>The characters the note keeps free for its ", and N more" tail.</summary>
    private const int MoreReserve = 32;

    private const string NotModeled =
        "Not modeled: which other streams are live when the game reads this stream, and class or UI streams.";

    private const string Placement =
        "Placed at the identity with the clump's root frame matrix discarded, as the game's attaches that place or " +
        "hold a model do; in play a held model's root frame then follows its holder's bone and the character's frame " +
        "each update, which this view does not apply (both read in the 2007-1-31 program). Rows that say 'placed' " +
        "count this model's atomics as the zone path counts a placement's; nobody placed this model.";

    /// <summary>The builds whose program's persistent stream read is read (for the note's wording only).</summary>
    private static readonly string[] StreamReadBuilds = ["2006-11-21", "2007-1-31", "2007-4-27"];

    /// <summary>Builds the texture context of one model of a member (see the type remarks).</summary>
    /// <param name="install">The install.</param>
    /// <param name="entry">The member's pack entry.</param>
    /// <param name="entryBytes">The member's bytes, which <paramref name="catalog" /> was read from.</param>
    /// <param name="catalog">The member's catalog.</param>
    /// <param name="model">One of <paramref name="catalog" />'s models.</param>
    /// <param name="persistent">
    ///     The pack's persistent dictionaries, read whole (<see cref="OblivionPspPersistentDictionaries.Read" />), or
    ///     <see cref="OblivionPspPersistentDictionaries.None" /> for a pack outside the table.
    /// </param>
    /// <param name="elsewhere">
    ///     For a missing name, the other entries that hold it, in the order to report them; null when other entries are
    ///     not searched (the texts then say so).
    /// </param>
    /// <returns>The context.</returns>
    public static OblivionPspMemberTextures Build(OblivionPspWorldInstall install, OblivionPspArchiveEntry entry,
        byte[] entryBytes, OblivionPspMemberCatalog catalog, OblivionPspMemberResource model,
        OblivionPspPersistentDictionaries persistent, Func<string, IReadOnlyList<string>>? elsewhere)
    {
        ArgumentNullException.ThrowIfNull(install);
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(entryBytes);
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(persistent);
        var loadIndex = catalog.DeclaresZone ? -1 : LoadIndexOf(persistent.List, entry.Name);
        OblivionPspMemberFamily family;
        if (catalog.DeclaresZone)
        {
            family = OblivionPspMemberFamily.Zone;
        }
        else if (loadIndex >= 0)
        {
            family = OblivionPspMemberFamily.PersistentStream;
        }
        else
        {
            family = OblivionPspMemberFamily.Other;
        }

        var own = new List<OblivionPspLiveDictionary>(catalog.TextureDictionaries.Count);
        for (var index = 0; index < catalog.TextureDictionaries.Count; index++)
        {
            var resource = catalog.TextureDictionaries[index];
            if (family == OblivionPspMemberFamily.PersistentStream && resource.Ordinal >= model.Ordinal)
            {
                // Stored after the model: not yet created when the model's stream read binds it (the stream's chunks
                // are read in stored order; read in three builds' programs).
                continue;
            }

            var dictionary = OblivionPspWorldTextures.ReadDictionary(install, entry, entryBytes, resource.Wrapper,
                out var error);
            own.Add(OblivionPspLiveDictionary.Own(entry.Name, index, resource.Wrapper, dictionary, error));
        }

        var tail = persistent;
        if (family == OblivionPspMemberFamily.PersistentStream && persistent.List is { } list)
        {
            tail = OblivionPspPersistentDictionaries.From(list,
                persistent.LoadOrder.Where(live => live.StreamOrdinal < loadIndex).ToArray(), []);
        }

        var loose = family == OblivionPspMemberFamily.Zone ? Loose(install, entry) : null;
        var chain = OblivionPspTextureChain.For(entry.Name, own, tail, loose);
        var liveSetRead = family == OblivionPspMemberFamily.PersistentStream && persistent.List is { } row &&
                          StreamReadIsRead(row.Build);
        var resolver = new OblivionPspZoneTextures(chain, elsewhere, OblivionPspTextureContext.Member)
        {
            MemberLiveSetRead = liveSetRead
        };
        return new OblivionPspMemberTextures(family, loadIndex, chain, resolver,
            Note(model, entry, family, loadIndex, persistent, chain.Summary));
    }

    /// <summary>The member's index in the row's load order (ignoring case, as the pack's find does), or -1.</summary>
    private static int LoadIndexOf(OblivionPspPersistentStreamList? list, string entryName)
    {
        if (list is null)
        {
            return -1;
        }

        for (var index = 0; index < list.LoadOrder.Count; index++)
        {
            if (string.Equals(list.LoadOrder[index], entryName, StringComparison.OrdinalIgnoreCase))
            {
                return index;
            }
        }

        return -1;
    }

    /// <summary>A zone member's loose <c>NAME.txd</c> as G, read as the zone path reads it; null when the pack has none.</summary>
    private static OblivionPspLiveDictionary? Loose(OblivionPspWorldInstall install, OblivionPspArchiveEntry entry)
    {
        if (install.LooseDictionary(entry.Name) is not { } looseEntry)
        {
            return null;
        }

        if (looseEntry.Size > OblivionPspWorldZone.MaximumDictionaryBytes)
        {
            return OblivionPspLiveDictionary.Loose(looseEntry.Name, null, string.Create(CultureInfo.InvariantCulture,
                $"it is {looseEntry.Size} bytes, more than the {OblivionPspWorldZone.MaximumDictionaryBytes}-byte bound"));
        }

        var bytes = install.Read(looseEntry);
        var dictionary = OblivionPspWorldTextures.ReadLooseDictionary(install, looseEntry, bytes, out var error);
        return OblivionPspLiveDictionary.Loose(looseEntry.Name, dictionary, error);
    }

    /// <summary>
    ///     The context in words, from the chain's summary (never <see cref="OblivionPspTextureChain.Describe" />, which
    ///     speaks of zones): at most <see cref="MaximumNoteDictionaries" /> dictionaries listed, the whole at most
    ///     <see cref="MaximumNoteCharacters" /> characters.
    /// </summary>
    private static string Note(OblivionPspMemberResource model, OblivionPspArchiveEntry entry,
        OblivionPspMemberFamily family, int loadIndex, OblivionPspPersistentDictionaries persistent,
        OblivionPspTextureChainSummary summary)
    {
        var culture = CultureInfo.InvariantCulture;
        var label = Label(family, persistent);
        var head = string.Create(culture,
            $"Texture context ({label}): model {model.Address} of the member {entry.Name}, family {family}. ") +
            "Searched, newest first: ";
        var tail = ". " + FamilyText(family, loadIndex, persistent) + " " + Placement;
        var budget = MaximumNoteCharacters - head.Length - tail.Length - MoreReserve;
        var listed = new List<string>(MaximumNoteDictionaries);
        var used = 0;
        foreach (var searched in summary.Searched)
        {
            if (listed.Count == MaximumNoteDictionaries)
            {
                break;
            }

            var item = searched.Problem is null
                ? string.Create(culture, $"{searched.EntryName} ({searched.Rasters} raster(s))")
                : searched.EntryName + " (does not read)";
            var cost = item.Length + (listed.Count == 0 ? 0 : 2);
            if (used + cost > budget)
            {
                break;
            }

            listed.Add(item);
            used += cost;
        }

        var more = summary.Searched.Count - listed.Count;
        string list;
        if (summary.Searched.Count == 0)
        {
            list = "nothing";
        }
        else if (listed.Count == 0)
        {
            list = string.Create(culture, $"{more} dictionaries");
        }
        else if (more > 0)
        {
            list = string.Join(", ", listed) + string.Create(culture, $", and {more} more");
        }
        else
        {
            list = string.Join(", ", listed);
        }

        var note = head + list + tail;
        return note.Length <= MaximumNoteCharacters
            ? note
            : string.Concat(note.AsSpan(0, MaximumNoteCharacters - 3), "...");
    }

    /// <summary>
    ///     The label of the note's head: Read for a persistent stream of a build whose program's stream read is read,
    ///     Inferred for another persistent stream and for every other member of a recognized pack, Assumed for a zone
    ///     member and for a pack outside the table.
    /// </summary>
    private static string Label(OblivionPspMemberFamily family, OblivionPspPersistentDictionaries persistent)
    {
        if (persistent.List is not { } list || family == OblivionPspMemberFamily.Zone)
        {
            return "Assumed";
        }

        return family == OblivionPspMemberFamily.PersistentStream && StreamReadIsRead(list.Build)
            ? "Read"
            : "Inferred";
    }

    /// <summary>Whether the persistent stream read of <paramref name="build" />'s program is read.</summary>
    private static bool StreamReadIsRead(string build)
    {
        return Array.IndexOf(StreamReadBuilds, build) >= 0;
    }

    /// <summary>
    ///     The family's sentences of the note: what is searched, then what it rests on (read in a build whose program's
    ///     stream read is read, else Inferred, or not modeled).
    /// </summary>
    private static string FamilyText(OblivionPspMemberFamily family, int loadIndex,
        OblivionPspPersistentDictionaries persistent)
    {
        if (persistent.List is not { } list)
        {
            var own = family == OblivionPspMemberFamily.Zone
                ? "The pack is not in the persistent stream table: the zone's own dictionaries and its loose NAME.txd " +
                  "as G only."
                : "The pack is not in the persistent stream table: only the member's own dictionaries.";
            return own + " " + NotModeled;
        }

        return family switch
        {
            OblivionPspMemberFamily.Zone =>
                "The zone's own dictionaries, the persistent streams and its loose NAME.txd as G, the zone path's chain; " +
                "a name it misses is a warning, not 'unbound', because no measurement covers a model read alone. " +
                NotModeled,
            OblivionPspMemberFamily.PersistentStream =>
                "The stream's own dictionaries stored before this model, then the persistent streams loaded before " +
                string.Create(CultureInfo.InvariantCulture, $"it (load index {loadIndex} of {list.LoadOrder.Count}): ") +
                "a material binds once, at its stream read, through the dictionaries live then. " +
                StreamReadText(list.Build),
            _ => "The member's own dictionaries, then every persistent stream (all are loaded at boot, before this " +
                 "stream). Class streams are loaded by game code at run time (read in the 2007-1-31 program, where the " +
                 "inventory paper doll's CEnemyBehaviourLoot.PaperDoll is one such load); one loaded during a zone may " +
                 "also see that zone's dictionaries and other class streams still live, before the persistent ones " +
                 "(Inferred), and BMT searches neither, nor UI streams."
        };
    }

    /// <summary>What a persistent stream's rule rests on in <paramref name="build" />.</summary>
    private static string StreamReadText(string build)
    {
        return StreamReadIsRead(build)
            ? "Read in the " + build + " program: the boot reads its persistent streams one after another, each " +
              "stream's chunks in stored order, and binds a model's materials while it reads that model."
            : "Inferred for this build: the same rule is read in the 2006-11-21, 2007-1-31 and 2007-4-27 programs, " +
              "not in this one.";
    }
}
