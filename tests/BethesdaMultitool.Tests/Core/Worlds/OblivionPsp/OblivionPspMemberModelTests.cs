using System.Globalization;
using System.Numerics;
using BethesdaMultitool.Core.Worlds.OblivionPsp;
using Slfx77.Multitool.Core.Localization;
using Slfx77.Multitool.Core.Models;
using Xunit;
using static BethesdaMultitool.Tests.Core.Formats.Travels.OblivionPspFixtures;
using static BethesdaMultitool.Tests.Core.Worlds.OblivionPsp.OblivionPspPlacedObjectsTestData;

namespace BethesdaMultitool.Tests.Core.Worlds.OblivionPsp;

/// <summary>
///     One model of a GR.ARC member read alone (<see cref="OblivionPspMemberModel" />) and its texture context
///     (<see cref="OblivionPspMemberTextureContext" />), on synthetic packs written by <c>OblivionPspFixtures</c> and
///     <see cref="OblivionPspPlacedObjectsTestData" /> (no production writer): the zone path's emission at the identity, the
///     member texture context by family, the member miss texts, the note, the rows and the bounds. Each test names the
///     wrong implementation it catches.
/// </summary>
/// <remarks>
///     <para>
///         The member "Box" (no registry entry is a zone): resources 0 a texture dictionary holding <c>crate</c>, 1 the
///         CLUMP "Crate" (the crate clump by default: root frame translated (0, 5, 0), its atomic on frame 1 at (1, 0, 0),
///         material <c>CRATE</c>), 2 an RWS (the effect stream: group start, a PI dictionary naming <c>glow</c>, the CLUMP
///         <c>fx</c> with an additive atomic and an emitter, group end); one <c>CStaticObject</c> "chest" attaching the RWS.
///     </para>
///     <para>
///         The member "Global", a persistent stream in the tests' own one-row table: one texture dictionary holding
///         <c>glow</c>. The table's row is keyed by the written pack's own directory SHA-256, so the pack is recognized.
///     </para>
/// </remarks>
public sealed class OblivionPspMemberModelTests
{
    private const string NotLive =
        "which dictionaries are live when the game reads this stream is not read, so the game may bind it; ";

    private const string NotLoaded = ", which this model's context does not load (not used)";

    private const string PlacementAndRows =
        "Placed at the identity with the clump's root frame matrix discarded, as the game's attaches that place or " +
        "hold a model do; in play a held model's root frame then follows its holder's bone and the character's " +
        "frame each update, which this view does not apply (both read in the 2007-1-31 program). Rows that say " +
        "'placed' count this model's atomics as the zone path counts a placement's; nobody placed this model.";

    private const string PersistentRule =
        "(load index 0 of 1): a material binds once, at its stream read, through the dictionaries live then. ";

    private const string OtherFamily =
        ". The member's own dictionaries, then every persistent stream (all are loaded at boot, before this " +
        "stream). Class streams are loaded by game code at run time (read in the 2007-1-31 program, where the " +
        "inventory paper doll's CEnemyBehaviourLoot.PaperDoll is one such load); one loaded during a zone may also " +
        "see that zone's dictionaries and other class streams still live, before the persistent ones (Inferred), " +
        "and BMT searches neither, nor UI streams. ";

    private const string UnlitLamp =
        "This model is in no world, so its 1 atomic(s) whose geometry carries 0x20 are drawn unlit (material " +
        "color times prelit), as the game draws such a geometry with no world light. Read in the 2007-1-31 " +
        "program: the game lights such a geometry only with the world of the camera being drawn (its global " +
        "lights whose flags carry 1, its local lights through the sectors the model was added to); a model worn or " +
        "held in play is lit by its zone's world, and the inventory paper doll (CEnemyBehaviourLoot.PaperDoll, " +
        "spawned while the menu is open) by the zone's lights plus an added ambient of (0.75, 0.75, 0.75). This " +
        "view applies neither.";

    private const string CloneOrder =
        "The atomics are drawn in clump (stream) order, the order of a clone: every model the game shows is a " +
        "clone (the inventory paper doll's body Inferred). It draws a clump straight from its stream, which " +
        "walks the reverse order, only for a character's offscreen shadow; a CZone would add a clump it " +
        "attaches the same way, and none attaches one in the six retail packs (measured). Read in the " +
        "2007-1-31 program, which holds no indirect reference to these draws; an atomic drawn alone, outside " +
        "a clump draw, is not checked.";

    private static readonly Guid BoxDictionaryGuid = new("70000000-0000-0000-0000-000000000001");

    private static readonly Guid BoxCrateGuid = new("70000000-0000-0000-0000-000000000002");

    private static readonly Guid BoxFxGuid = new("70000000-0000-0000-0000-000000000003");

    private static readonly Guid BoxChestGuid = new("70000000-0000-0000-0000-000000000004");

    private static readonly Guid GlobalDictionaryGuid = new("70000000-0000-0000-0000-000000000005");

    private static readonly Guid SecondDictionaryGuid = new("70000000-0000-0000-0000-000000000006");

    private static readonly Guid ModelGuid = new("70000000-0000-0000-0000-000000000007");

    private static readonly Guid LateDictionaryGuid = new("70000000-0000-0000-0000-000000000008");

    private static readonly byte[] ParamSfo = [0x00, 0x50, 0x53, 0x46];

    private static readonly string[] NoHolders = [];

    private static readonly string[] TwoHolders = ["A", "B"];

    private static readonly string[] LateHolder = ["Late"];

    private static readonly string[] ManyHolders = Enumerable.Range(0, 300)
        .Select(static index => "Holder" + index.ToString("D3", CultureInfo.InvariantCulture)).ToArray();

    private static readonly string[] LongHolders = Enumerable.Range(0, 300)
        .Select(static index => new string('h', 400) + index.ToString("D3", CultureInfo.InvariantCulture)).ToArray();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>
    ///     The crate read alone is the zone path's emission at the identity: the format, the document named by the label,
    ///     the root node "Crate" at the IDENTITY (its stored root translation (0, 5, 0) discarded as the placing attach
    ///     discards it), its one atomic "Crate atomic 0" at Lc = (1, 0, 0), one mesh of one primitive of the quad's 2
    ///     triangles, the material <c>CRATE</c> textured with Box's own raster <c>crate</c>; one drawn atomic, so no
    ///     clone-order row. Catches: the clump root's stored matrix kept (the atomic at (1, 5, 0)); a clone-order row on
    ///     every document; the texture bound anywhere but the member's own dictionary.
    /// </summary>
    [Fact]
    public void Crate_IsTheZonePathsEmissionAtTheIdentity()
    {
        using var tree = Tree(("Box", Box(CrateClump())), ("Global", Global()));
        using var install = OblivionPspWorldInstall.Open(tree.Root);
        var persistent = Persistent(install, "Global");

        var read = Build(install, persistent, "Box", 1, null);

        var model = read.Document;
        Assert.Equal(OblivionPspMemberModel.FormatId, model.SourceFormat);
        Assert.Equal("Crate", model.Name);
        Assert.Equal(2, model.Nodes.Count);
        Assert.Equal(("Crate", Matrix4x4.Identity), (model.Nodes[0].Name, model.Nodes[0].LocalTransform));
        Assert.Equal("Crate atomic 0", model.Nodes[1].Name);
        Assert.Equal(Matrix4x4.CreateTranslation(CrateAtomicTranslation), model.Nodes[1].LocalTransform);
        Assert.NotEqual(Matrix4x4.CreateTranslation(CrateAtomicTranslation + CrateRootTranslation),
            model.Nodes[1].LocalTransform);
        var mesh = Assert.Single(model.Meshes);
        var primitive = Assert.Single(mesh.Primitives);
        Assert.Equal(6, primitive.Indices.Count);
        var material = model.Materials[Assert.NotNull(primitive.MaterialIndex)];
        Assert.Equal("CRATE", material.Name);
        Assert.Equal("crate", model.Images[Assert.NotNull(material.Texture).ImageIndex].Name);
        var texture = Assert.Single(Assert.Single(read.Atomics).Materials).Texture;
        Assert.NotNull(texture);
        Assert.Equal(OblivionPspTextureOutcome.Bound, texture.Outcome);
        Assert.NotNull(texture.Binding);
        Assert.Equal((OblivionPspDictionaryRole.Zone, "Box"), (texture.Binding.Role, texture.Binding.EntryName));
        Assert.DoesNotContain(model.Diagnostics,
            static diagnostic => diagnostic.Code == OblivionPspMemberModel.CloneOrderCode);
        Assert.Equal(install.PackPath + "|Box|resource 1", model.SourceIdentity);
    }

