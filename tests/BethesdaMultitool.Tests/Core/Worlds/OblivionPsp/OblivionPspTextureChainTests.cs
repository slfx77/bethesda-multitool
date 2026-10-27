using BethesdaMultitool.Core.Formats.RenderWare;
using BethesdaMultitool.Core.Worlds.OblivionPsp;
using Xunit;
using static BethesdaMultitool.Tests.Core.Formats.Travels.OblivionPspFixtures;

namespace BethesdaMultitool.Tests.Core.Worlds.OblivionPsp;

/// <summary>
///     The texture chain an Oblivion PSP zone binds its names through, rule by rule, each against the rival the binding
///     verifier scored on the game's own code (<c>TestOutput/psp-2006-11-21-textures-20261026/verify</c>, claims C1 to C17
///     and V4): newest first across the persistent streams, the zone's own dictionary first, ASCII a..z folded, the last
///     stored raster first, other zones never searched, the own-entry rule of a pack whose streams are not read, a miss in
///     an incomplete chain, no fall-through past an undecodable binding, the loose dictionary last, the walk's order, and
///     G (the loose dictionary) walked first stored raster first as ZoneTXD's move orders it and described as on a fresh
///     entry (TestOutput/psp-persistent-lists-20261026, claims re-13 and re-14). Every copy of a name carries its own
///     CLUT, so the decoded texel's green byte names the copy that bound.
/// </summary>
public sealed class OblivionPspTextureChainTests
{
    /// <summary>Heads' CLUT (green 0xC0).</summary>
    private const uint HeadsClut = 0xFF40C000;

    /// <summary>Body's CLUT (green 0xB0).</summary>
    private const uint BodyClut = 0xFF30B000;

    /// <summary>The zone's CLUT (green 0xA0).</summary>
    private const uint ZoneClut = 0xFF20A000;

    /// <summary>The loose dictionary's CLUT (green 0x50).</summary>
    private const uint LooseClut = 0xFF105000;

    private const byte HeadsGreen = 0xC0;

    private const byte BodyGreen = 0xB0;

    private const byte ZoneGreen = 0xA0;

    private const byte LooseGreen = 0x50;

    /// <summary>The first stored of two folded copies (green 0x60).</summary>
    private const uint FirstClut = 0xFF106000;

    /// <summary>The last stored of two folded copies (green 0x70).</summary>
    private const uint SecondClut = 0xFF107000;

    private const byte FirstGreen = 0x60;

    private const byte SecondGreen = 0x70;

    /// <summary>The zone every chain here belongs to.</summary>
    private const string Zone = "Glen";

    /// <summary>The walk test's persistent streams, newest first.</summary>
    private static readonly string[] NewestStreams = ["S2", "S1", "S0"];

    /// <summary>
    ///     C1, C2 and C5: the find walks the live dictionaries newest first, so of two persistent streams loaded Heads then
    ///     Body the later, Body, binds warrior01 and shadows Heads' copy. Near miss: oldest first binds Heads' (green 0xC0).
    /// </summary>
    [Fact]
    public void PersistentStreams_BindNewestFirst()
    {
        var textures = Resolver(Streams(Persistent("Heads", 0, HeadsClut, "warrior01"),
            Persistent("Body", 1, BodyClut, "warrior01")), null);

        var warrior = textures.Resolve("warrior01");

        Assert.Equal(OblivionPspTextureOutcome.Bound, warrior.Outcome);
        Assert.Equal(BodyGreen, Green(warrior));
        Assert.NotEqual(HeadsGreen, Green(warrior));
        Assert.Equal(new OblivionPspTextureBinding(OblivionPspDictionaryRole.Persistent, "Body", 0, 0, 1),
            warrior.Binding);
        Assert.NotNull(warrior.Texture);
        Assert.Equal("the persistent stream Body", warrior.Texture.Source);
        Assert.Null(warrior.Problem);
        Assert.Null(warrior.Warning);
    }

