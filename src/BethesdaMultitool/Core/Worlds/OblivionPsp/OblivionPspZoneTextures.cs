using System.Globalization;
using BethesdaMultitool.Core.Formats.Travels.OblivionPsp;

namespace BethesdaMultitool.Core.Worlds.OblivionPsp;

/// <summary>Where a resolver's names are read, which decides what a name no searched dictionary holds is.</summary>
internal enum OblivionPspTextureContext
{
    /// <summary>
    ///     A zone's world and its placed and sky atomics: in a complete chain such a name is Unbound, drawn untextured as
    ///     the game draws it (it rests on a measurement of those atomics; see the remarks of
    ///     <see cref="OblivionPspZoneTextures" />).
    /// </summary>
    Zone,

    /// <summary>
    ///     A model of a pack member read alone (<see cref="OblivionPspMemberTextureContext" />): no measurement covers it,
    ///     so such a name is always Unresolved, a warning naming what was searched and the other entries that hold it,
    ///     never Unbound.
    /// </summary>
    Member
}

/// <summary>
///     The texture names of one Oblivion PSP zone resolved to decoded rasters, for its render world and its placed objects
///     alike, through the zone's texture chain (<see cref="OblivionPspTextureChain" />), each name compared as the game
///     compares it (<see cref="OblivionPspTextureNameComparer" />).
/// </summary>
/// <remarks>
///     <para>
///         <b>The rule</b> (Read and Emulated in all six builds: 2006-11-21 / 2007-1-11 the default find 0x20B390 /
///         0x218370, the compare 0x20B304 / 0x2182E4, FindNamed 0x20BB60 / 0x218B40, Create 0x20B61C / 0x2185FC, AddTexture
///         0x20BAE8 / 0x218AC8, the other four builds' addresses in their rows of
///         <see cref="OblivionPspPersistentStreamTable" />; TestOutput/psp-2006-11-21-textures-20261026, binding verifier C1
///         to C17 and V4, and TestOutput/psp-persistent-lists-20261026, re-8, re-9 and re-14). The FIRST raster of the
///         chain's walk whose name matches binds: the zone's own dictionaries, then a recognized pack's persistent streams
///         newest first, then the loose <c>NAME.txd</c>, which BMT searches as G on a fresh entry; inside a dictionary the
///         last stored raster first, in G the first stored. There is no ambiguity refusal (the game has none; no retail
///         zone dictionary repeats a folded name, so dropping the old refusal changes no retail result). A bound raster
///         that does not decode leaves the material untextured with a warning, and later matches are never tried: the game
///         has already bound that raster. A texture is named by its raster's own name, and each name is resolved and
///         decoded once per zone (cached by folded name).
///     </para>
///     <para>
///         <b>Outcomes</b> (<see cref="OblivionPspTextureOutcome" />): Bound; Unbound, a name no dictionary of a complete
///         chain holds, untextured as the game draws it (information; the texts name the other zones that hold it, released
///         and purged before this zone's stream loads; where G holds a ZoneTXD file, they add that, entered from such a
///         zone, the game may still bind the copy it left in G); Unresolved, a miss in an unrecognized pack (the game also
///         searches persistent streams whose list is not read) or in an incomplete chain (a warning naming the part that
///         does not read); Undecodable. In a recognized pack a binding found after a part of the walk that does not read
///         carries a warning (<see cref="OblivionPspMaterialTexture.Warning" />): the game may bind the name there first.
///     </para>
///     <para>
///         ⚠ <b>Unbound rests on a measurement</b>, not on a rule BMT applies: BMT does not search the non-zone streams that
///         may be live (class templates, UI), and in the four packs whose chains leave a name unbound (2006-11-21,
///         2007-1-11, 2007-1-31, 2007-2-1) none of them holds such a name (design D3; OblivionPspWorldRetailTests pins it);
///         in 2006-6-9 and 2007-4-27 no name is unbound. <b>Assumed</b> for placed objects: no dictionary created between
///         the zone's own and the model (an entity loading a class stream), and none loaded after the persistent streams,
///         holds the name. A pack outside the table keeps the own-entry rule, Assumed as before. The RWS's own PI
///         dictionary (chunk 0x23) is never searched: the game's RWS loader skips it (<see cref="OblivionPspRwsStream" />).
///     </para>
/// </remarks>
internal sealed class OblivionPspZoneTextures
{
    /// <summary>The decoded-bytes budget of one raster (the decoder's admission bound, not a memory budget).</summary>
    public const long MaximumDecodedBytes = OblivionPspWorldTextures.MaximumDecodedBytes;

    private readonly Dictionary<string, OblivionPspMaterialTexture> _cache =
        new(OblivionPspTextureNameComparer.Instance);

