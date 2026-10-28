using System.Globalization;
using BethesdaMultitool.Core.Formats.RenderWare;
using BethesdaMultitool.Core.Formats.Travels.OblivionPsp;

namespace BethesdaMultitool.Core.Worlds.OblivionPsp;

/// <summary>Which stream a texture dictionary of a zone's chain belongs to.</summary>
internal enum OblivionPspDictionaryRole
{
    /// <summary>One of the zone entry's own <c>rwID_TEXDICTIONARY</c> resources.</summary>
    Zone,

    /// <summary>One of a persistent stream's, loaded once at boot and never released.</summary>
    Persistent,

    /// <summary>
    ///     The loose <c>NAME.txd</c> entry: G's content on a fresh entry. ZoneTXD (2006-6-9 0x9B234) loads '%s.txd' when no
    ///     zone is current or the purge flag is set and moves its textures into G, the oldest dictionary, the file's first
    ///     stored raster first (0xC9A80). The member keeps its name, which the native rows write.
    /// </summary>
    Loose
}

/// <summary>
///     One texture dictionary of a zone's chain, or the place of one that does not read: its stream is missing from the
///     pack, its entry does not read, or the dictionary itself does not.
/// </summary>
/// <param name="Role">Its stream's role.</param>
/// <param name="EntryName">The pack entry that holds it; a persistent stream is named by its entry.</param>
/// <param name="StreamOrdinal">
///     A persistent stream's index in the boot's load order; -1 for the zone and the loose entry.
/// </param>
/// <param name="DictionaryOrdinal">
///     Its index among the entry's <c>rwID_TEXDICTIONARY</c> resources in stored order: 0 for a loose entry, -1 for a stream
///     that does not read at all.
/// </param>
/// <param name="ResourceGuid">
///     Its resource wrapper's GUID, the key the game's LoadAsset reuses a loaded resource by; empty for a loose entry and
///     for a stream that does not read.
/// </param>
/// <param name="Dictionary">The dictionary, or null when it does not read.</param>
/// <param name="Problem">Why it does not read, naming it; null when it reads.</param>
internal sealed record OblivionPspLiveDictionary(
    OblivionPspDictionaryRole Role,
    string EntryName,
    int StreamOrdinal,
    int DictionaryOrdinal,
    Guid ResourceGuid,
    RwPspTextureDictionary? Dictionary,
    string? Problem)
{
    /// <summary>The rasters it holds; 0 when it does not read.</summary>
    public int RasterCount => Dictionary?.Rasters.Count ?? 0;

    /// <summary>A short name for texts: the zone's own dictionary, the persistent stream, or the loose entry.</summary>
    public string Label => Role switch
    {
        OblivionPspDictionaryRole.Zone => string.Create(CultureInfo.InvariantCulture,
            $"{EntryName}'s own dictionary {DictionaryOrdinal}"),
        OblivionPspDictionaryRole.Persistent => DictionaryOrdinal > 0
            ? string.Create(CultureInfo.InvariantCulture,
                $"the persistent stream {EntryName} (dictionary {DictionaryOrdinal})")
            : "the persistent stream " + EntryName,
        _ => "the loose " + EntryName
    };

    /// <summary>A zone entry's own dictionary as read, or its place when it does not read.</summary>
    /// <param name="entryName">The zone entry's name.</param>
    /// <param name="ordinal">The dictionary's index among the entry's <c>rwID_TEXDICTIONARY</c> resources.</param>
    /// <param name="resource">Its resource wrapper.</param>
    /// <param name="dictionary">The dictionary, or null when it does not read.</param>
    /// <param name="error">Why it does not read, or null.</param>
    /// <returns>The live dictionary.</returns>
    public static OblivionPspLiveDictionary Own(string entryName, int ordinal, OblivionPspResourceWrapper resource,
        RwPspTextureDictionary? dictionary, string? error)
    {
        ArgumentNullException.ThrowIfNull(entryName);
        ArgumentNullException.ThrowIfNull(resource);
        var problem = dictionary is null
            ? string.Create(CultureInfo.InvariantCulture, $"{entryName}'s own dictionary {ordinal} does not read: ") +
              (error ?? "no reason given")
            : null;
        return new OblivionPspLiveDictionary(OblivionPspDictionaryRole.Zone, entryName, -1, ordinal, resource.Guid,
            dictionary, problem);
    }

    /// <summary>
    ///     A loose dictionary entry (<c>NAME.txd</c>) as read, or its place when it does not read: the ZoneTXD file of a
    ///     fresh entry, searched as G (<see cref="OblivionPspDictionaryRole.Loose" />).
    /// </summary>
    /// <param name="entryName">The loose entry's name.</param>
    /// <param name="dictionary">The dictionary, or null when it does not read.</param>
    /// <param name="error">Why it does not read, or null.</param>
    /// <returns>The live dictionary.</returns>
    public static OblivionPspLiveDictionary Loose(string entryName, RwPspTextureDictionary? dictionary, string? error)
    {
        ArgumentNullException.ThrowIfNull(entryName);
        var problem = dictionary is null
            ? "the loose " + entryName + " does not read: " + (error ?? "no reason given")
            : null;
        return new OblivionPspLiveDictionary(OblivionPspDictionaryRole.Loose, entryName, -1, 0, Guid.Empty, dictionary,
            problem);
    }
}