    /// <summary>
    ///     C13: the zone's own dictionary is the newest when its world is read, so a name it shares with Body binds the
    ///     zone's copy. Near miss: the persistent streams first would bind Body's (green 0xB0).
    /// </summary>
    [Fact]
    public void OwnDictionary_BindsBeforeThePersistentStreams()
    {
        var textures = Resolver(Streams(Persistent("Body", 0, BodyClut, "shared")), null, Own(0, ZoneClut, "shared"));

        var shared = textures.Resolve("shared");

        Assert.Equal(ZoneGreen, Green(shared));
        Assert.NotEqual(BodyGreen, Green(shared));
        Assert.Equal(new OblivionPspTextureBinding(OblivionPspDictionaryRole.Zone, Zone, 0, 0, 1), shared.Binding);
        Assert.NotNull(shared.Texture);
        Assert.Equal("the entry's texture dictionary", shared.Texture.Source);
    }

    /// <summary>
    ///     C1 and C2: the compare folds ASCII a..z only, so 'WARRIOR01' binds Body's warrior01 (an ordinal compare would
    ///     leave it unbound) while a Latin-1 capital does not match its small letter ('ÉTÉ' stays unbound, where
    ///     <see cref="StringComparer.OrdinalIgnoreCase" /> would bind it) and 'été' binds the stored 'éTé'.
    /// </summary>
    [Fact]
    public void Names_FoldAsciiLettersOnly()
    {
        var textures = Resolver(Streams(Persistent("Body", 0, BodyClut, "warrior01", "éTé")), null);

        var upper = textures.Resolve("WARRIOR01");
        var latin = textures.Resolve("ÉTÉ");
        var lower = textures.Resolve("été");

        Assert.Equal(OblivionPspTextureOutcome.Bound, upper.Outcome);
        Assert.NotNull(upper.Texture);
        Assert.Equal("warrior01", upper.Texture.Name);
        Assert.False(StringComparer.Ordinal.Equals("WARRIOR01", "warrior01"));
        Assert.Equal(OblivionPspTextureOutcome.Unbound, latin.Outcome);
        Assert.Null(latin.Texture);
        Assert.True(StringComparer.OrdinalIgnoreCase.Equals("ÉTÉ", "éTé"));
        Assert.NotNull(lower.Texture);
        Assert.Equal("éTé", lower.Texture.Name);
    }

    /// <summary>
    ///     V4: AddTexture inserts at the head, so of 'rock' then 'ROCK' in one dictionary the LAST stored binds 'Rock' and
    ///     shadows the first. Near misses: the first stored ('rock', raster 0), and the old refusal ("names 2 rasters ...;
    ///     none is chosen").
    /// </summary>
    [Fact]
    public void LastStoredRaster_BindsFirst()
    {
        var textures = Resolver(Streams(Persistent("Body", 0, BodyClut, "rock", "ROCK")), null);

        var rock = textures.Resolve("Rock");

        var texture = rock.Texture;
        Assert.NotNull(texture);
        Assert.Equal("ROCK", texture.Name);
        Assert.NotEqual("rock", texture.Name);
        Assert.Equal(new OblivionPspTextureBinding(OblivionPspDictionaryRole.Persistent, "Body", 0, 1, 1), rock.Binding);
        Assert.Null(rock.Problem);
    }

    /// <summary>
    ///     C7 to C9: every other zone is released and purged before this zone's stream loads, so a name only another zone
    ///     holds is Unbound, untextured as the game draws it, and the text names the holder. Near miss: an any-entry first
    ///     match would texture it.
    /// </summary>
    [Fact]
    public void OtherZones_AreNeverSearched()
    {
        var chain = OblivionPspTextureChain.For(Zone, [Own(0, ZoneClut)],
            Streams(Persistent("Body", 0, BodyClut, "warrior01")), null);
        var textures = new OblivionPspZoneTextures(chain,
            static name => string.Equals(name, "an_wall01", StringComparison.Ordinal) ? ["Anti"] : Array.Empty<string>());

        var wall = textures.Resolve("an_wall01");

        Assert.True(chain.IsComplete);
        Assert.Equal(OblivionPspTextureOutcome.Unbound, wall.Outcome);
        Assert.Null(wall.Texture);
        Assert.Null(wall.Binding);
        Assert.Equal("texture 'an_wall01' is in no dictionary live when this zone loads (its own and the persistent " +
                     "stream Body): untextured, as the game draws it; only Anti holds it (another zone, released and " +
                     "purged before this zone's stream loads)", wall.Problem);
    }