    /// <summary>
    ///     The effect RWS read alone: its first CLUMP, two nodes (the root and the additive atomic; the emitter gets none);
    ///     the additive atomic (0xA06 (1, 2), table entry 2 of the standard rule) is Additive; <c>glow</c> binds the
    ///     persistent stream Global's raster, never the RWS's own PI dictionary; the zone path's rows count one emitter and
    ///     one additive atomic. Catches: the emitter drawn; the PI dictionary searched; the persistent tail left out of an
    ///     Other member's context.
    /// </summary>
    [Fact]
    public void Fx_EmitterDrawsNoMesh_AdditiveIsAdditive()
    {
        using var tree = Tree(("Box", Box(CrateClump())), ("Global", Global()));
        using var install = OblivionPspWorldInstall.Open(tree.Root);
        var persistent = Persistent(install, "Global");

        var read = Build(install, persistent, "Box", 2, null);

        var model = read.Document;
        Assert.Equal(2, model.Nodes.Count);
        var primitive = Assert.Single(Assert.Single(model.Meshes).Primitives);
        Assert.Equal(SceneAlphaMode.Additive, model.Materials[Assert.NotNull(primitive.MaterialIndex)].AlphaMode);
        var glow = read.Atomics[0].Materials[0].Texture;
        Assert.NotNull(glow);
        Assert.Equal(OblivionPspTextureOutcome.Bound, glow.Outcome);
        Assert.NotNull(glow.Binding);
        Assert.Equal((OblivionPspDictionaryRole.Persistent, "Global"), (glow.Binding.Role, glow.Binding.EntryName));
        Assert.True(read.Textures.Chain.IsComplete);
        Assert.Null(glow.Warning);
        var texts = Texts(model);
        Assert.StartsWith("1 particle-emitter atomic(s)", TextOf(texts, OblivionPspPlacedObjectModel.EmittersCode),
            StringComparison.Ordinal);
        Assert.StartsWith("1 placed atomic(s) blend additively",
            TextOf(texts, OblivionPspPlacedObjectModel.AdditiveCode), StringComparison.Ordinal);
    }

    /// <summary>
    ///     The cross-path control (design review F18): the crate of the zone Props placed by the zone path as the chest's
    ///     placement part (<see cref="OblivionPspZoneModelParts.TryGetModel" />) and the same resource read alone as a member
    ///     model give the same root at the identity, the same child transform, the same vertex and index streams, the same
    ///     material and the same encoded image, compared field by field (never as serialized documents). Catches: a member
    ///     path whose emission differs from the zone path's part for the same clump (a kept root matrix, another texture
    ///     context, another material rule). It cannot see a change both paths share: the zone controls pin the absolute
    ///     values.
    /// </summary>
    [Fact]
    public async Task MemberCrate_EqualsTheZonePlacementPart()
    {
        using var tree = CreateInstall();
        await using var source = OblivionPspWorldSource.Open(tree.Root);
        var catalog = await source.LoadCatalogAsync(Token);
        Assert.True(catalog.TryGetEntry(OblivionPspWorldIds.ZonePrefix + "props", out var zoneEntry));
        var parts = await source.LoadPartsAsync(zoneEntry, Token);
        Assert.NotNull(parts);
        Assert.True(parts.TryGetModel(parts.Instances[0].ModelKey, out var part));
        using var install = OblivionPspWorldInstall.Open(tree.Root);
        var persistent = OblivionPspPersistentDictionaries.Read(install, OblivionPspPersistentStreamTable.Retail, Token);
        var entry = install.Archive.Find("Props");
        Assert.NotNull(entry);
        var bytes = install.Read(entry);
        var members = OblivionPspMemberCatalog.TryRead("Props", bytes, out var error);
        Assert.True(members is not null, error);
        var crate = Assert.Single(members.Models, static candidate => candidate.Wrapper.Guid == CrateGuid);

        var read = OblivionPspMemberModel.Build(install, entry, bytes, members, crate, persistent, null, Token);

        Assert.Equal(OblivionPspMemberFamily.Zone, read.Textures.Family);
        var member = read.Document;
        var partRoot = part.Nodes[Assert.Single(part.Scenes[part.DefaultSceneIndex].RootNodeIndices)];
        var memberRoot = member.Nodes[Assert.Single(member.Scenes[member.DefaultSceneIndex].RootNodeIndices)];
        Assert.Equal(Matrix4x4.Identity, partRoot.LocalTransform);
        Assert.Equal(Matrix4x4.Identity, memberRoot.LocalTransform);
        Assert.Equal(partRoot.Children.Count, memberRoot.Children.Count);
        Assert.Single(memberRoot.Children);
        var partNode = part.Nodes[partRoot.Children[0]];
        var memberNode = member.Nodes[memberRoot.Children[0]];
        Assert.Equal(partNode.LocalTransform, memberNode.LocalTransform);
        var a = part.Meshes[Assert.NotNull(partNode.MeshIndex)].Primitives;
        var b = member.Meshes[Assert.NotNull(memberNode.MeshIndex)].Primitives;
        Assert.Equal(a.Count, b.Count);
        for (var index = 0; index < a.Count; index++)
        {
            Assert.Equal(a[index].Vertices, b[index].Vertices);
            Assert.Equal(a[index].Indices, b[index].Indices);
            var left = part.Materials[Assert.NotNull(a[index].MaterialIndex)];
            var right = member.Materials[Assert.NotNull(b[index].MaterialIndex)];
            Assert.Equal((left.Name, left.BaseColor, left.AlphaMode, left.AlphaCutoff, left.DoubleSided, left.Unlit),
                (right.Name, right.BaseColor, right.AlphaMode, right.AlphaCutoff, right.DoubleSided, right.Unlit));
            var leftTexture = Assert.NotNull(left.Texture);
            var rightTexture = Assert.NotNull(right.Texture);
            Assert.Equal(part.Images[leftTexture.ImageIndex].CopyContent(),
                member.Images[rightTexture.ImageIndex].CopyContent());
            Assert.Equal(part.Samplers[leftTexture.SamplerIndex], member.Samplers[rightTexture.SamplerIndex]);
        }
    }