    /// <summary>The member miss texts' reason the game may still bind a name.</summary>
    private const string MemberMaybeLive =
        "which dictionaries are live when the game reads this stream is not read, so the game may bind it; ";

    /// <summary>
    ///     The member miss texts' reason where the build's program is read for the stream's read
    ///     (<see cref="MemberLiveSetRead" />): no later stream and no dictionary stored after the model can bind the
    ///     name.
    /// </summary>
    private const string MemberLiveRead =
        "when the game's boot reads this model no later stream is loaded and no dictionary stored after it is " +
        "created (read in this build's program), so neither binds it; ";

    /// <summary>How many holders a member miss names before "; and N more".</summary>
    private const int MemberHoldersListed = 8;

    /// <summary>The export's limit for one diagnostic text: a longer one is omitted whole.</summary>
    private const int MemberTextLimit = 2048;

    /// <summary>The holders of a resolver that searches no other entry.</summary>
    private static readonly Func<string, IReadOnlyList<string>> NoHolders = static _ => [];

    private readonly OblivionPspTextureChain _chain;
    private readonly OblivionPspTextureContext _context;
    private readonly Func<string, IReadOnlyList<string>> _elsewhere;
    private readonly bool _searchesElsewhere;

    /// <summary>Creates the resolver of a zone.</summary>
    /// <param name="chain">The zone's texture chain.</param>
    /// <param name="elsewhere">For a missing name, the other zone entries that hold it (may be empty).</param>
    public OblivionPspZoneTextures(OblivionPspTextureChain chain, Func<string, IReadOnlyList<string>> elsewhere)
        : this(chain, elsewhere, OblivionPspTextureContext.Zone)
    {
    }

    /// <summary>
    ///     Creates a resolver in a context: <see cref="OblivionPspTextureContext.Zone" />, as the two-argument constructor
    ///     does, or <see cref="OblivionPspTextureContext.Member" />, whose misses are always Unresolved and worded for a
    ///     member; the zone context's texts are unchanged.
    /// </summary>
    /// <param name="chain">The texture chain.</param>
    /// <param name="elsewhere">
    ///     For a missing name, the other entries that hold it, in the order to name them; null only in the member context,
    ///     where it means other entries are not searched here.
    /// </param>
    /// <param name="context">The context.</param>
    public OblivionPspZoneTextures(OblivionPspTextureChain chain, Func<string, IReadOnlyList<string>>? elsewhere,
        OblivionPspTextureContext context)
    {
        ArgumentNullException.ThrowIfNull(chain);
        if (context == OblivionPspTextureContext.Zone)
        {
            ArgumentNullException.ThrowIfNull(elsewhere);
        }
        else if (context != OblivionPspTextureContext.Member)
        {
            throw new ArgumentOutOfRangeException(nameof(context), context, "Not a texture context.");
        }

        _chain = chain;
        _context = context;
        _elsewhere = elsewhere ?? NoHolders;
        _searchesElsewhere = elsewhere is not null;
    }

    /// <summary>
    ///     Whether a member miss says what the build's program reads of the stream's read (no later stream is loaded
    ///     and no dictionary stored after the model is created, so neither binds the name) instead of that the live
    ///     dictionaries are not read: set for a persistent stream of a build whose program's stream read is read
    ///     (<see cref="OblivionPspMemberTextureContext" />). It changes the text only, never the outcome; the zone
    ///     context ignores it.
    /// </summary>
    public bool MemberLiveSetRead { get; init; }