/// <summary>One raster a name matches in a chain's walk.</summary>
/// <param name="Dictionary">The dictionary holding it.</param>
/// <param name="Raster">The raster.</param>
/// <param name="UnreadBefore">
///     The first part of the walk before it that does not read (a dictionary, a raster whose name does not read, or an own
///     dictionary whose resource the game would not create), where the game may match the name first; null when the walk
///     before it reads whole.
/// </param>
internal sealed record OblivionPspTextureCandidate(
    OblivionPspLiveDictionary Dictionary,
    RwPspTextureDictionaryRaster Raster,
    string? UnreadBefore);

/// <summary>One dictionary a zone's chain searches, as the catalog keeps it: its raster count, not its rasters.</summary>
/// <param name="Role">Its stream's role.</param>
/// <param name="EntryName">The pack entry that holds it.</param>
/// <param name="StreamOrdinal">
///     A persistent stream's index in the boot's load order; -1 for the zone and the loose entry.
/// </param>
/// <param name="DictionaryOrdinal">Its index among its entry's dictionaries; -1 for a stream that does not read.</param>
/// <param name="Rasters">The rasters it holds.</param>
/// <param name="Problem">Why it does not read, or null.</param>
internal sealed record OblivionPspSearchedDictionary(
    OblivionPspDictionaryRole Role,
    string EntryName,
    int StreamOrdinal,
    int DictionaryOrdinal,
    int Rasters,
    string? Problem);