    /// <summary>
    ///     A name no searched dictionary holds, in an Other member of a recognized pack with a complete chain, is
    ///     Unresolved (a warning), worded for the member: what was searched (its own and the persistent stream Global), that
    ///     which streams are live is not read, and that no other entry holds it. Catches: the zone context (Unbound, an
    ///     information row saying "untextured, as the game draws it").
    /// </summary>
    [Fact]
    public void MemberMiss_IsUnresolvedNotUnbound()
    {
        using var tree = Tree(("Box", Box(NamedClump("nowhere"))), ("Global", Global()));
        using var install = OblivionPspWorldInstall.Open(tree.Root);
        var persistent = Persistent(install, "Global");

        var read = Build(install, persistent, "Box", 1, static _ => NoHolders);

        var texture = Miss(read);
        Assert.Equal(OblivionPspTextureOutcome.Unresolved, texture.Outcome);
        Assert.Equal("texture 'nowhere' is in no dictionary BMT searches for this member (its own and the persistent " +
                     "stream Global); " + NotLive + "no other entry holds it", texture.Problem);
        Assert.Equal(OblivionPspMemberModel.TextureContextCode, read.Document.Diagnostics[0].Code);
        Assert.Contains(read.Document.Diagnostics, static diagnostic =>
            diagnostic.Code == OblivionPspPlacedObjectModel.TextureUnresolvedCode &&
            diagnostic.Severity == SceneDiagnosticSeverity.Warning);
        Assert.DoesNotContain(read.Document.Diagnostics,
            static diagnostic => diagnostic.Code == OblivionPspPlacedObjectModel.TextureUnboundCode);
    }

    /// <summary>
    ///     A zone member's model read alone resolves in the member context too (design review F2): the same miss is
    ///     Unresolved with the member wording. Catches: a zone member read in the zone context (Unbound), which the
    ///     measurement behind Unbound does not cover for a model read alone.
    /// </summary>
    [Fact]
    public void ZoneMemberMiss_IsUnresolvedToo()
    {
        using var tree = Tree(("Room", Room(NamedClump("nowhere"))), ("Global", Global()));
        using var install = OblivionPspWorldInstall.Open(tree.Root);
        var persistent = Persistent(install, "Global");

        var read = Build(install, persistent, "Room", 1, static _ => NoHolders);

        Assert.Equal(OblivionPspMemberFamily.Zone, read.Textures.Family);
        var texture = Miss(read);
        Assert.Equal(OblivionPspTextureOutcome.Unresolved, texture.Outcome);
        Assert.Contains("this member", texture.Problem, StringComparison.Ordinal);
    }

    /// <summary>
    ///     A zone member binds as the zone path's chain does: its own dictionary first (<c>crate</c>), then the persistent
    ///     tail (<c>glow</c>, held only by Global), then its loose <c>Room.txd</c> as G (<c>moss</c>, held only there).
    ///     The discriminating case for the retail cross-path comparison (ADDENDUM section 5 point 2). Catches: a member
    ///     context that leaves out the loose dictionary (moss Unresolved) or the persistent tail (glow Unresolved).
    /// </summary>
    [Fact]
    public void ZoneMember_BindsAsTheZonePathDoes()
    {
        using var tree = Tree(("Global", Global()), ("Room", Room(NamedClump("crate", "glow", "moss"))),
            ("Room.txd", Dictionary(OblivionPspWorldTestData.Clut, "moss")));
        using var install = OblivionPspWorldInstall.Open(tree.Root);
        var persistent = Persistent(install, "Global");

        var read = Build(install, persistent, "Room", 1, null);

        Assert.True(read.Textures.Chain.IsComplete);
        Assert.Equal(3, read.Atomics.Count);
        Assert.Equal((OblivionPspDictionaryRole.Zone, "Room"), Bound(read, 0));
        Assert.Equal((OblivionPspDictionaryRole.Persistent, "Global"), Bound(read, 1));
        Assert.Equal((OblivionPspDictionaryRole.Loose, "Room.txd"), Bound(read, 2));
        Assert.Contains("the zone path's chain", read.Textures.Note, StringComparison.Ordinal);
    }

    /// <summary>
    ///     A persistent stream that stores its dictionary BEFORE its clump binds the name in its own dictionary, and its
    ///     chain is complete: its own dictionaries stored before the model, then only the streams loaded before it (none
    ///     here), so its own dictionary is searched once. Catches: the own dictionaries with the WHOLE persistent tail, where
    ///     the stream's own dictionary is also a persistent one sharing its resource GUID (an incomplete chain).
    /// </summary>
    [Fact]
    public void PersistentMember_SearchesItsDictionariesOnce()
    {
        using var tree = Tree(("Global", Concat(Global(), Model(NamedClump("glow")))));
        using var install = OblivionPspWorldInstall.Open(tree.Root);
        var persistent = Persistent(install, "Global");

        var read = Build(install, persistent, "Global", 1, null);

        Assert.Equal((OblivionPspMemberFamily.PersistentStream, 0), (read.Textures.Family, read.Textures.LoadIndex));
        Assert.True(read.Textures.Chain.IsComplete);
        Assert.Equal((OblivionPspDictionaryRole.Zone, "Global"), Bound(read, 0));
        Assert.Null(read.Atomics[0].Materials[0].Texture!.Warning);
    }

    /// <summary>
    ///     With the load order Global then Late, a clump of Global naming <c>glow</c>, which only Late holds, is Unresolved
    ///     (Late is not loaded when Global's stream is read) and the text names Late as a holder not loaded; the same clump in
    ///     an Other member binds Late's raster (every persistent stream is loaded before it). Catches: the whole persistent
    ///     tail for a persistent member (design review F1), which would bind Late's raster.
    /// </summary>
    [Fact]
    public void PersistentMember_LaterStreamsAreNotSearched()
    {
        using var tree = Tree(
            ("Global", Concat(Resource(string.Empty, GlobalDictionaryGuid, "rwID_TEXDICTIONARY", @"z:\g\g.txd",
                Dictionary(OblivionPspWorldTestData.Clut, "other")), Model(NamedClump("glow")))),
            ("Late", Resource(string.Empty, LateDictionaryGuid, "rwID_TEXDICTIONARY", @"z:\late\late.txd",
                Dictionary(OblivionPspWorldTestData.Clut, "glow"))),
            ("Box", Box(NamedClump("glow"))));
        using var install = OblivionPspWorldInstall.Open(tree.Root);
        var persistent = Persistent(install, "Global", "Late");

        var early = Build(install, persistent, "Global", 1, static _ => LateHolder);
        var other = Build(install, persistent, "Box", 1, null);

        Assert.Equal((OblivionPspMemberFamily.PersistentStream, 0), (early.Textures.Family, early.Textures.LoadIndex));
        var miss = Miss(early);
        Assert.Equal(OblivionPspTextureOutcome.Unresolved, miss.Outcome);
        Assert.EndsWith("held by Late" + NotLoaded, miss.Problem, StringComparison.Ordinal);
        Assert.Equal(OblivionPspMemberFamily.Other, other.Textures.Family);
        Assert.Equal((OblivionPspDictionaryRole.Persistent, "Late"), Bound(other, 0));
    }

    /// <summary>
    ///     A persistent stream that stores its clump (ordinal 0) BEFORE the dictionary holding its name (ordinal 1) leaves
    ///     the name Unresolved: a dictionary stored after the model is taken as not yet created (approximation A8), and no
    ///     stream is loaded before it, so nothing is searched. Catches: no ordinal filter (the name would bind).
    /// </summary>
    [Fact]
    public void PersistentMember_DictionaryStoredAfterIsNotSearched()
    {
        using var tree = Tree(("Global", Concat(Model(NamedClump("glow")), Global())));
        using var install = OblivionPspWorldInstall.Open(tree.Root);
        var persistent = Persistent(install, "Global");

        var read = Build(install, persistent, "Global", 0, null);

        var miss = Miss(read);
        Assert.Equal(OblivionPspTextureOutcome.Unresolved, miss.Outcome);
        Assert.StartsWith("texture 'glow' is in no dictionary BMT searches for this member (nothing); ", miss.Problem,
            StringComparison.Ordinal);
        Assert.Empty(read.Textures.Chain.NewestFirst);
    }