    /// <summary>Every raster of a chain a name matches, as the game compares names, in walk order (the first binds).</summary>
    /// <param name="name">The name a material gives.</param>
    /// <param name="chain">The chain searched.</param>
    /// <returns>The matches, in walk order.</returns>
    public static IReadOnlyList<OblivionPspTextureCandidate> Candidates(string name, OblivionPspTextureChain chain)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(chain);
        return chain.Candidates(name);
    }

    /// <summary>Resolves and decodes a name (see the type remarks), once per zone.</summary>
    /// <param name="name">The name a material gives.</param>
    /// <returns>The resolution: a texture, or a problem.</returns>
    public OblivionPspMaterialTexture Resolve(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        if (!_cache.TryGetValue(name, out var resolution))
        {
            resolution = ResolveName(name);
            _cache.Add(name, resolution);
        }

        return resolution;
    }

    private OblivionPspMaterialTexture ResolveName(string name)
    {
        var found = Candidates(name, _chain);
        if (found.Count == 0)
        {
            return Miss(name);
        }

        var first = found[0];
        var raster = first.Raster;
        var binding = new OblivionPspTextureBinding(first.Dictionary.Role, first.Dictionary.EntryName,
            first.Dictionary.DictionaryOrdinal, raster.Ordinal, found.Count - 1);
        var texture = raster.TryDecode(MaximumDecodedBytes, out var error);
        if (texture is null)
        {
            return new OblivionPspMaterialTexture(null, "texture '" + name + "' does not decode: " + error)
            {
                Outcome = OblivionPspTextureOutcome.Undecodable,
                Binding = binding
            };
        }

        var word = texture.FilterAddressingWord;
        var geLevels = Math.Min(OblivionPspWorldSampler.GeLevels(texture.Width, texture.IsMipmapped), texture.MipCount);
        var sampled = texture.MipLevels.Take(OblivionPspWorldSampler.UsesLevels(word) ? geLevels : 1).ToArray();
        var level = sampled[0];
        var decoded = new OblivionPspDecodedTexture(raster.ExactName ?? name, level.Width, level.Height, level.Pixels,
            Source(first.Dictionary), word, texture.IsMipmapped, geLevels, sampled, OblivionPspWorldAlpha.Classify(sampled));
        return new OblivionPspMaterialTexture(decoded, null)
        {
            Outcome = OblivionPspTextureOutcome.Bound,
            Binding = binding,
            Warning = _chain.IsRead && first.UnreadBefore is { } unread ? Uncertain(name, first, unread) : null
        };
    }

    /// <summary>A name no searched dictionary holds (see the type remarks).</summary>
    private OblivionPspMaterialTexture Miss(string name)
    {
        if (_context == OblivionPspTextureContext.Member)
        {
            return MemberMiss(name);
        }

        var others = _elsewhere(name);
        if (_chain.IsComplete)
        {
            var unbound = "texture '" + name + "' is in no dictionary live when this zone loads (" + SearchedText() +
                          "): untextured, as the game draws it; " + HoldersText(others);
            return new OblivionPspMaterialTexture(null, unbound) { Outcome = OblivionPspTextureOutcome.Unbound };
        }

        if (_chain.IsRead)
        {
            var incomplete = "texture '" + name + "' is in no dictionary BMT read for this zone (" + SearchedText() +
                             "), but the chain is incomplete (" + _chain.Reason + "), so the game may bind it; " +
                             HoldersText(others);
            return new OblivionPspMaterialTexture(null, incomplete) { Outcome = OblivionPspTextureOutcome.Unresolved };
        }

        var where = others.Count == 0
            ? "no other zone entry of the pack holds it either"
            : "only " + string.Join(", ", others) + " (another entry; not used)";
        var unread = "texture '" + name + "' is not in this zone's own dictionaries; " + where +
                     "; this build's persistent streams are not read (the game also searches them)";
        return new OblivionPspMaterialTexture(null, unread) { Outcome = OblivionPspTextureOutcome.Unresolved };
    }

    /// <summary>What the chain searched, in words: "its own and the persistent streams Quests, Body".</summary>
    private string SearchedText()
    {
        var parts = new List<string>(3) { "its own" };
        var streams = _chain.PersistentStreams;
        if (streams.Count == 1)
        {
            parts.Add("the persistent stream " + streams[0]);
        }
        else if (streams.Count > 1)
        {
            parts.Add("the persistent streams " + string.Join(", ", streams));
        }

        if (_chain.Loose is { } loose)
        {
            parts.Add("the loose " + loose.EntryName);
        }

        if (parts.Count == 1)
        {
            return parts[0];
        }

        return parts.Count == 2
            ? parts[0] + " and " + parts[1]
            : parts[0] + ", " + parts[1] + ", and " + parts[2];
    }

    /// <summary>
    ///     The other zones that hold a name the chain leaves unbound. Where G holds a ZoneTXD file (the loose NAME.txd),
    ///     the text adds that, entered from such a zone, the game may still hold the copy it left in G: only the PostPurge
    ///     after this zone's load prunes G, and BMT searches G as on a fresh entry.
    /// </summary>
    private string HoldersText(IReadOnlyList<string> others)
    {
        if (others.Count == 0)
        {
            return "no other zone of the pack holds it";
        }

        var entered = others.Count == 1 ? "it" : "one of them";
        var left = _chain.Loose is null
            ? string.Empty
            : "; entered from " + entered + ", the game may still hold its ZoneTXD textures in G (only the PostPurge " +
              "after this zone's load prunes them) and bind the name there: BMT searches G as on a fresh entry";
        return others.Count == 1
            ? "only " + others[0] + " holds it (another zone, released and purged before this zone's stream loads" + left +
              ")"
            : "only " + string.Join(", ", others) + " hold it (other zones, released and purged before this zone's " +
              "stream loads" + left + ")";
    }

    /// <summary>
    ///     A name no searched dictionary holds, in the member context: always Unresolved (a warning) saying what was searched,
    ///     whether the game may still bind it (the live dictionaries not read) or what the build's program reads of the
    ///     stream's read (<see cref="MemberLiveSetRead" />), and which other entries hold it; three texts, as the zone
    ///     context has three branches (complete, read but incomplete, not read).
    /// </summary>
    private OblivionPspMaterialTexture MemberMiss(string name)
    {
        var holders = MemberHoldersText(name);
        var live = MemberLiveSetRead ? MemberLiveRead : MemberMaybeLive;
        string text;
        if (_chain.IsComplete)
        {
            text = "texture '" + name + "' is in no dictionary BMT searches for this member (" + MemberSearchedText() +
                   "); " + live + holders;
        }
        else if (_chain.IsRead)
        {
            text = "texture '" + name + "' is in no dictionary BMT searches for this member (" + MemberSearchedText() +
                   "), and the chain is incomplete (" + _chain.Reason + "); " + live + holders;
        }
        else
        {
            var loose = _chain.Loose is { } searched ? " or the loose " + searched.EntryName : string.Empty;
            text = "texture '" + name + "' is not in this member's own dictionaries" + loose + "; this build's " +
                   "persistent streams are not read (the game also searches them); " + holders;
        }

        return new OblivionPspMaterialTexture(null, MemberBounded(text))
        {
            Outcome = OblivionPspTextureOutcome.Unresolved
        };
    }

    /// <summary>A member miss text within <see cref="MemberTextLimit" />: cut, ending "...", when it is longer.</summary>
    private static string MemberBounded(string text)
    {
        return text.Length <= MemberTextLimit
            ? text
            : string.Concat(text.AsSpan(0, MemberTextLimit - 3), "...");
    }

    /// <summary>
    ///     What a member's chain searched, in words: "its own" only when the chain holds an own dictionary, then the
    ///     persistent streams newest first, then the loose entry; "nothing" for an empty chain.
    /// </summary>
    private string MemberSearchedText()
    {
        var parts = new List<string>(3);
        if (_chain.NewestFirst.Any(static live => live.Role == OblivionPspDictionaryRole.Zone))
        {
            parts.Add("its own");
        }

        var streams = _chain.PersistentStreams;
        if (streams.Count == 1)
        {
            parts.Add("the persistent stream " + streams[0]);
        }
        else if (streams.Count > 1)
        {
            parts.Add("the persistent streams " + string.Join(", ", streams));
        }

        if (_chain.Loose is { } loose)
        {
            parts.Add("the loose " + loose.EntryName);
        }

        return parts.Count switch
        {
            0 => "nothing",
            1 => parts[0],
            2 => parts[0] + " and " + parts[1],
            _ => parts[0] + ", " + parts[1] + ", and " + parts[2]
        };
    }

    /// <summary>
    ///     The other entries that hold a name a member's chain misses, reported and never bound: at most
    ///     <see cref="MemberHoldersListed" /> named, in the order given, then how many more.
    /// </summary>
    private string MemberHoldersText(string name)
    {
        if (!_searchesElsewhere)
        {
            return "other entries are not searched here";
        }

        var others = _elsewhere(name);
        if (others.Count == 0)
        {
            return "no other entry holds it";
        }

        var text = "held by " + string.Join(", ", others.Take(MemberHoldersListed)) +
                   ", which this model's context does not load (not used)";
        return others.Count > MemberHoldersListed
            ? text + string.Create(CultureInfo.InvariantCulture, $"; and {others.Count - MemberHoldersListed} more")
            : text;
    }

    /// <summary>The warning of a binding found after a part of the walk that does not read.</summary>
    private static string Uncertain(string name, OblivionPspTextureCandidate first, string unread)
    {
        return string.Create(CultureInfo.InvariantCulture,
                   $"texture '{name}' binds raster {first.Raster.Ordinal} of {first.Dictionary.Label}, ") +
               "but the game's walk first reaches a part BMT cannot read (" + unread +
               "), which may hold it: the game may bind another raster";
    }

    /// <summary>Where a bound texture was found, for <see cref="OblivionPspDecodedTexture.Source" />.</summary>
    private static string Source(OblivionPspLiveDictionary dictionary)
    {
        return dictionary.Role switch
        {
            OblivionPspDictionaryRole.Zone => "the entry's texture dictionary",
            OblivionPspDictionaryRole.Persistent => "the persistent stream " + dictionary.EntryName,
            _ => dictionary.EntryName
        };
    }
}