/// <summary>
///     A zone's texture chain without its rasters: what the catalog keeps per zone (<see cref="OblivionPspWorldZone" />),
///     the catalog detail and the Inspection panel read.
/// </summary>
/// <param name="IsRead">Whether the pack's persistent stream list is read (the pack is recognized).</param>
/// <param name="IsComplete">
///     Whether the chain is read and every searched dictionary and raster name in it reads, so a name it misses is the
///     game's miss.
/// </param>
/// <param name="Build">The recognized build, or null.</param>
/// <param name="Searched">The dictionaries searched, newest first.</param>
/// <param name="Reason">Why the chain is not read, or not complete; null when it is complete.</param>
internal sealed record OblivionPspTextureChainSummary(
    bool IsRead,
    bool IsComplete,
    string? Build,
    IReadOnlyList<OblivionPspSearchedDictionary> Searched,
    string? Reason)
{
    /// <summary>The summary of a zone whose world is not read: nothing is searched.</summary>
    public static OblivionPspTextureChainSummary NotRead { get; } =
        new(false, false, null, [], "the zone's world is not read, so none of its textures is bound");

    /// <summary>The persistent streams searched, newest first.</summary>
    public IReadOnlyList<string> PersistentStreams => Searched
        .Where(static item => item.Role == OblivionPspDictionaryRole.Persistent)
        .Select(static item => item.EntryName)
        .Distinct(StringComparer.Ordinal)
        .ToArray();

    /// <summary>The chain in words: the rule, the dictionaries in walk order, and what is not searched.</summary>
    /// <returns>The text.</returns>
    public string Describe()
    {
        var searched = SearchedText();
        if (!IsRead)
        {
            return "the zone's own dictionaries, then the loose NAME.txd, names ASCII a..z folded, the last stored raster " +
                   "first (in the loose NAME.txd the first stored, as G holds it): " + searched + " (Assumed: " + Reason +
                   ")";
        }

        var loose = Searched.FirstOrDefault(static item => item.Role == OblivionPspDictionaryRole.Loose);
        var text = "RenderWare's default find as the " + Build + " boot executable runs it (read): every live " +
                   "dictionary newest first, names ASCII a..z folded, the last stored raster first" +
                   (loose is null ? string.Empty : " (in G, the game's ZoneTXD dictionary, the first stored)") + ": " +
                   searched + "; every other zone is released and purged before this zone's stream loads; " +
                   GText(loose) + "; class and UI streams that may also be live are not searched (which are live is " +
                   "not read)";
        return IsComplete ? text : text + "; incomplete (" + Reason + "), so a name it misses is reported unresolved";
    }

    /// <summary>What the walk's G holds: the loose NAME.txd as on a fresh entry, or nothing.</summary>
    private static string GText(OblivionPspSearchedDictionary? loose)
    {
        return loose is null
            ? "G, the game's ZoneTXD dictionary, holds nothing (the pack holds no NAME.txd for this zone)"
            : "G is searched as on a fresh entry, holding only " + loose.EntryName + " (entered from another zone, the " +
              "game also holds there the '<old>-" + loose.EntryName + "' file ZoneTXD loads when the pack holds it and " +
              "the ZoneTXD textures the previous zone left, which only the PostPurge after this zone's load prunes; not " +
              "modeled)";
    }

    private string SearchedText()
    {
        if (Searched.Count == 0)
        {
            return "nothing";
        }

        var parts = new List<string>(Searched.Count);
        foreach (var item in Searched)
        {
            parts.Add(item.Problem is null
                ? string.Create(CultureInfo.InvariantCulture, $"{item.EntryName} ({item.Rasters} raster(s))")
                : item.EntryName + " (does not read)");
        }

        return string.Join(", ", parts);
    }
}

/// <summary>
///     The dictionaries of a pack's persistent streams in load order, read once when the catalog is built and kept for the
///     source's life (dictionary roots of 595,912 bytes in 2006-6-9, 1,944,080 in 2006-11-21, 3,153,136 in 2007-1-11,
///     3,157,200 in 2007-1-31 and in 2007-2-1, and 3,034,824 in 2007-4-27), or why there are none.
/// </summary>
/// <remarks>
///     A pack the table recognizes (<see cref="OblivionPspPersistentStreamTable.Match" />) has each listed stream found by
///     name (<see cref="OblivionPspArchive.Find" />: ignoring case, as the loose dictionary is; the game's name lookup case
///     is not read, and retail names match exactly), read whole (<see cref="OblivionPspEntryContent" />), and every
///     <c>rwID_TEXDICTIONARY</c> resource in it read in stored order (<see cref="OblivionPspWorldTextures.ReadDictionary" />),
///     one entry's bytes held at a time. A stream missing from the pack, an entry or a dictionary that does not read, and a
///     raster whose name does not read are problems: each leaves a place in the walk (an
///     <see cref="OblivionPspLiveDictionary" /> without a dictionary, or a raster no name reaches) and makes the chain
///     incomplete. Retail: none in any of the six builds.
/// </remarks>
internal sealed class OblivionPspPersistentDictionaries
{
    private OblivionPspPersistentDictionaries(OblivionPspPersistentStreamList? list, string? notReadReason,
        string? packDirectorySha256, IReadOnlyList<OblivionPspLiveDictionary> loadOrder, IReadOnlyList<string> problems)
    {
        List = list;
        NotReadReason = notReadReason;
        PackDirectorySha256 = packDirectorySha256;
        LoadOrder = loadOrder;
        Problems = problems;
    }