    /// <summary>
    ///     A pack outside the persistent stream table (the written pack under the retail table) does not read the persistent
    ///     streams: the third member text says so. Catches: an unknown pack treated as read (the first text, "is in no
    ///     dictionary BMT searches").
    /// </summary>
    [Fact]
    public void UnrecognizedPack_SaysThePersistentStreamsAreUnread()
    {
        using var tree = Tree(("Box", Box(NamedClump("nowhere"))), ("Global", Global()));
        using var install = OblivionPspWorldInstall.Open(tree.Root);
        var persistent = OblivionPspPersistentDictionaries.Read(install, OblivionPspPersistentStreamTable.Retail, Token);

        var read = Build(install, persistent, "Box", 1, static _ => NoHolders);

        var miss = Miss(read);
        Assert.Equal(OblivionPspTextureOutcome.Unresolved, miss.Outcome);
        Assert.Equal("texture 'nowhere' is not in this member's own dictionaries; this build's persistent streams are " +
                     "not read (the game also searches them); no other entry holds it", miss.Problem);
    }

    /// <summary>
    ///     An own dictionary that does not read (a truncated payload) makes the chain incomplete, and the miss says so with
    ///     the reason naming that dictionary. Catches: the complete chain's text for an incomplete chain.
    /// </summary>
    [Fact]
    public void IncompleteChain_SaysSo()
    {
        var truncated = Dictionary(OblivionPspWorldTestData.Clut, "x")[..30];
        var member = Concat(
            Resource(string.Empty, BoxDictionaryGuid, "rwID_TEXDICTIONARY", @"z:\box\box.txd",
                Dictionary(OblivionPspWorldTestData.Clut, "crate")),
            Resource(string.Empty, SecondDictionaryGuid, "rwID_TEXDICTIONARY", @"z:\box\cut.txd", truncated),
            Model(NamedClump("nowhere")));
        using var tree = Tree(("Box", member), ("Global", Global()));
        using var install = OblivionPspWorldInstall.Open(tree.Root);
        var persistent = Persistent(install, "Global");

        var read = Build(install, persistent, "Box", 2, static _ => NoHolders);

        Assert.False(read.Textures.Chain.IsComplete);
        var miss = Miss(read);
        Assert.Equal(OblivionPspTextureOutcome.Unresolved, miss.Outcome);
        Assert.Contains(", and the chain is incomplete (Box's own dictionary 1 does not read: ", miss.Problem,
            StringComparison.Ordinal);
        Assert.EndsWith(NotLive + "no other entry holds it", miss.Problem, StringComparison.Ordinal);
    }

    /// <summary>
    ///     The holders: 300 names list the first 8 and "; and 292 more", the whole text within the export's 2,048
    ///     characters; two names "held by A, B" and that the context does not load them; no index (null) says other entries
    ///     are not searched; eight names of 403 characters (3,224 together) give a text cut to exactly 2,048 characters
    ///     ending "..."; a text of exactly 2,048 characters is left whole, one of 2,049 is cut to 2,048. Catches: an unbounded
    ///     holder list; holders bounded in count but not in characters; a cut at 2,048 (less-than for at-most); one text
    ///     for "not searched" and "no other entry".
    /// </summary>
    [Fact]
    public void Holders_AreBoundedAndNamed()
    {
        using var tree = Tree(("Box", Box(NamedClump("nowhere"))), ("Global", Global()));
        using var install = OblivionPspWorldInstall.Open(tree.Root);
        var persistent = Persistent(install, "Global");

        var many = Miss(Build(install, persistent, "Box", 1, static _ => ManyHolders)).Problem;
        var two = Miss(Build(install, persistent, "Box", 1, static _ => TwoHolders)).Problem;
        var none = Miss(Build(install, persistent, "Box", 1, null)).Problem;

        Assert.NotNull(many);
        Assert.EndsWith("held by Holder000, Holder001, Holder002, Holder003, Holder004, Holder005, Holder006, " +
                        "Holder007" + NotLoaded + "; and 292 more", many, StringComparison.Ordinal);
        Assert.True(many.Length <= 2048, many.Length.ToString(CultureInfo.InvariantCulture));
        Assert.EndsWith("held by A, B" + NotLoaded, two, StringComparison.Ordinal);
        Assert.EndsWith(NotLive + "other entries are not searched here", none, StringComparison.Ordinal);
        var longest = Miss(Build(install, persistent, "Box", 1, static _ => LongHolders)).Problem;
        Assert.NotNull(longest);
        Assert.Equal(2048, longest.Length);
        Assert.EndsWith("...", longest, StringComparison.Ordinal);
        var prefix = "texture 'nowhere' is in no dictionary BMT searches for this member (its own and the persistent " +
                     "stream Global); " + NotLive + "held by ";
        string[] exact = [new string('e', 2048 - prefix.Length - NotLoaded.Length)];
        string[] over = [new string('e', 2049 - prefix.Length - NotLoaded.Length)];
        var whole = Miss(Build(install, persistent, "Box", 1, _ => exact)).Problem;
        var cut = Miss(Build(install, persistent, "Box", 1, _ => over)).Problem;
        Assert.Equal(prefix + exact[0] + NotLoaded, whole);
        Assert.NotNull(cut);
        Assert.Equal(2048, cut.Length);
        Assert.EndsWith("...", cut, StringComparison.Ordinal);
    }

    /// <summary>
    ///     A zone member of a pack outside the table whose pack holds its loose NAME.txd: the third member text names the
    ///     loose entry too, and the note takes the zone sentence for such a pack. Catches: the loose entry searched and
    ///     not named; the non-zone sentence ("only the member's own dictionaries") for a zone.
    /// </summary>
    [Fact]
    public void UnrecognizedPack_ZoneMemberNamesItsLooseDictionary()
    {
        using var tree = Tree(("Room", Room(NamedClump("nowhere"))),
            ("Room.txd", Dictionary(OblivionPspWorldTestData.Clut, "moss")));
        using var install = OblivionPspWorldInstall.Open(tree.Root);
        var persistent = OblivionPspPersistentDictionaries.Read(install, OblivionPspPersistentStreamTable.Retail, Token);

        var read = Build(install, persistent, "Room", 1, static _ => NoHolders);

        Assert.Equal("texture 'nowhere' is not in this member's own dictionaries or the loose Room.txd; this build's " +
                     "persistent streams are not read (the game also searches them); no other entry holds it",
            Miss(read).Problem);
        Assert.Contains("the zone's own dictionaries and its loose NAME.txd as G only", read.Textures.Note,
            StringComparison.Ordinal);
    }