    /// <summary>
    ///     A pack whose persistent streams are not read keeps the own-entry rule and today's text, word for word, with the
    ///     clause that the game also searches those streams; the miss is Unresolved (a warning), never Unbound. Near miss:
    ///     the same zone in a recognized pack whose Body holds the name binds it.
    /// </summary>
    [Fact]
    public void UnrecognizedPack_KeepsTheOwnEntryRule()
    {
        var unread = new OblivionPspZoneTextures(OblivionPspTextureChain.For(Zone, [Own(0, ZoneClut)],
            OblivionPspPersistentDictionaries.None("synthetic: no list"), null), static _ => ["Anti"]);
        var read = Resolver(Streams(Persistent("Body", 0, BodyClut, "warrior01")), null, Own(0, ZoneClut));

        var unresolved = unread.Resolve("warrior01");

        Assert.Equal(OblivionPspTextureOutcome.Unresolved, unresolved.Outcome);
        Assert.Null(unresolved.Texture);
        Assert.Equal("texture 'warrior01' is not in this zone's own dictionaries; only Anti (another entry; not used); " +
                     "this build's persistent streams are not read (the game also searches them)", unresolved.Problem);
        Assert.Equal(OblivionPspTextureOutcome.Bound, read.Resolve("warrior01").Outcome);
    }

    /// <summary>
    ///     A miss is the game's miss only in a complete chain: a listed stream missing from the pack, an own dictionary that
    ///     does not read and a raster whose name does not read each make it Unresolved (near miss: the complete chain's
    ///     Unbound); and a binding found past such a part carries a warning naming it (near miss: none in the complete
    ///     chain).
    /// </summary>
    [Fact]
    public void IncompleteChain_ReportsAMissUnresolved_AndWarnsALaterBinding()
    {
        var body = Persistent("Body", 0, BodyClut, "warrior01");
        var missing = new OblivionPspLiveDictionary(OblivionPspDictionaryRole.Persistent, "Quests", 1, -1, Guid.Empty,
            null, "the persistent stream Quests is not in the pack");
        var unreadOwn = new OblivionPspLiveDictionary(OblivionPspDictionaryRole.Zone, Zone, -1, 0, Guid.NewGuid(), null,
            "Glen's own dictionary 0 does not read: synthetic");
        var complete = Resolver(Streams(body), null, Own(0, ZoneClut));
        var withoutQuests = Resolver(Streams(body, missing), null, Own(0, ZoneClut));
        var withoutOwn = Resolver(Streams(body), null, unreadOwn);
        var unnamed = Resolver(Streams(Persistent("Body", 0, BodyClut, "warrior01", new string('x', 32))), null);

        Assert.Equal(OblivionPspTextureOutcome.Unbound, complete.Resolve("an_wall01").Outcome);
        var quests = withoutQuests.Resolve("an_wall01");
        Assert.Equal(OblivionPspTextureOutcome.Unresolved, quests.Outcome);
        Assert.Contains("but the chain is incomplete (the persistent stream Quests is not in the pack)", quests.Problem,
            StringComparison.Ordinal);
        Assert.Equal(OblivionPspTextureOutcome.Unresolved, withoutOwn.Resolve("an_wall01").Outcome);
        Assert.Equal(OblivionPspTextureOutcome.Unresolved, unnamed.Resolve("an_wall01").Outcome);

        Assert.Null(complete.Resolve("warrior01").Warning);
        var pastQuests = withoutQuests.Resolve("warrior01");
        Assert.Equal(OblivionPspTextureOutcome.Bound, pastQuests.Outcome);
        Assert.Contains("(the persistent stream Quests is not in the pack)", pastQuests.Warning, StringComparison.Ordinal);
        Assert.Contains("Glen's own dictionary 0 does not read", withoutOwn.Resolve("warrior01").Warning,
            StringComparison.Ordinal);
        Assert.Contains("raster 1 has no readable name", unnamed.Resolve("warrior01").Warning, StringComparison.Ordinal);
    }