    /// <summary>The pack's row of the table, or null when the pack is not recognized.</summary>
    public OblivionPspPersistentStreamList? List { get; }

    /// <summary>Why the pack's persistent streams are not read, or null when they are.</summary>
    public string? NotReadReason { get; }

    /// <summary>The pack's directory SHA-256, when known.</summary>
    public string? PackDirectorySha256 { get; }

    /// <summary>
    ///     The streams' dictionaries in load order (each stream's in stored order), the places of unread ones included.
    /// </summary>
    public IReadOnlyList<OblivionPspLiveDictionary> LoadOrder { get; }

    /// <summary>What does not read (see the type remarks); empty when every stream and dictionary reads.</summary>
    public IReadOnlyList<string> Problems { get; }

    /// <summary>
    ///     Same-read receipts in authored startup order, including missing and malformed streams. Null means a caller
    ///     assembled dictionaries without their original bytes, so a persistent thumbnail identity cannot be issued.
    /// </summary>
    public IReadOnlyList<OblivionPspWorldContentReceipt>? ContentReceipts { get; private set; }

    /// <summary>Whether the pack is recognized, so its persistent streams are searched.</summary>
    public bool IsRead => List is not null;

    /// <summary>Whether the pack is recognized and every stream, dictionary and raster name in it reads.</summary>
    public bool IsComplete => IsRead && Problems.Count == 0;

    /// <summary>No persistent streams: the pack is not recognized (or a test builds a chain without them).</summary>
    /// <param name="reason">Why.</param>
    /// <param name="packDirectorySha256">The pack's directory SHA-256, when known.</param>
    /// <returns>The empty set.</returns>
    public static OblivionPspPersistentDictionaries None(string reason, string? packDirectorySha256 = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        return new OblivionPspPersistentDictionaries(null, reason, packDirectorySha256, [], []);
    }

    /// <summary>
    ///     The set of a recognized pack, from dictionaries already read (<see cref="Read" /> builds its set through this,
    ///     and tests build any persistent state in memory): the problems of the places that do not read and of rasters whose
    ///     name does not read are derived here and appended to <paramref name="problems" />.
    /// </summary>
    /// <param name="list">The pack's row.</param>
    /// <param name="loadOrder">The dictionaries in load order (each stream's in stored order).</param>
    /// <param name="problems">Problems not tied to a dictionary of the walk.</param>
    /// <returns>The set.</returns>
    public static OblivionPspPersistentDictionaries From(OblivionPspPersistentStreamList list,
        IReadOnlyList<OblivionPspLiveDictionary> loadOrder, IReadOnlyList<string> problems)
    {
        ArgumentNullException.ThrowIfNull(list);
        ArgumentNullException.ThrowIfNull(loadOrder);
        ArgumentNullException.ThrowIfNull(problems);
        var all = new List<string>(problems);
        foreach (var live in loadOrder)
        {
            if (live.Dictionary is not { } dictionary)
            {
                all.Add(live.Problem ?? (live.Label + " does not read"));
                continue;
            }

            var unnamed = dictionary.Rasters.FirstOrDefault(static raster => raster.ExactName is null);
            if (unnamed is not null)
            {
                all.Add(string.Create(CultureInfo.InvariantCulture,
                    $"{live.Label}: raster {unnamed.Ordinal} has no readable name"));
            }
        }

        return new OblivionPspPersistentDictionaries(list, null, list.DirectorySha256, loadOrder, all.AsReadOnly());
    }