    /// <summary>
    ///     The texture-context row: one information row per document, built from the chain's summary in member words, within
    ///     1,500 characters with 300 own dictionaries (12 listed, then "and 288 more"), naming the family and saying that
    ///     nobody placed the model. Catches: the zone chain's Describe() reused (it speaks of zones released and purged); an
    ///     unbounded dictionary list; a row per atomic.
    /// </summary>
    [Fact]
    public void Note_IsBoundedAndWorded()
    {
        var parts = new List<byte[]>();
        for (var index = 0; index < 300; index++)
        {
            parts.Add(Resource(string.Empty, Guid.NewGuid(), "rwID_TEXDICTIONARY", @"z:\many\d.txd",
                Dictionary(OblivionPspWorldTestData.Clut, "d" + index.ToString(CultureInfo.InvariantCulture))));
        }

        parts.Add(Model(NamedClump("d0")));
        using var tree = Tree(("Many", Concat(parts.ToArray())));
        using var install = OblivionPspWorldInstall.Open(tree.Root);
        var persistent = OblivionPspPersistentDictionaries.None("the tests' pack is in no table");

        var read = Build(install, persistent, "Many", 300, null);

        var note = TextOf(Texts(read.Document), OblivionPspMemberModel.TextureContextCode);
        Assert.Equal(SceneDiagnosticSeverity.Information, read.Document.Diagnostics
            .Single(static diagnostic => diagnostic.Code == OblivionPspMemberModel.TextureContextCode).Severity);
        Assert.True(note.Length <= OblivionPspMemberTextureContext.MaximumNoteCharacters,
            note.Length.ToString(CultureInfo.InvariantCulture));
        Assert.StartsWith("Texture context (Assumed): ", note, StringComparison.Ordinal);
        Assert.Contains("family Other", note, StringComparison.Ordinal);
        Assert.Contains(", and 288 more", note, StringComparison.Ordinal);
        Assert.Contains("nobody placed this model", note, StringComparison.Ordinal);
        Assert.Equal(read.Textures.Note, note);
        Assert.DoesNotContain("released and purged", note, StringComparison.Ordinal);
    }

    /// <summary>
    ///     The longest family text, an Other member of a recognized pack, with 300 own dictionaries: the note stays within
    ///     1,500 characters, lists 12 of the 301 searched dictionaries ("and 289 more") and ends with the whole Other,
    ///     placement and rows sentences. Catches: a family text so long that the note is cut (it would end "...") or lists
    ///     fewer dictionaries; the Other family labeled Read or Assumed in a recognized pack.
    /// </summary>
    [Fact]
    public void Note_OtherFamilyOfARecognizedPack_IsBoundedAndWhole()
    {
        var parts = new List<byte[]>();
        for (var index = 0; index < 300; index++)
        {
            parts.Add(Resource(string.Empty, Guid.NewGuid(), "rwID_TEXDICTIONARY", @"z:\many\d.txd",
                Dictionary(OblivionPspWorldTestData.Clut, "d" + index.ToString(CultureInfo.InvariantCulture))));
        }

        parts.Add(Model(NamedClump("d0")));
        using var tree = Tree(("Many", Concat(parts.ToArray())), ("Global", Global()));
        using var install = OblivionPspWorldInstall.Open(tree.Root);
        var persistent = PersistentAs(install, "2007-1-31", "Global");

        var note = Build(install, persistent, "Many", 300, null).Textures.Note;

        Assert.True(note.Length <= OblivionPspMemberTextureContext.MaximumNoteCharacters,
            note.Length.ToString(CultureInfo.InvariantCulture));
        Assert.StartsWith("Texture context (Inferred): model Many/0300.clump of the member Many, family Other. ", note,
            StringComparison.Ordinal);
        Assert.Contains(", and 289 more" + OtherFamily, note, StringComparison.Ordinal);
        Assert.EndsWith(OtherFamily + PlacementAndRows, note, StringComparison.Ordinal);
    }

    /// <summary>
    ///     A persistent stream's note is labeled Read, and names the build, in the three builds whose program's stream read
    ///     is read (the table row's build name decides the wording only): the head, the rule with its load index, the Read
    ///     sentence, then the placement and rows sentences, and no "Not modeled" sentence. Catches: the old "(Assumed)"
    ///     head; the old "Not modeled: which other streams are live" sentence kept for a read build; the old placement
    ///     sentence ("the entity that places or equips it is not read").
    /// </summary>
    /// <param name="build">The table row's build name.</param>
    [Theory]
    [InlineData("2006-11-21")]
    [InlineData("2007-1-31")]
    [InlineData("2007-4-27")]
    public void PersistentNote_IsReadInTheBuildsWhoseProgramIsRead(string build)
    {
        Assert.Contains(OblivionPspPersistentStreamTable.Retail.Lists, row => row.Build == build);
        using var tree = Tree(("Global", Concat(Global(), Model(NamedClump("glow")))));
        using var install = OblivionPspWorldInstall.Open(tree.Root);
        var persistent = PersistentAs(install, build, "Global");

        var note = Build(install, persistent, "Global", 1, null).Textures.Note;

        Assert.StartsWith("Texture context (Read): model Global/0001.clump of the member Global, family " +
                          "PersistentStream. Searched, newest first: ", note, StringComparison.Ordinal);
        Assert.EndsWith(PersistentRule + "Read in the " + build + " program: the boot reads its persistent streams " +
                        "one after another, each stream's chunks in stored order, and binds a model's materials " +
                        "while it reads that model. " + PlacementAndRows, note, StringComparison.Ordinal);
        Assert.DoesNotContain("Not modeled", note, StringComparison.Ordinal);
    }

    /// <summary>
    ///     The same persistent stream in a build whose stream read was not read, and a row of any other name, is labeled
    ///     Inferred, and the note names the three read builds. Catches: Read claimed for all six builds (or for every name
    ///     the table holds); a deny list of the three unread builds in place of an allow list of the three read ones.
    /// </summary>
    /// <param name="build">The table row's build name.</param>
    [Theory]
    [InlineData("2006-6-9")]
    [InlineData("2007-1-11")]
    [InlineData("2007-2-1")]
    [InlineData("test")]
    public void PersistentNote_IsInferredInTheOtherBuilds(string build)
    {
        using var tree = Tree(("Global", Concat(Global(), Model(NamedClump("glow")))));
        using var install = OblivionPspWorldInstall.Open(tree.Root);
        var persistent = PersistentAs(install, build, "Global");

        var note = Build(install, persistent, "Global", 1, null).Textures.Note;

        Assert.StartsWith("Texture context (Inferred): model Global/0001.clump of the member Global, family " +
                          "PersistentStream. Searched, newest first: ", note, StringComparison.Ordinal);
        Assert.EndsWith(PersistentRule + "Inferred for this build: the same rule is read in the 2006-11-21, " +
                        "2007-1-31 and 2007-4-27 programs, not in this one. " + PlacementAndRows, note,
            StringComparison.Ordinal);
        Assert.DoesNotContain("Read in the", note, StringComparison.Ordinal);
    }

    /// <summary>
    ///     In a read build (2007-1-31) an Other member's note is labeled Inferred with the class-stream sentence, and a zone
    ///     member's keeps its Assumed label and its "Not modeled" sentence. Catches: the read build's label given to every
    ///     family; the zone family's text changed.
    /// </summary>
    [Fact]
    public void OtherAndZoneNotes_KeepTheirLabelsInAReadBuild()
    {
        using var boxTree = Tree(("Box", Box(CrateClump())), ("Global", Global()));
        using var boxInstall = OblivionPspWorldInstall.Open(boxTree.Root);
        using var roomTree = Tree(("Room", Room(NamedClump("crate"))), ("Global", Global()));
        using var roomInstall = OblivionPspWorldInstall.Open(roomTree.Root);

        var other = Build(boxInstall, PersistentAs(boxInstall, "2007-1-31", "Global"), "Box", 1, null).Textures.Note;
        var zone = Build(roomInstall, PersistentAs(roomInstall, "2007-1-31", "Global"), "Room", 1, null).Textures.Note;

        Assert.StartsWith("Texture context (Inferred): model Box/0001.clump of the member Box, family Other. ", other,
            StringComparison.Ordinal);
        Assert.EndsWith(OtherFamily + PlacementAndRows, other, StringComparison.Ordinal);
        Assert.StartsWith("Texture context (Assumed): model Room/0001.clump of the member Room, family Zone. ", zone,
            StringComparison.Ordinal);
        Assert.EndsWith(" because no measurement covers a model read alone. Not modeled: which other streams are live " +
                        "when the game reads this stream, and class or UI streams. " + PlacementAndRows, zone,
            StringComparison.Ordinal);
    }