    /// <summary>
    ///     The game has bound the walk's first match once its stream is read, so a first match that does not decode leaves
    ///     the material untextured (Undecodable) and the later copy is never taken. Near miss: that copy decodes and binds
    ///     where the undecodable one is absent.
    /// </summary>
    [Fact]
    public void UndecodableBinding_DoesNotFallThrough()
    {
        var restricted = new OblivionPspLiveDictionary(OblivionPspDictionaryRole.Persistent, "Body", 1, 0,
            Guid.NewGuid(), Read(RestrictedDictionary(BodyClut, "warrior01"), "Body"), null);
        var heads = Persistent("Heads", 0, HeadsClut, "warrior01");
        var textures = Resolver(Streams(heads, restricted), null);
        var alone = Resolver(Streams(heads), null);

        var warrior = textures.Resolve("warrior01");

        Assert.Equal(OblivionPspTextureOutcome.Undecodable, warrior.Outcome);
        Assert.Null(warrior.Texture);
        Assert.StartsWith("texture 'warrior01' does not decode: ", warrior.Problem, StringComparison.Ordinal);
        Assert.Equal(new OblivionPspTextureBinding(OblivionPspDictionaryRole.Persistent, "Body", 0, 0, 1),
            warrior.Binding);
        Assert.Equal(HeadsGreen, Green(alone.Resolve("warrior01")));
    }

    /// <summary>
    ///     The loose NAME.txd stands in for G, the oldest live dictionary, so a persistent stream binds a name both hold.
    ///     Near miss: the loose dictionary first (green 0x50), which binds only a name no stream holds.
    /// </summary>
    [Fact]
    public void LooseDictionary_ComesAfterThePersistentStreams()
    {
        var loose = OblivionPspLiveDictionary.Loose("Glen.txd", Read(Dictionary(LooseClut, "moss"), "Glen.txd"), null);
        var both = Resolver(Streams(Persistent("Body", 0, BodyClut, "moss")), loose);
        var looseOnly = Resolver(Streams(Persistent("Body", 0, BodyClut, "rock")), loose);

        var moss = both.Resolve("moss");
        var looseMoss = looseOnly.Resolve("moss");

        Assert.Equal(BodyGreen, Green(moss));
        Assert.NotEqual(LooseGreen, Green(moss));
        Assert.Equal(LooseGreen, Green(looseMoss));
        Assert.NotNull(looseMoss.Texture);
        Assert.Equal("Glen.txd", looseMoss.Texture.Source);
        Assert.NotNull(looseMoss.Binding);
        Assert.Equal(OblivionPspDictionaryRole.Loose, looseMoss.Binding.Role);
    }

    /// <summary>
    ///     re-14 (emulated in 2006-6-9): ZoneTXD's move into G (0xC9A80) takes the file's list from its head (its last stored
    ///     raster) and inserts each texture at G's head, so G walks the file's FIRST stored raster first: of 'rock' then
    ///     'ROCK' in a loose Glen.txd, 'rock' (raster 0, green 0x60) binds 'Rock'. Near miss, the same two rasters in a
    ///     persistent stream: the last stored binds there ('ROCK', raster 1, green 0x70), AddTexture inserting at the head.
    /// </summary>
    [Fact]
    public void LooseDictionary_WalksItsFirstStoredRasterFirst()
    {
        var rasters = ClutDictionary(("rock", FirstClut), ("ROCK", SecondClut));
        var loose = OblivionPspLiveDictionary.Loose("Glen.txd", Read(rasters, "Glen.txd"), null);
        var stream = new OblivionPspLiveDictionary(OblivionPspDictionaryRole.Persistent, "Body", 0, 0, Guid.NewGuid(),
            Read(rasters, "Body"), null);

        var inG = Resolver(Streams(), loose).Resolve("Rock");
        var inStream = Resolver(Streams(stream), null).Resolve("Rock");

        Assert.Equal(FirstGreen, Green(inG));
        Assert.NotEqual(SecondGreen, Green(inG));
        Assert.Equal(new OblivionPspTextureBinding(OblivionPspDictionaryRole.Loose, "Glen.txd", 0, 0, 1), inG.Binding);
        Assert.NotNull(inG.Texture);
        Assert.Equal("rock", inG.Texture.Name);
        Assert.Equal(SecondGreen, Green(inStream));
        Assert.Equal(new OblivionPspTextureBinding(OblivionPspDictionaryRole.Persistent, "Body", 0, 1, 1),
            inStream.Binding);
    }