    /// <summary>Reads the persistent streams of the install's pack (see the type remarks).</summary>
    /// <param name="install">The install.</param>
    /// <param name="table">The builds whose lists are read.</param>
    /// <param name="cancellationToken">Observed between entries.</param>
    /// <returns>The set, or <see cref="None" /> with the reason for a pack the table does not recognize.</returns>
    public static OblivionPspPersistentDictionaries Read(OblivionPspWorldInstall install,
        OblivionPspPersistentStreamTable table, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(install);
        ArgumentNullException.ThrowIfNull(table);
        var archive = install.Archive;
        var list = table.Match(archive);
        if (list is null)
        {
            var builds = table.Lists.Count == 0
                ? "none"
                : string.Join(", ", table.Lists.Select(static row => row.Build));
            return None("the pack's directory SHA-256 " + archive.DirectorySha256 +
                        " names no build whose persistent streams were read (" + builds + ")",
                archive.DirectorySha256);
        }

        var loadOrder = new List<OblivionPspLiveDictionary>();
        var receipts = new List<OblivionPspWorldContentReceipt>();
        for (var stream = 0; stream < list.LoadOrder.Count; stream++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var name = list.LoadOrder[stream];
            var entry = archive.Find(name);
            if (entry is null)
            {
                receipts.Add(OblivionPspWorldContentReceipt.Missing(name));
                loadOrder.Add(Unread(name, stream, "the persistent stream " + name + " is not in the pack"));
                continue;
            }

            var bytes = install.Read(entry);
            var receipt = OblivionPspWorldContentReceipt.Read(entry, bytes);
            var content = OblivionPspEntryContent.TryRead(bytes, out var error);
            if (content is null)
            {
                receipts.Add(receipt with { Outcome = "malformed" });
                loadOrder.Add(Unread(entry.Name, stream,
                    "the persistent stream " + entry.Name + " does not read: " + error));
                continue;
            }

            var ordinal = 0;
            foreach (var resource in content.Resources)
            {
                if (!string.Equals(resource.TypeName, OblivionPspResourceWrapper.TextureDictionaryType,
                        StringComparison.Ordinal))
                {
                    continue;
                }

                var dictionary = OblivionPspWorldTextures.ReadDictionary(install, entry, bytes, resource,
                    out var problem);
                loadOrder.Add(new OblivionPspLiveDictionary(OblivionPspDictionaryRole.Persistent, entry.Name, stream,
                    ordinal, resource.Guid, dictionary, dictionary is null
                        ? string.Create(CultureInfo.InvariantCulture,
                            $"the persistent stream {entry.Name}'s dictionary {ordinal} does not read: {problem}")
                        : null));
                if (dictionary is null || dictionary.Rasters.Any(static raster => raster.ExactName is null))
                {
                    receipt = receipt with { Outcome = "malformed" };
                }

                ordinal++;
            }

            receipts.Add(receipt);
        }

        var result = From(list, loadOrder.AsReadOnly(), []);
        result.ContentReceipts = receipts.AsReadOnly();
        return result;
    }

    private static OblivionPspLiveDictionary Unread(string name, int stream, string problem)
    {
        return new OblivionPspLiveDictionary(OblivionPspDictionaryRole.Persistent, name, stream, -1, Guid.Empty, null,
            problem);
    }
}