    /// <summary>
    ///     A persistent stream's miss in a read build says what the program reads (no later stream loaded, no later
    ///     dictionary created, so neither binds it); the same miss under a build whose stream read was not read, and an
    ///     Other member's miss in the read build, keep the text that the live dictionaries are not read. Every one stays
    ///     Unresolved (the outcome does not change). Catches: "is not read" kept where it is read; the read text given to
    ///     an unread build or to every family.
    /// </summary>
    [Fact]
    public void PersistentMiss_InAReadBuild_SaysWhatTheProgramReads()
    {
        using var tree = Tree(("Global", Concat(Global(), Model(NamedClump("nowhere")))),
            ("Box", Box(NamedClump("nowhere"))));
        using var install = OblivionPspWorldInstall.Open(tree.Root);
        var readBuild = PersistentAs(install, "2007-1-31", "Global");
        var unreadBuild = PersistentAs(install, "2007-1-11", "Global");

        var read = Miss(Build(install, readBuild, "Global", 1, static _ => NoHolders));
        var unread = Miss(Build(install, unreadBuild, "Global", 1, static _ => NoHolders));
        var other = Miss(Build(install, readBuild, "Box", 1, static _ => NoHolders));

        Assert.Equal("texture 'nowhere' is in no dictionary BMT searches for this member (its own); when the game's " +
                     "boot reads this model no later stream is loaded and no dictionary stored after it is created " +
                     "(read in this build's program), so neither binds it; no other entry holds it", read.Problem);
        Assert.Equal(OblivionPspTextureOutcome.Unresolved, read.Outcome);
        Assert.Equal("texture 'nowhere' is in no dictionary BMT searches for this member (its own); " + NotLive +
                     "no other entry holds it", unread.Problem);
        Assert.Equal("texture 'nowhere' is in no dictionary BMT searches for this member (its own and the " +
                     "persistent stream Global); " + NotLive + "no other entry holds it", other.Problem);
    }

    /// <summary>
    ///     The member rows, each stated once: the lit lamp (geometry 0x20) gets one unlit row, its whole text pinned (no
    ///     world, drawn unlit, the game's light gate, the zone world in play and the inventory paper doll, read in
    ///     2007-1-31); the sky clump's three drawn atomics one clone-order row, its whole text pinned (every shown model a
    ///     clone, the offscreen shadow the one uncloned draw, atomic-level draws not checked); an emitter-only clump one
    ///     no-mesh row "its 1 atomic(s)" and no atomic node. Catches: a row per atomic; a clone-order row for one atomic;
    ///     the no-mesh row for a model that draws; the old unlit text ("(not read)") and the old clone-order text ("is not
    ///     read").
    /// </summary>
    [Fact]
    public void Rows_AreStatedOnce()
    {
        var member = Concat(
            Resource(string.Empty, BoxDictionaryGuid, "rwID_TEXDICTIONARY", @"z:\rows\rows.txd",
                Dictionary(OblivionPspWorldTestData.Clut, "rock", "moss", "crate", "glow")),
            Resource("Lamp", Guid.NewGuid(), "rwID_CLUMP", @"z:\rows\lamp.dff", LampClump()),
            Resource("Sky", Guid.NewGuid(), "rwID_CLUMP", @"z:\rows\sky.dff", SkyClump()),
            Resource("Spark", Guid.NewGuid(), "rwID_CLUMP", @"z:\rows\spark.dff", EmitterClump()));
        using var tree = Tree(("Rows", member));
        using var install = OblivionPspWorldInstall.Open(tree.Root);
        var persistent = OblivionPspPersistentDictionaries.None("the tests' pack is in no table");

        var lamp = Texts(Build(install, persistent, "Rows", 1, null).Document);
        var sky = Texts(Build(install, persistent, "Rows", 2, null).Document);
        var spark = Build(install, persistent, "Rows", 3, null);

        Assert.Equal(UnlitLamp, TextOf(lamp, OblivionPspMemberModel.UnlitCode));
        Assert.DoesNotContain(lamp, static row => row.Code == OblivionPspMemberModel.CloneOrderCode);
        Assert.Equal(CloneOrder, TextOf(sky, OblivionPspMemberModel.CloneOrderCode));
        Assert.DoesNotContain(sky, static row => row.Code == OblivionPspMemberModel.UnlitCode);
        Assert.DoesNotContain(sky, static row => row.Code == OblivionPspMemberModel.NoMeshCode);
        Assert.Contains("its 1 atomic(s) are particle emitters",
            TextOf(Texts(spark.Document), OblivionPspMemberModel.NoMeshCode), StringComparison.Ordinal);
        Assert.Single(spark.Document.Nodes);
    }

    /// <summary>
    ///     The bounds refuse before anything is placed: the crate's 2 triangles over a bound of 1, and its one texture name's
    ///     admission (eight RGBA bytes per byte of the raster structure the fixture writes, computed here from the
    ///     fixture's own raster bytes) over a bound of 1; at the exact edge (2 triangles, 3,936 bytes) the model builds,
    ///     one below either edge it is refused. Catches: no bound; a bound compared with >= instead of >. A triangle count
    ///     per geometry instead of per atomic still gives 2 here (one atomic): not caught.
    /// </summary>
    [Fact]
    public void Bounds_RefuseBeforeDecoding()
    {
        using var tree = Tree(("Box", Box(CrateClump())), ("Global", Global()));
        using var install = OblivionPspWorldInstall.Open(tree.Root);
        var persistent = Persistent(install, "Global");
        var admission = (Raster("crate", OblivionPspWorldTestData.Clut).Length * 8L)
            .ToString(CultureInfo.InvariantCulture);

        var triangles = Assert.Throws<NotSupportedException>(() =>
            Build(install, persistent, "Box", 1, null, 1, OblivionPspMemberModel.MaximumDecodedTextureBytes));
        var bytes = Assert.Throws<NotSupportedException>(() =>
            Build(install, persistent, "Box", 1, null, OblivionPspMemberModel.MaximumTriangles, 1));

        Assert.Equal("The model Box/0001.clump has 2 triangles over its atomics, more than the reader's 1.",
            triangles.Message);
        Assert.Equal("The model Box/0001.clump binds " + admission + " bytes of texture admission, more than the " +
                     "reader's 1.", bytes.Message);
        var edge = Raster("crate", OblivionPspWorldTestData.Clut).Length * 8L;
        Assert.Single(Build(install, persistent, "Box", 1, null, 2, edge).Document.Meshes);
        Assert.Throws<NotSupportedException>(() => Build(install, persistent, "Box", 1, null, 2, edge - 1));
        Assert.Throws<NotSupportedException>(() => Build(install, persistent, "Box", 1, null, 1, edge));
    }

    /// <summary>
    ///     A model whose CLUMP is cut is refused with its address and the zone path's refusal text. Catches: a document
    ///     built from nothing; the refusal's words changed by the split of the zone path's clump read.
    /// </summary>
    [Fact]
    public void UnreadModel_IsRefusedWithTheZonePathsText()
    {
        using var tree = Tree(("Box", Box(CrateClump()[..40])), ("Global", Global()));
        using var install = OblivionPspWorldInstall.Open(tree.Root);
        var persistent = Persistent(install, "Global");

        var error = Assert.Throws<InvalidDataException>(() => Build(install, persistent, "Box", 1, null));

        Assert.Equal("The model Box/0001.clump does not read: its CLUMP does not read: Expected exactly one complete " +
                     "CLUMP.", error.Message);
    }