    /// <summary>
    ///     A read chain whose G holds a ZoneTXD file describes G, the game's ZoneTXD dictionary, as searched on a fresh entry,
    ///     holding only that file, with its first stored raster first and what a zone-to-zone change would add (the textures
    ///     the previous zone left there). Near miss: the same chain without the loose entry says G holds nothing and never
    ///     speaks of a fresh entry.
    /// </summary>
    [Fact]
    public void ReadChain_DescribesGAsAFreshEntry()
    {
        var loose = OblivionPspLiveDictionary.Loose("Glen.txd", Read(Dictionary(LooseClut, "moss"), "Glen.txd"), null);
        var body = Persistent("Body", 0, BodyClut, "rock");

        var withG = OblivionPspTextureChain.For(Zone, [], Streams(body), loose).Describe();
        var withoutG = OblivionPspTextureChain.For(Zone, [], Streams(body), null).Describe();

        Assert.Contains("G is searched as on a fresh entry, holding only Glen.txd", withG, StringComparison.Ordinal);
        Assert.Contains("(in G, the game's ZoneTXD dictionary, the first stored)", withG, StringComparison.Ordinal);
        Assert.Contains("the ZoneTXD textures the previous zone left", withG, StringComparison.Ordinal);
        Assert.DoesNotContain("fresh entry", withoutG, StringComparison.Ordinal);
        Assert.Contains("G, the game's ZoneTXD dictionary, holds nothing", withoutG, StringComparison.Ordinal);
    }

    /// <summary>
    ///     The walk: the zone's own dictionaries last stored first, the streams in reverse load order, the loose entry
    ///     last; every match listed in that order. An own dictionary sharing its resource GUID with a persistent one (the
    ///     game's LoadAsset would reuse the older resource) makes the chain incomplete and warns a binding inside it; near
    ///     miss: distinct GUIDs leave the chain complete.
    /// </summary>
    [Fact]
    public void Walk_IsOwnLastStoredFirst_ThenStreamsNewestFirst_ThenLoose()
    {
        var loose = OblivionPspLiveDictionary.Loose("Glen.txd", Read(Dictionary(LooseClut, "c"), "Glen.txd"), null);
        var streams = Streams(Persistent("S0", 0, BodyClut, "b"), Persistent("S1", 1, BodyClut, "b"),
            Persistent("S2", 2, BodyClut, "b"));

        var chain = OblivionPspTextureChain.For(Zone, [Own(0, ZoneClut, "a"), Own(1, ZoneClut, "a")], streams, loose);

        Assert.Equal(new[] { (Zone, 1), (Zone, 0), ("S2", 0), ("S1", 0), ("S0", 0), ("Glen.txd", 0) },
            chain.NewestFirst.Select(static live => (live.EntryName, live.DictionaryOrdinal)));
        Assert.Equal(1, chain.Candidates("A")[0].Dictionary.DictionaryOrdinal);
        Assert.Equal(2, chain.Candidates("A").Count);
        Assert.Equal(NewestStreams, chain.Candidates("B").Select(static match => match.Dictionary.EntryName));
        Assert.Equal(NewestStreams, chain.PersistentStreams);
        Assert.True(chain.IsComplete);
        Assert.Null(chain.Reason);

        var shared = Persistent("S0", 0, BodyClut, "b");
        var twin = new OblivionPspLiveDictionary(OblivionPspDictionaryRole.Zone, Zone, -1, 0, shared.ResourceGuid,
            shared.Dictionary, null);
        var sharing = OblivionPspTextureChain.For(Zone, [twin], Streams(shared), null);
        var distinct = OblivionPspTextureChain.For(Zone, [Own(0, BodyClut, "b")], Streams(shared), null);

        Assert.False(sharing.IsComplete);
        Assert.Contains("shares its resource GUID", sharing.Reason, StringComparison.Ordinal);
        Assert.NotNull(sharing.Candidates("b")[0].UnreadBefore);
        Assert.True(distinct.IsComplete);
    }