/// <summary>
///     The texture dictionaries a zone's names bind through, newest first, as the game's find walks them when the zone's
///     stream is read, and the walk itself: every match of a name, in walk order.
/// </summary>
/// <remarks>
///     <para>
///         <b>The game's rule</b> (Read and Emulated in all six builds; TestOutput/psp-2006-11-21-textures-20261026, binding
///         verifier claims C1 to C17 and V1 to V8, and TestOutput/psp-persistent-lists-20261026, claims re-8 to re-14 and
///         V-7; docs/formats/oblivion-psp-texture-binding-20261026.md). A material binds its texture once, when its stream
///         is read, through RenderWare's default find (2006-11-21 0x20B390, 2007-1-11 0x218370; 2006-6-9, 2007-1-31 and
///         2007-2-1 run masked-identical copies; in 2007-4-27 the find, compare, FindNamed, Create, Destroy, RwTextureRead
///         and module open are another compile of the same rule, AddTexture and SetCurrent identical; no game code
///         replaces it) with no current dictionary (the dictionary loader clears it after every dictionary it loads:
///         0xAD578 / 0xB3B54, in the other four builds 0xC8258, 0xB5BA8, 0xB5C24 and 0x101358): the find walks every live
///         dictionary newest first (Create links each new one at the head of the list), compares names with ASCII a..z
///         folded (0x20B304 / 0x2182E4) and takes the first match; inside a dictionary the last stored raster comes first
///         (AddTexture inserts at the head), but in G the first stored (ZoneTXD's move, below). There is no ambiguity
///         refusal, and nothing rebinds a material after its stream read.
///     </para>
///     <para>
///         <b>Live when a zone's world is read</b>, newest first: the zone's own dictionary (stored before its world in
///         every zone that has one: 61 of 61, 71 of 71, 72 of 72, 72 of 72 and 3 of 3; 2006-6-9's two zones hold none);
///         any still-referenced non-zone stream loaded after the boot streams, such as class templates and UI (which ones
///         are live is Open and BMT does not search them; in 2006-11-21, 2007-1-11, 2007-1-31 and 2007-2-1 no world
///         result depends on them: the names the chain leaves unbound are held only by zones, design D3, and the warrior
///         rasters the class stream CEnemyBehaviourLoot.MythicDawn2 shares with Body decode the same, D4 and C18; in
///         2006-6-9 a CEnemyBehaviour.PrisonGuard still live after 1_1_Prison would recolor 8 of 1_2_Crypt's warrior
///         references, re-18); the persistent boot streams, newest first (<see cref="OblivionPspPersistentStreamTable" />);
///         and G, the oldest (created at init before the persistent loads: 2006-11-21 0xAF7D8, 2006-6-9 0xC9AE0), filled
///         only by ZoneTXD: before a zone's load it loads '%s-%s.txd' (old, new) when a zone is current, the purge flag is
///         clear and the pack holds that file, else '%s.txd' (new), and moves the file's textures to G's head, its first
///         stored raster first, in front of what G held; only the PostPurge after the zone's load prunes G (2006-6-9
///         0x9B234, 0xC9A80, 0xC9AA4; only 2006-6-9 ships .txd files). Every other zone was released and purged, its
///         dictionaries destroyed, before the zone's stream loads (0x85D40 / 0x8BE0C and the other builds' builders), so a
///         name only another zone's own dictionary holds binds NULL and the material draws untextured; in 2006-6-9 the
///         ZoneTXD textures the previous zone left in G stay until that PostPurge.
///     </para>
///     <para>
///         <b>BMT's walk</b> (<see cref="NewestFirst" />): the zone's own dictionaries, last stored first; for a recognized
///         pack (every corpus pack) its persistent streams' dictionaries, streams in reverse load order, each stream's last
///         stored first; then the loose <c>NAME.txd</c> entry as G, the ZoneTXD file of a fresh entry (no zone current, or
///         the purge flag set). Within a dictionary its rasters are walked last stored first, the loose entry's first
///         stored first, as the move into G orders them. A zone-to-zone change (the '%s-%s.txd' file in front of the
///         ZoneTXD textures the previous zone left in G) is not modeled: a stated approximation, the native row
///         <c>textures/zonetxd-fresh-entry</c>.
///     </para>
///     <para>
///         <b>Complete</b> (<see cref="IsComplete" />) when the pack is recognized, every dictionary of the walk and every
///         raster name in it reads, and no own dictionary shares its resource GUID with a persistent one (the game's
///         LoadAsset would reuse the older resource, which BMT does not model; never in retail). Only a complete chain lets
///         the resolver call a miss the game's miss (<see cref="OblivionPspZoneTextures" />); each match keeps the first part
///         of the walk before it that does not read (<see cref="OblivionPspTextureCandidate.UnreadBefore" />).
///     </para>
/// </remarks>
internal sealed class OblivionPspTextureChain
{
    private readonly Dictionary<string, List<OblivionPspTextureCandidate>> _index;