    /// <summary>
    ///     A persistent stream loaded second binds a name through the stream loaded BEFORE it, never the one loaded after:
    ///     load order Early, Global, Late; Early and Late both hold <c>glow</c>; Global's clump names it; the note says
    ///     "(load index 1 of 3)". Catches: an empty tail for a persistent member (Unresolved); the whole tail (Late, the
    ///     newest, would bind); the member's own stream kept in the tail (an incomplete chain).
    /// </summary>
    [Fact]
    public void PersistentMember_BindsThroughAnEarlierStream()
    {
        using var tree = Tree(
            ("Early", Resource(string.Empty, SecondDictionaryGuid, "rwID_TEXDICTIONARY", @"z:\early\early.txd",
                Dictionary(OblivionPspWorldTestData.Clut, "glow"))),
            ("Global", Concat(Resource(string.Empty, GlobalDictionaryGuid, "rwID_TEXDICTIONARY", @"z:\g\g.txd",
                Dictionary(OblivionPspWorldTestData.Clut, "other")), Model(NamedClump("glow")))),
            ("Late", Resource(string.Empty, LateDictionaryGuid, "rwID_TEXDICTIONARY", @"z:\late\late.txd",
                Dictionary(OblivionPspWorldTestData.Clut, "glow"))));
        using var install = OblivionPspWorldInstall.Open(tree.Root);
        var persistent = Persistent(install, "Early", "Global", "Late");

        var read = Build(install, persistent, "Global", 1, null);

        Assert.Equal((OblivionPspMemberFamily.PersistentStream, 1), (read.Textures.Family, read.Textures.LoadIndex));
        Assert.True(read.Textures.Chain.IsComplete);
        Assert.Equal((OblivionPspDictionaryRole.Persistent, "Early"), Bound(read, 0));
        Assert.Contains("(load index 1 of 3)", read.Textures.Note, StringComparison.Ordinal);
    }

    /// <summary>
    ///     A member that is no persistent stream searches a dictionary stored AFTER its model (the ordinal filter is the
    ///     persistent family's alone, approximation A8). Catches: the filter applied to every family (Unresolved).
    /// </summary>
    [Fact]
    public void OtherMember_DictionaryStoredAfterIsSearched()
    {
        using var tree = Tree(
            ("Box", Concat(Model(NamedClump("crate")),
                Resource(string.Empty, BoxDictionaryGuid, "rwID_TEXDICTIONARY", @"z:\box\box.txd",
                    Dictionary(OblivionPspWorldTestData.Clut, "crate")))),
            ("Global", Global()));
        using var install = OblivionPspWorldInstall.Open(tree.Root);
        var persistent = Persistent(install, "Global");

        var read = Build(install, persistent, "Box", 0, null);

        Assert.Equal(OblivionPspMemberFamily.Other, read.Textures.Family);
        Assert.Equal((OblivionPspDictionaryRole.Zone, "Box"), Bound(read, 0));
    }

    /// <summary>
    ///     Of two own dictionaries holding one name the LAST stored binds (the newest: Create links at the head), and the
    ///     first is shadowed. Catches: the own dictionaries walked in stored order (dictionary 0 would bind).
    /// </summary>
    [Fact]
    public void OwnDictionaries_AreSearchedLastStoredFirst()
    {
        var member = Concat(
            Resource(string.Empty, BoxDictionaryGuid, "rwID_TEXDICTIONARY", @"z:\box\a.txd",
                Dictionary(OblivionPspWorldTestData.Clut, "crate")),
            Resource(string.Empty, SecondDictionaryGuid, "rwID_TEXDICTIONARY", @"z:\box\b.txd",
                Dictionary(OblivionPspWorldTestData.Clut, "crate")),
            Model(NamedClump("crate")));
        using var tree = Tree(("Box", member), ("Global", Global()));
        using var install = OblivionPspWorldInstall.Open(tree.Root);
        var persistent = Persistent(install, "Global");

        var read = Build(install, persistent, "Box", 2, null);

        var binding = read.Atomics[0].Materials[0].Texture?.Binding;
        Assert.NotNull(binding);
        Assert.Equal((1, 1), (binding.DictionaryOrdinal, binding.Shadowed));
    }

    /// <summary>
    ///     Build refuses a model that is not one of the catalog's own (another read of the same member) and a catalog read
    ///     under another member's name, and names a model whose label is blank (a wrapper name of one space) by its row
    ///     text. Catches: a model taken from a foreign catalog; a catalog of another member; a blank label reaching the
    ///     emitter, which refuses it.
    /// </summary>
    [Fact]
    public void Build_RefusesForeignArguments_AndNamesABlankLabel()
    {
        var member = Concat(
            Resource(string.Empty, BoxDictionaryGuid, "rwID_TEXDICTIONARY", @"z:\box\box.txd",
                Dictionary(OblivionPspWorldTestData.Clut, "crate")),
            Resource(" ", BoxCrateGuid, "rwID_CLUMP", @"z:\box\crate.dff", CrateClump()));
        using var tree = Tree(("Box", member), ("Global", Global()));
        using var install = OblivionPspWorldInstall.Open(tree.Root);
        var persistent = Persistent(install, "Global");
        var entry = install.Archive.Find("Box");
        Assert.NotNull(entry);
        var bytes = install.Read(entry);
        var first = OblivionPspMemberCatalog.TryRead("Box", bytes, out _);
        var second = OblivionPspMemberCatalog.TryRead("Box", bytes, out _);
        var renamed = OblivionPspMemberCatalog.TryRead("Other", bytes, out _);
        Assert.NotNull(first);
        Assert.NotNull(second);
        Assert.NotNull(renamed);
        var foreign = second.Models[0];
        var renamedModel = renamed.Models[0];

        var foreignModel = Assert.Throws<ArgumentException>(() =>
            OblivionPspMemberModel.Build(install, entry, bytes, first, foreign, persistent, null, Token));
        var foreignCatalog = Assert.Throws<ArgumentException>(() =>
            OblivionPspMemberModel.Build(install, entry, bytes, renamed, renamedModel, persistent, null, Token));
        var read = OblivionPspMemberModel.Build(install, entry, bytes, first, first.Models[0], persistent, null, Token);

        Assert.Equal("model", foreignModel.ParamName);
        Assert.Equal("catalog", foreignCatalog.ParamName);
        Assert.Equal("0001 clump:  ", read.Document.Name);
        Assert.Equal("0001 clump:  ", read.Document.Nodes[0].Name);
    }

    /// <summary>
    ///     An atomic whose frame chain does not reach the root (its frame is a second root) is counted, as the zone path
    ///     counts a placement's problem (one model-unread warning), and the document is still built with the other atomic.
    ///     Catches: a throw on a problem; the problem dropped silently.
    /// </summary>
    [Fact]
    public void FrameChainProblem_IsCountedNotThrown()
    {
        OblivionPspPlacedObjectsTestData.Frame[] frames =
        [
            new(Matrix4x4.Identity, -1),
            new(Matrix4x4.Identity, -1)
        ];
        var clump = Clump(frames, [QuadGeometry(ClumpMaterial(0xFFFFFFFF, "crate"))],
        [
            new OblivionPspPlacedObjectsTestData.Atom(0, 0, [Plugin(0xA06, 1, 0)]),
            new OblivionPspPlacedObjectsTestData.Atom(1, 0, [Plugin(0xA06, 1, 0)])
        ]);
        using var tree = Tree(("Box", Box(clump)), ("Global", Global()));
        using var install = OblivionPspWorldInstall.Open(tree.Root);
        var persistent = Persistent(install, "Global");

        var read = Build(install, persistent, "Box", 1, null);

        Assert.NotNull(read.Problem);
        Assert.Single(read.Atomics);
        Assert.Equal(2, read.Document.Nodes.Count);
        Assert.Contains("frame chain does not reach the clump's root frame 0",
            TextOf(Texts(read.Document), OblivionPspPlacedObjectModel.ModelUnreadCode), StringComparison.Ordinal);
    }