    /// <summary>A pack whose streams are not read is not read and not complete, and says why.</summary>
    [Fact]
    public void None_IsNeitherReadNorComplete()
    {
        var none = OblivionPspPersistentDictionaries.None("synthetic: no list", "abc");
        var chain = OblivionPspTextureChain.For(Zone, [Own(0, ZoneClut, "a")], none, null);

        Assert.False(none.IsRead);
        Assert.False(none.IsComplete);
        Assert.False(chain.IsRead);
        Assert.False(chain.IsComplete);
        Assert.Equal("synthetic: no list", chain.Reason);
        Assert.Equal("abc", none.PackDirectorySha256);
        Assert.Empty(chain.PersistentStreams);
        Assert.StartsWith("the zone's own dictionaries, then the loose NAME.txd", chain.Describe(), StringComparison.Ordinal);
    }

    private static OblivionPspZoneTextures Resolver(OblivionPspPersistentDictionaries persistent,
        OblivionPspLiveDictionary? loose, params OblivionPspLiveDictionary[] own)
    {
        return new OblivionPspZoneTextures(OblivionPspTextureChain.For(Zone, own, persistent, loose), static _ => []);
    }

    private static OblivionPspPersistentDictionaries Streams(params OblivionPspLiveDictionary[] loadOrder)
    {
        var names = loadOrder.Select(static live => live.EntryName).Distinct(StringComparer.Ordinal).ToArray();
        var list = new OblivionPspPersistentStreamList("synthetic", "synthetic", names, "PSP_GAME/SYSDIR/EBOOT.BIN",
            string.Empty, "a synthetic list");
        return OblivionPspPersistentDictionaries.From(list, loadOrder, []);
    }

    private static OblivionPspLiveDictionary Persistent(string stream, int ordinal, uint clut, params string[] names)
    {
        return new OblivionPspLiveDictionary(OblivionPspDictionaryRole.Persistent, stream, ordinal, 0, Guid.NewGuid(),
            Read(Dictionary(clut, names), stream), null);
    }

    private static OblivionPspLiveDictionary Own(int ordinal, uint clut, params string[] names)
    {
        return new OblivionPspLiveDictionary(OblivionPspDictionaryRole.Zone, Zone, -1, ordinal, Guid.NewGuid(),
            Read(Dictionary(clut, names), Zone), null);
    }

    private static RwPspTextureDictionary Read(byte[] bytes, string entry)
    {
        var origin = new RwPspTextureDictionaryOrigin("test", 0, entry, 0, bytes.Length, 0, 0, entry);
        var dictionary = RwPspTextureDictionaryReader.TryRead(bytes, origin, bytes.Length, out var error);
        Assert.Null(error);
        Assert.NotNull(dictionary);
        return dictionary;
    }

    /// <summary>
    ///     A dictionary of the fixtures' rasters whose ROOT library word is not the observed 0x1C020065: the reader keeps its
    ///     names and refuses its pixels.
    /// </summary>
    private static byte[] RestrictedDictionary(uint clut, params string[] names)
    {
        var natives = names.Select(name => Parent(0x0015, Chunk(0x0001, Raster(name, clut)), Chunk(0x0003, [])));
        var children = new[] { Chunk(0x0001, U32((9u << 16) | (uint)names.Length)) }.Concat(natives)
            .Append(Chunk(0x0003, [])).ToArray();
        return Chunk(0x0016, Concat(children), 0x1C020064);
    }

    /// <summary>The green byte of a bound texture's first texel (index 0 of its CLUT).</summary>
    private static byte Green(OblivionPspMaterialTexture resolution)
    {
        var texture = resolution.Texture;
        Assert.NotNull(texture);
        return texture.Rgba[1];
    }
}