    private OblivionPspTextureChain(string zoneEntry, IReadOnlyList<OblivionPspLiveDictionary> newestFirst,
        OblivionPspPersistentDictionaries persistent, OblivionPspLiveDictionary? loose)
    {
        ZoneEntry = zoneEntry;
        NewestFirst = newestFirst;
        Persistent = persistent;
        Loose = loose;
        var unread = new List<string>();
        _index = Index(newestFirst, persistent, unread);
        UnreadParts = unread.AsReadOnly();
        Summary = new OblivionPspTextureChainSummary(IsRead, IsComplete, persistent.List?.Build,
            newestFirst.Select(static live => new OblivionPspSearchedDictionary(live.Role, live.EntryName,
                live.StreamOrdinal, live.DictionaryOrdinal, live.RasterCount, live.Problem)).ToArray(), Reason);
    }

    /// <summary>The zone entry's name.</summary>
    public string ZoneEntry { get; }

    /// <summary>The dictionaries in walk order, newest first (see the type remarks).</summary>
    public IReadOnlyList<OblivionPspLiveDictionary> NewestFirst { get; }

    /// <summary>The pack's persistent dictionaries, the chain's tail before the loose entry.</summary>
    public OblivionPspPersistentDictionaries Persistent { get; }

    /// <summary>The loose dictionary entry, G as on a fresh entry and the walk's last, or null.</summary>
    public OblivionPspLiveDictionary? Loose { get; }

    /// <summary>Every part of the walk that does not read, in walk order (see the type remarks).</summary>
    public IReadOnlyList<string> UnreadParts { get; }

    /// <summary>Whether the pack's persistent stream list is read, so the persistent streams are searched.</summary>
    public bool IsRead => Persistent.IsRead;

    /// <summary>Whether the chain is read and complete (see the type remarks).</summary>
    public bool IsComplete => Persistent.IsComplete && UnreadParts.Count == 0;

    /// <summary>Why the chain is not read, or not complete; null when it is complete.</summary>
    public string? Reason
    {
        get
        {
            if (!IsRead)
            {
                return Persistent.NotReadReason;
            }

            if (IsComplete)
            {
                return null;
            }

            return string.Join("; ", UnreadParts.Count > 0 ? UnreadParts : Persistent.Problems);
        }
    }

    /// <summary>The persistent streams the chain searches, newest first.</summary>
    public IReadOnlyList<string> PersistentStreams => Summary.PersistentStreams;

    /// <summary>The chain without its rasters (what the catalog keeps per zone).</summary>
    public OblivionPspTextureChainSummary Summary { get; }