    /// <summary>Writes a tree holding a pack of the given members (the caller disposes it).</summary>
    private static OblivionPspWorldTestData.Install Tree(params (string Name, byte[] Data)[] entries)
    {
        var tree = new OblivionPspWorldTestData.Install();
        tree.Write("PSP_GAME/PARAM.SFO", ParamSfo);
        tree.Write("PSP_GAME/USRDIR/GR.ARC", Pack(entries));
        return tree;
    }

    /// <summary>The written pack's persistent dictionaries under a one-row table keyed by its own directory.</summary>
    private static OblivionPspPersistentDictionaries Persistent(OblivionPspWorldInstall install,
        params string[] loadOrder)
    {
        return PersistentAs(install, "test", loadOrder);
    }

    /// <summary>
    ///     As <see cref="Persistent" />, with the table's row named <paramref name="build" /> (the note reads the name for
    ///     its wording only; the row is still keyed by the written pack's own directory).
    /// </summary>
    private static OblivionPspPersistentDictionaries PersistentAs(OblivionPspWorldInstall install, string build,
        params string[] loadOrder)
    {
        var table = new OblivionPspPersistentStreamTable(
        [
            new OblivionPspPersistentStreamList(build, install.Archive.DirectorySha256, loadOrder,
                "PSP_GAME/SYSDIR/EBOOT.BIN", string.Empty, "synthetic: the test's load order")
        ]);
        return OblivionPspPersistentDictionaries.Read(install, table, Token);
    }

    private static OblivionPspMemberModelRead Build(OblivionPspWorldInstall install,
        OblivionPspPersistentDictionaries persistent, string member, int ordinal,
        Func<string, IReadOnlyList<string>>? elsewhere)
    {
        return Build(install, persistent, member, ordinal, elsewhere, OblivionPspMemberModel.MaximumTriangles,
            OblivionPspMemberModel.MaximumDecodedTextureBytes);
    }

    private static OblivionPspMemberModelRead Build(OblivionPspWorldInstall install,
        OblivionPspPersistentDictionaries persistent, string member, int ordinal,
        Func<string, IReadOnlyList<string>>? elsewhere, int maximumTriangles, long maximumDecodedTextureBytes)
    {
        var entry = install.Archive.Find(member);
        Assert.NotNull(entry);
        var bytes = install.Read(entry);
        var catalog = OblivionPspMemberCatalog.TryRead(member, bytes, out var error);
        Assert.True(catalog is not null, error);
        var model = Assert.Single(catalog.Models, candidate => candidate.Ordinal == ordinal);
        return OblivionPspMemberModel.Build(install, entry, bytes, catalog, model, persistent, elsewhere,
            maximumTriangles, maximumDecodedTextureBytes, Token);
    }

    /// <summary>The first atomic's first material resolution, which a test expects to be a miss with a text.</summary>
    private static OblivionPspMaterialTexture Miss(OblivionPspMemberModelRead read)
    {
        var texture = read.Atomics[0].Materials[0].Texture;
        Assert.NotNull(texture);
        Assert.NotNull(texture.Problem);
        return texture;
    }

    /// <summary>Where atomic <paramref name="atomic" />'s first material bound: its dictionary's role and entry.</summary>
    private static (OblivionPspDictionaryRole Role, string Entry) Bound(OblivionPspMemberModelRead read, int atomic)
    {
        var texture = read.Atomics[atomic].Materials[0].Texture;
        Assert.NotNull(texture);
        Assert.Equal(OblivionPspTextureOutcome.Bound, texture.Outcome);
        Assert.NotNull(texture.Binding);
        return (texture.Binding.Role, texture.Binding.EntryName);
    }

    private static (string Code, string Text)[] Texts(ModelDocument model)
    {
        var strings = SharedStrings.Create(CultureInfo.InvariantCulture);
        return model.Diagnostics.Select(diagnostic => (diagnostic.Code, diagnostic.Message.Resolve(strings))).ToArray();
    }

    private static string TextOf((string Code, string Text)[] rows, string code)
    {
        return Assert.Single(rows, row => row.Code == code).Text;
    }

    /// <summary>The member "Box" around a clump (see the type remarks).</summary>
    private static byte[] Box(byte[] crate)
    {
        return Concat(
            Registry(("CStaticObject", 1)),
            Resource(string.Empty, BoxDictionaryGuid, "rwID_TEXDICTIONARY", @"z:\box\box.txd",
                Dictionary(OblivionPspWorldTestData.Clut, "crate")),
            Resource("Crate", BoxCrateGuid, "rwID_CLUMP", @"z:\box\crate.dff", crate),
            Resource(string.Empty, BoxFxGuid, "rwID_RWS", @"z:\box\fx.rws", FxRws()),
            Entity("CStaticObject", BoxChestGuid, 0, Named("chest"), Attach(BoxFxGuid)));
    }

    /// <summary>A zone member "Room": a registry declaring one CZone, a dictionary holding crate, a clump, the CZone.</summary>
    private static byte[] Room(byte[] clump)
    {
        return Concat(
            Registry(("CZone", 1)),
            Resource(string.Empty, BoxDictionaryGuid, "rwID_TEXDICTIONARY", @"z:\room\room.txd",
                Dictionary(OblivionPspWorldTestData.Clut, "crate")),
            Resource(string.Empty, ModelGuid, "rwID_CLUMP", @"z:\room\model.dff", clump),
            Entity("CZone", Guid.NewGuid(), 0, Place(Placement(Vector3.Zero))));
    }

    /// <summary>The persistent stream "Global": one dictionary holding glow.</summary>
    private static byte[] Global()
    {
        return Resource(string.Empty, GlobalDictionaryGuid, "rwID_TEXDICTIONARY", @"z:\g\g.txd",
            Dictionary(OblivionPspWorldTestData.Clut, "glow"));
    }

    /// <summary>A CLUMP resource named "Model".</summary>
    private static byte[] Model(byte[] clump)
    {
        return Resource("Model", ModelGuid, "rwID_CLUMP", @"z:\m\model.dff", clump);
    }

    /// <summary>
    ///     A clump under an identity root: one in-place atomic (0xA06 (1, 0)) on frame 1 per texture name, each on its own
    ///     quad geometry whose one material names it, in the order given.
    /// </summary>
    private static byte[] NamedClump(params string[] textures)
    {
        OblivionPspPlacedObjectsTestData.Frame[] frames = [new(Matrix4x4.Identity, -1), new(Matrix4x4.Identity, 0)];
        var geometries = textures.Select(static texture => QuadGeometry(ClumpMaterial(0xFFFFFFFF, texture))).ToArray();
        var atoms = Enumerable.Range(0, textures.Length)
            .Select(static index => new OblivionPspPlacedObjectsTestData.Atom(1, index, [Plugin(0xA06, 1, 0)]))
            .ToArray();
        return Clump(frames, geometries, atoms);
    }

    /// <summary>An emitter-only clump: one atomic with 0xA07 index 0, material glow.</summary>
    private static byte[] EmitterClump()
    {
        OblivionPspPlacedObjectsTestData.Frame[] frames = [new(Matrix4x4.Identity, -1), new(Matrix4x4.Identity, 0)];
        return Clump(frames, [QuadGeometry(ClumpMaterial(0xFFFFFFFF, "glow"))],
        [
            new OblivionPspPlacedObjectsTestData.Atom(1, 0, [Plugin(0xA06, 1, 2), Plugin(0xA07, 0)])
        ]);
    }
}