    /// <summary>The chain of a zone (see the type remarks).</summary>
    /// <param name="zoneEntry">The zone entry's name.</param>
    /// <param name="own">The zone entry's own dictionaries, in stored order, the places of unread ones included.</param>
    /// <param name="persistent">
    ///     The pack's persistent dictionaries (<see cref="OblivionPspPersistentDictionaries.None" /> for an unrecognized
    ///     pack).
    /// </param>
    /// <param name="loose">The loose dictionary entry, or null.</param>
    /// <returns>The chain.</returns>
    public static OblivionPspTextureChain For(string zoneEntry, IReadOnlyList<OblivionPspLiveDictionary> own,
        OblivionPspPersistentDictionaries persistent, OblivionPspLiveDictionary? loose)
    {
        ArgumentNullException.ThrowIfNull(zoneEntry);
        ArgumentNullException.ThrowIfNull(own);
        ArgumentNullException.ThrowIfNull(persistent);
        var walk = new List<OblivionPspLiveDictionary>(own.Count + persistent.LoadOrder.Count + 1);
        for (var index = own.Count - 1; index >= 0; index--)
        {
            walk.Add(own[index]);
        }

        for (var index = persistent.LoadOrder.Count - 1; index >= 0; index--)
        {
            walk.Add(persistent.LoadOrder[index]);
        }

        if (loose is not null)
        {
            walk.Add(loose);
        }

        return new OblivionPspTextureChain(zoneEntry, walk.AsReadOnly(), persistent, loose);
    }

    /// <summary>Every raster a name matches, as the game compares names, in walk order (the first binds).</summary>
    /// <param name="name">The name a material gives.</param>
    /// <returns>The matches; empty when no searched dictionary holds the name.</returns>
    public IReadOnlyList<OblivionPspTextureCandidate> Candidates(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return _index.TryGetValue(name, out var found) ? found : [];
    }

    /// <summary>The chain in words (<see cref="OblivionPspTextureChainSummary.Describe" />).</summary>
    /// <returns>The text.</returns>
    public string Describe()
    {
        return Summary.Describe();
    }

    /// <summary>Indexes the walk by folded name, every match in walk order, and lists the parts that do not read.</summary>
    private static Dictionary<string, List<OblivionPspTextureCandidate>> Index(
        IReadOnlyList<OblivionPspLiveDictionary> walk, OblivionPspPersistentDictionaries persistent, List<string> unread)
    {
        var persistentGuids = new HashSet<Guid>();
        foreach (var live in persistent.LoadOrder)
        {
            if (live.ResourceGuid != Guid.Empty)
            {
                persistentGuids.Add(live.ResourceGuid);
            }
        }

        var index = new Dictionary<string, List<OblivionPspTextureCandidate>>(OblivionPspTextureNameComparer.Instance);
        foreach (var live in walk)
        {
            if (live.Role == OblivionPspDictionaryRole.Zone && persistentGuids.Contains(live.ResourceGuid))
            {
                unread.Add(live.Label + " shares its resource GUID with a persistent dictionary (the game would reuse " +
                           "the older resource; not modeled)");
            }

            if (live.Dictionary is not { } dictionary)
            {
                unread.Add(live.Problem ?? (live.Label + " does not read"));
                continue;
            }

            // AddTexture inserts at the head, so a dictionary is walked from its last stored raster; G (the loose entry)
            // holds the ZoneTXD file's textures first stored first: the move 0xC9A80 takes the file's list from its head
            // (its last stored raster) and inserts each at G's head (2006-6-9, read and emulated, re-14; the same move is
            // masked-identical in 2006-11-21, 2007-1-11, 2007-1-31 and 2007-2-1, verifier v08).
            var count = dictionary.Rasters.Count;
            var firstStoredFirst = live.Role == OblivionPspDictionaryRole.Loose;
            for (var step = 0; step < count; step++)
            {
                var raster = dictionary.Rasters[firstStoredFirst ? step : count - 1 - step];
                if (raster.ExactName is not { } name)
                {
                    unread.Add(string.Create(CultureInfo.InvariantCulture,
                        $"{live.Label}: raster {raster.Ordinal} has no readable name"));
                    continue;
                }

                if (!index.TryGetValue(name, out var matches))
                {
                    matches = [];
                    index.Add(name, matches);
                }

                matches.Add(new OblivionPspTextureCandidate(live, raster, unread.Count > 0 ? unread[0] : null));
            }
        }

        return index;
    }
}
