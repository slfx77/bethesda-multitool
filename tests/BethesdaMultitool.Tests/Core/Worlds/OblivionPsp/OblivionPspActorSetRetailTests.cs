using System.Globalization;
using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Formats.Travels.OblivionPsp;
using BethesdaMultitool.Core.Worlds.OblivionPsp;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.OblivionPsp;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of the placed-spawner and template reader on the six Oblivion PSP prototype
///     builds, against the outputs of the layout study's scripts, which share no code with the reader
///     (<c>TestOutput/mobile-20261111/PSP-ACTORS/measure/</c>: <c>psp_actors_measure.py</c> wrote
///     <c>out-&lt;build&gt;/spawner-commands.txt</c>, cited SC; <c>psp_actors_r123.py</c> wrote <c>r3-&lt;build&gt;.txt</c>,
///     <c>r6.txt</c> and <c>r78-&lt;build&gt;.txt</c>). Every pin names its file and line. Units: a placed spawner is an
///     entity of class <c>CLootableSpawner</c> or <c>CGenericSpawner</c> in a member whose registry declares a
///     <c>CZone</c>; a value is "non-empty" when its padded string is not empty (the scripts' <c>nonDefault</c> of a text
///     index). Each test first writes the build's members read, its counts, the layouts chosen and every note to the
///     test output, so that a first run can be read whatever it shows.
/// </summary>
/// <remarks>
///     The scripts walk a member to the next member's offset and stop at the first chunk that does not fit; the reader
///     reads a member by its record's size and refuses one that does not tile (the study's <c>HOWTO.md</c> section 4).
///     No zone or template member differs by that rule in the outputs read (every zone entity parsed:
///     <c>out-2007-1-31/entity-classes.txt</c> line 11, <c>entityErrors=0</c>; the walk errors there are string
///     databases, images, an XML file and the member <c>Weapons</c>, lines 3288 to 3299), Inferred for the other builds;
///     the notes written before the assertions show any difference. Cost: each build's walk reads every registry-opening
///     and template member of its pack once (39 to 216 MB); one set per build is kept.
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class OblivionPspActorSetRetailTests
{
    private const int MaximumNotesWritten = 400;
    private const string Generic = "CGenericSpawner";
    private const string Lootable = "CLootableSpawner";
    private const string PlayerTemplate = "CPlayerBehaviour.Oblivion";

    private static readonly Dictionary<string, OblivionPspActorSet> Loaded = new(StringComparer.Ordinal);
    private static readonly Lock LoadedLock = new();

    /// <summary>
    ///     Per build: the placed spawners (P1: R3 line 6 of each build, <c>INDEXSET spawners=</c>), all of one layout
    ///     (P2 and P9: R3 line 7, <c>NCOUNT</c>, one count a build, with every index set exact at line 6; the anchors on
    ///     every spawner: SC 2006-11-21 lines 189 and 208, SC 2007-1-11, 2007-1-31 and 2007-2-1 lines 187, 199 and 221,
    ///     SC 2007-4-27 lines 755 and 783), the non-empty conversation names at the family index (P4: SC 2006-11-21 line
    ///     187, SC 2007-1-11, 2007-1-31 and 2007-2-1 line 201, SC 2007-4-27 line 757; June has no such index), the
    ///     non-empty start messages (P7: SC 2006-11-21 line 188, the three 2007-1 and 2007-2 files line 202, SC 2007-4-27
    ///     line 758) and the non-empty listener slots (P6: SC 2007-1-11, 2007-1-31 and 2007-2-1 lines 203 and 204, 2 and
    ///     1, with slots 19 to 24 empty on all 492 by R3 lines 471 to 476; SC 2007-4-27 line 759, with slots 10 to 16 empty
    ///     by lines 760 to 766; SPAWN_G23 and SPAWN_G1 have none). A reader that took the start message at the conversation
    ///     index plus one reads the same index in every layout; no data distinguishes it. The family-table controls are
    ///     <see cref="Spawner_HoldsQuestconv1AtItsStartIndex_20061121" />,
    ///     <see cref="Hub1Entity31_HoldsTheSameConversationAtItsFamilyIndex_20061121" /> and
    ///     <see cref="ConversationNames_AgreeAcrossBuildsUnderTheMapping" />.
    /// </summary>
    /// <param name="build">The build's date.</param>
    /// <param name="actors">The placed spawners.</param>
    /// <param name="family">The one layout of the build.</param>
    /// <param name="conversations">The spawners with a conversation name.</param>
    /// <param name="startMessages">The spawners with a start message.</param>
    /// <param name="listeners">The non-empty listener slots of all spawners.</param>
    [Theory]
    [InlineData("2006-6-9", 7, "SPAWN_G1", 0, 0, 0)]
    [InlineData("2006-11-21", 246, "SPAWN_G23", 59, 3, 0)]
    [InlineData("2007-1-11", 492, "SPAWN_G36", 70, 14, 3)]
    [InlineData("2007-1-31", 492, "SPAWN_G36", 70, 14, 3)]
    [InlineData("2007-2-1", 492, "SPAWN_G36", 70, 14, 3)]
    [InlineData("2007-4-27", 36, "SPAWN_G40", 3, 1, 1)]
    public void EveryBuild_ReadsItsSpawnersByOneLayout(string build, int actors, string family, int conversations,
        int startMessages, int listeners)
    {
        var set = Load(build);

        Assert.Equal(actors, set.Actors.Count);
        Assert.All(set.Actors, actor => Assert.Equal(family, actor.Layout?.Family));
        Assert.Equal(conversations, set.Actors.Count(static actor => actor.ConversationName is not null));
        Assert.Equal(startMessages, set.Actors.Count(static actor => actor.StartMessage is not null));
        Assert.Equal(listeners, set.Actors.Sum(static actor => actor.Listeners.Count));
    }

    /// <summary>
    ///     Per build: the spawners whose template text names a member and those whose text is empty (P3: SC line
    ///     <c>CTL|placedSpawners=</c>, <c>resolvedToAMember=</c> and <c>notResolved=</c>: 2006-6-9 line 336, 2006-11-21
    ///     line 7242, 2007-1-11 line 14531, 2007-1-31 line 14540, 2007-2-1 line 14548, 2007-4-27 line 2059; every TPL line
    ///     <c>exactCase=yes</c>, and the 2 not resolved are the empty text, TPL 2007-1-31 line 14530); the template members
    ///     (P10: SC <c>IDENT templates=</c>, lines 337, 7243, 14532, 14541, 14549 and 2060); and their models counted by the
    ///     entity session ruling 7 reads (P10: the TMODEL lines of <c>r78-&lt;build&gt;.txt</c>, each member's only entity
    ///     and the <c>CPlayerBehaviour</c> entity of <c>CPlayerBehaviour.Oblivion</c>: 2006-6-9 lines 9 to 11; 2006-11-21
    ///     lines 27 to 69; 2007-1-11 and 2007-2-1 lines 16 to 53, the none and rws members at lines 43, 44, 45, 52 and 53;
    ///     2007-1-31 lines 16 to 53; 2007-4-27 lines 9 to 36 and 38, where entity 0 is a SlideySelector). Catches members
    ///     that hold a CLUMP resource counted as entities attaching one (35 / 29 / 20 <c>CEnemyBehaviourLoot</c> members
    ///     hold one, the design's P10) and a template text matched to a member by a different rule.
    /// </summary>
    /// <param name="build">The build's date.</param>
    /// <param name="resolved">Spawners whose template text names a member.</param>
    /// <param name="empty">Spawners whose template text is empty.</param>
    /// <param name="templates">Template members.</param>
    /// <param name="clump">Templates whose entity attaches a CLUMP first.</param>
    /// <param name="rws">Templates whose entity attaches an RWS and no CLUMP.</param>
    /// <param name="none">Templates with no model.</param>
    [Theory]
    [InlineData("2006-6-9", 7, 0, 3, 3, 0, 0)]
    [InlineData("2006-11-21", 246, 0, 43, 40, 3, 0)]
    [InlineData("2007-1-11", 490, 2, 38, 33, 2, 3)]
    [InlineData("2007-1-31", 490, 2, 38, 33, 2, 3)]
    [InlineData("2007-2-1", 490, 2, 38, 33, 2, 3)]
    [InlineData("2007-4-27", 36, 0, 29, 24, 0, 5)]
    public void EveryBuild_ResolvesTemplatesAndCountsTheirModels(string build, int resolved, int empty, int templates,
        int clump, int rws, int none)
    {
        var set = Load(build);

        Assert.Equal(resolved, set.Actors.Count(static actor => actor.TemplateMember is not null));
        Assert.Equal(empty, set.Actors.Count(static actor => actor.TemplateText is { Length: 0 }));
        Assert.Equal(templates, set.Templates.Count);
        Assert.Equal(clump, set.Templates.Count(static template => template.Model?.Kind == OblivionPspPlacedModelKind.Clump));
        Assert.Equal(rws, set.Templates.Count(static template => template.Model?.Kind == OblivionPspPlacedModelKind.Rws));
        Assert.Equal(none, set.Templates.Count(static template => template.Model is null));
    }

    /// <summary>
    ///     P5: Hub_1 entity 31 of 2007-1-31 (SC 2007-1-31 lines 2250 to 2276): its GUID, template, shown-name key,
    ///     conversation name, trigger message, no start message, and the unnamed words 28 = 1 and 29 = 2. An index shift
    ///     by one would read MSG_DISABLE_MOVEMENT as the template and the conversation at 16.
    /// </summary>
    [Fact]
    public void Hub1Entity31_HoldsItsNamedValues_20070131()
    {
        var set = Load("2007-1-31");

        var actor = Assert.Single(set.Actors, static candidate => candidate.ZoneMember == "Hub_1" &&
                                                                 candidate.EntityOrdinal == 31);
        Assert.Equal(new Guid("c1f4db5b-3893-42f6-9d97-30f10b5b18cc"), actor.EntityGuid);
        Assert.Equal("CEnemyBehaviourLoot.PrisonGuard", actor.TemplateMember);
        Assert.Equal("char_name_razoga", actor.ShownNameKeyText);
        Assert.Equal("Hub1_Razoga_1", actor.ConversationName);
        Assert.Equal("ZoneActivate", actor.TriggerMessage);
        Assert.Null(actor.StartMessage);
        Assert.Equal(1u, Word(actor, Generic, 28));
        Assert.Equal(2u, Word(actor, Generic, 29));
    }

    /// <summary>
    ///     P7 control b: the same spawner (Hub_1, GUID c1f4db5b-...) holds Hub1_Razoga_1 at SPAWN_G23 index 1 in 2006-11-21
    ///     (SC 2006-11-21 lines 2123 and 2129), where a SPAWN_G36 reader would look at index 15.
    /// </summary>
    [Fact]
    public void Hub1Entity31_HoldsTheSameConversationAtItsFamilyIndex_20061121()
    {
        var set = Load("2006-11-21");

        var actor = Assert.Single(set.Actors, static candidate => candidate.ZoneMember == "Hub_1" &&
                                                                 candidate.EntityOrdinal == 31);
        Assert.Equal(new Guid("c1f4db5b-3893-42f6-9d97-30f10b5b18cc"), actor.EntityGuid);
        Assert.Equal("SPAWN_G23", actor.Layout?.Family);
        Assert.Equal("Hub1_Razoga_1", actor.ConversationName);
    }

    /// <summary>
    ///     P7 control a: one 2006-11-21 spawner holds <c>questconv1</c> at SPAWN_G23 index 2 (SC 2006-11-21 line 188, x1);
    ///     a SPAWN_G36 reader would read index 16 there, a word slot (R3 2006-11-21 line 465).
    /// </summary>
    [Fact]
    public void Spawner_HoldsQuestconv1AtItsStartIndex_20061121()
    {
        var set = Load("2006-11-21");

        Assert.Single(set.Actors, static actor => actor.StartMessage == "questconv1");
    }

    /// <summary>
    ///     P7 control c (R6): over the identities zone (ignoring case) and GUID held by 2006-11-21 and 2007-1-31, 196
    ///     (<c>r6.txt</c> line 1), the conversation name at SPAWN_G23 1 equals the one at SPAWN_G36 15 and is non-empty on
    ///     48 (line 5); every other pairing of 1 or 2 with 14 to 17 gives 0 such names but 2 with 16, which gives 3 (lines 4
    ///     and 6 to 11). The plain count of equal values does not discriminate (143 to 192 for shifted slots); the
    ///     non-empty count does.
    /// </summary>
    [Fact]
    public void ConversationNames_AgreeAcrossBuildsUnderTheMapping()
    {
        var older = Identities(Load("2006-11-21"));
        var newer = Identities(Load("2007-1-31"));

        var shared = older.Keys.Where(newer.ContainsKey).ToArray();
        Assert.Equal(196, shared.Length);
        Assert.Equal(48, shared.Count(identity => older[identity].ConversationName is { } name &&
                                                  string.Equals(name, newer[identity].ConversationName,
                                                      StringComparison.Ordinal)));
    }

    /// <summary>
    ///     P3 entity pins: the two 2007-1-31 spawners whose template text is empty (SC 2007-1-31 lines 5842 to 5861 and
    ///     5884 to 5904: no CGenericSpawner 0 line, so the stored text is empty) and their trigger messages.
    /// </summary>
    /// <param name="zone">The zone member.</param>
    /// <param name="entity">The entity ordinal.</param>
    /// <param name="trigger">The CBaseSpawner 2 text.</param>
    [Theory]
    [InlineData("RhaltaOb_3", 50, "TriggerQuestNPC1")]
    [InlineData("RhaltaOb_4", 29, "SpawnScamps")]
    public void TwoSpawners_NameNoTemplate_20070131(string zone, int entity, string trigger)
    {
        var set = Load("2007-1-31");

        var actor = Assert.Single(set.Actors, candidate => candidate.ZoneMember == zone &&
                                                          candidate.EntityOrdinal == entity);
        Assert.Equal(string.Empty, actor.TemplateText);
        Assert.Null(actor.TemplateMember);
        Assert.Equal(trigger, actor.TriggerMessage);
    }

    /// <summary>
    ///     P4: RhaltaOb_8 entity 36 of 2007-1-31 holds RO7_Q1 at SPAWN_G36 15 (SC 2007-1-31 lines 7361 and 7375), a
    ///     name the pack's conversations do not hold (a name search would leave it empty).
    /// </summary>
    [Fact]
    public void RhaltaOb8Entity36_NamesRO7Q1_20070131()
    {
        var set = Load("2007-1-31");

        var actor = Assert.Single(set.Actors, static candidate => candidate.ZoneMember == "RhaltaOb_8" &&
                                                                 candidate.EntityOrdinal == 36);
        Assert.Equal("RO7_Q1", actor.ConversationName);
    }

    /// <summary>
    ///     P6: Hub_4 entity 38 of 2007-1-31 holds <c>HU1_SQ2_Viska_CV2 6</c> in listener slot 17 (SC 2007-1-31 lines 3263
    ///     and 3312), split by BMT at the first space.
    /// </summary>
    [Fact]
    public void Hub4Entity38_HoldsAListenerSlot_20070131()
    {
        var set = Load("2007-1-31");

        var actor = Assert.Single(set.Actors, static candidate => candidate.ZoneMember == "Hub_4" &&
                                                                 candidate.EntityOrdinal == 38);
        Assert.Equal(new OblivionPspActorListener(17, "HU1_SQ2_Viska_CV2 6", "HU1_SQ2_Viska_CV2", "6"),
            Assert.Single(actor.Listeners));
    }

    /// <summary>
    ///     P8: CLootableSpawner 14 of 2007-1-31, a pair word: on all 492 spawners four bytes (R3 2007-1-31 line 502, zero4
    ///     426 and short00 66), so every one reads as a word, and three of them hold 250 (SC 2007-1-31 line 59,
    ///     <c>\xFA x3</c>). Letting <c>TryRead</c> decide would give the text "\xFA" instead.
    /// </summary>
    [Fact]
    public void PairWords_AreWords_20070131()
    {
        var set = Load("2007-1-31");

        var words = set.Actors.Select(static actor => Assert.Single(actor.Commands,
            static command => command.Section == Lootable && command.Index == 14)).ToArray();
        Assert.Equal(492, words.Length);
        Assert.All(words, static value => Assert.Equal(OblivionPspCommandKind.Word, value.Kind));
        Assert.Equal(3, words.Count(static value => value.Word == 250));
    }

    /// <summary>
    ///     P11: <c>CEnemyBehaviourLoot.PaperDoll</c> holds one entity of class <c>CPaperDollBehaviour</c> in 2007-4-27
    ///     (<c>r78-2007-4-27.txt</c> line 29) and of class <c>CEnemyBehaviourLoot</c> in 2007-1-31 (<c>r78-2007-1-31.txt</c>
    ///     line 43), and no spawner of either build names it (no TPL line: SC 2007-4-27 lines 2051 to 2058, SC 2007-1-31
    ///     lines 14508 to 14539). A class taken from the member name would say CEnemyBehaviourLoot in both.
    /// </summary>
    /// <param name="build">The build's date.</param>
    /// <param name="entityClass">The class of its entity.</param>
    [Theory]
    [InlineData("2007-4-27", "CPaperDollBehaviour")]
    [InlineData("2007-1-31", "CEnemyBehaviourLoot")]
    public void PaperDoll_HoldsItsOwnClass_AndNoSpawnerNamesIt(string build, string entityClass)
    {
        const string member = "CEnemyBehaviourLoot.PaperDoll";
        var set = Load(build);

        var template = Assert.Single(set.Templates, static candidate => candidate.MemberName == member);
        Assert.Equal((entityClass, 1), (template.EntityClass, template.EntityCount));
        Assert.Equal(0, set.SpawnersNaming(member));
    }

    /// <summary>
    ///     P12: the spawners that name a template, from the TPL lines (SC 2007-1-31 line 14508, SC 2006-11-21 line 7211,
    ///     SC 2007-4-27 line 2051, SC 2006-6-9 line 334).
    /// </summary>
    /// <param name="build">The build's date.</param>
    /// <param name="member">The template member.</param>
    /// <param name="spawners">The spawners naming it.</param>
    [Theory]
    [InlineData("2007-1-31", "CEnemyBehaviourLoot.Scamp", 186)]
    [InlineData("2006-11-21", "CEnemyBehaviourLoot.Scamp", 67)]
    [InlineData("2007-4-27", "CEnemyBehaviourLoot.MDawnMage", 10)]
    [InlineData("2006-6-9", "CEnemyBehaviour.PrisonGuard", 5)]
    public void Templates_AreNamedByTheirSpawners(string build, string member, int spawners)
    {
        Assert.Equal(spawners, Load(build).SpawnersNaming(member));
    }

    /// <summary>
    ///     Session ruling 7: <c>CPlayerBehaviour.Oblivion</c> holds several entities and is read through its
    ///     <c>CPlayerBehaviour</c> entity, entity 0 in 2006-6-9, 2006-11-21 and 2007-1-31 and entity 1 in 2007-4-27, where
    ///     entity 0 is a SlideySelector (TMODEL lines: <c>r78-2006-6-9.txt</c> line 11, 9 entities, CLUMP ordinal 27;
    ///     <c>r78-2006-11-21.txt</c> line 69, 11 entities, ordinal 195; <c>r78-2007-1-31.txt</c> line 53, 11 entities, no
    ///     model; <c>r78-2007-4-27.txt</c> lines 37 and 38, 12 entities, no model). Catches the first entity read in
    ///     2007-4-27 and null fields for a member of several entities.
    /// </summary>
    /// <param name="build">The build's date.</param>
    /// <param name="entities">The member's entities.</param>
    /// <param name="ordinal">The ordinal of its CPlayerBehaviour entity.</param>
    /// <param name="address">The model's address, or empty for none.</param>
    [Theory]
    [InlineData("2006-6-9", 9, 0, PlayerTemplate + "/0027.clump")]
    [InlineData("2006-11-21", 11, 0, PlayerTemplate + "/0195.clump")]
    [InlineData("2007-1-31", 11, 0, "")]
    [InlineData("2007-4-27", 12, 1, "")]
    public void PlayerTemplate_IsReadThroughItsCPlayerBehaviourEntity(string build, int entities, int ordinal,
        string address)
    {
        ArgumentNullException.ThrowIfNull(address);
        var set = Load(build);

        var template = Assert.Single(set.Templates, static candidate => candidate.MemberName == PlayerTemplate);
        Assert.Equal((entities, ordinal, "CPlayerBehaviour"),
            (template.EntityCount, template.TemplateEntityOrdinal, template.EntityClass));
        Assert.Equal("CPlayerBehaviour", template.EntityClasses[ordinal]);
        Assert.Equal(address.Length == 0 ? null : address, template.ModelAddress);
    }

    /// <summary>
    ///     Model addresses of single-entity templates: GiantRat's first CLUMP is resource 9 and PrisonGuard's model the RWS
    ///     resource 3, in 2007-1-31 (<c>r78-2007-1-31.txt</c> lines 28 and 44) and 2006-11-21 (<c>r78-2006-11-21.txt</c>
    ///     lines 39 and 60). The ordinals of the script count a member's resource wrappers from 0 in stored order, as the
    ///     reader's resource list does.
    /// </summary>
    /// <param name="build">The build's date.</param>
    /// <param name="member">The template member.</param>
    /// <param name="address">The model's address.</param>
    [Theory]
    [InlineData("2007-1-31", "CEnemyBehaviourLoot.GiantRat", "CEnemyBehaviourLoot.GiantRat/0009.clump")]
    [InlineData("2007-1-31", "CEnemyBehaviourLoot.PrisonGuard", "CEnemyBehaviourLoot.PrisonGuard/0003.rws")]
    [InlineData("2006-11-21", "CEnemyBehaviourLoot.GiantRat", "CEnemyBehaviourLoot.GiantRat/0009.clump")]
    [InlineData("2006-11-21", "CEnemyBehaviourLoot.PrisonGuard", "CEnemyBehaviourLoot.PrisonGuard/0003.rws")]
    public void Templates_HaveTheMeasuredModelAddress(string build, string member, string address)
    {
        var set = Load(build);

        var template = Assert.Single(set.Templates, candidate => candidate.MemberName == member);
        Assert.Equal(address, template.ModelAddress);
    }

    private static uint? Word(OblivionPspPlacedActor actor, string section, uint index)
    {
        return Assert.Single(actor.Commands, command => command.Section == section && command.Index == index).Word;
    }

    /// <summary>
    ///     The placed spawners by zone and GUID, compared ignoring case (the script folds the zone name; the GUID text is
    ///     lower-case hex either way); an identity held twice fails the test.
    /// </summary>
    private static Dictionary<string, OblivionPspPlacedActor> Identities(OblivionPspActorSet set)
    {
        var identities = new Dictionary<string, OblivionPspPlacedActor>(StringComparer.OrdinalIgnoreCase);
        foreach (var actor in set.Actors)
        {
            var identity = actor.ZoneMember + "/" + actor.EntityGuid.ToString("D", CultureInfo.InvariantCulture);
            Assert.True(identities.TryAdd(identity, actor), "an identity held twice: " + identity);
        }

        return identities;
    }

    /// <summary>The build's set, kept for the class's other cases, or a skip naming the build that is not staged.</summary>
    private static OblivionPspActorSet Load(string build)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.Travels.OblivionPspBuild(build);
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("TES Travels: Oblivion PSP " + build));
        lock (LoadedLock)
        {
            if (!Loaded.TryGetValue(build, out var set))
            {
                using var pack = OblivionPspPackSource.OpenInstall(ArchiveReader.Opener, root);
                Assert.NotNull(pack);
                set = OblivionPspActorSet.Load(pack, TestContext.Current.CancellationToken);
                Loaded[build] = set;
            }

            Describe(build, set);
            return set;
        }
    }

    /// <summary>Writes the build's members read, counts, layouts and notes to the test output.</summary>
    private static void Describe(string build, OblivionPspActorSet set)
    {
        var output = TestContext.Current.TestOutputHelper;
        if (output is null)
        {
            return;
        }

        var culture = CultureInfo.InvariantCulture;
        output.WriteLine(string.Create(culture,
            $"{build}: members read {set.MembersRead}, placed spawners {set.Actors.Count}, templates {set.Templates.Count}, notes {set.Notes.Count}"));
        foreach (var group in set.Actors.GroupBy(static actor => actor.Layout?.Family ?? "(no layout)",
                     StringComparer.Ordinal))
        {
            output.WriteLine(string.Create(culture, $"  layout {group.Key}: {group.Count()}"));
        }

        foreach (var note in set.Notes.Take(MaximumNotesWritten))
        {
            var entity = note.EntityOrdinal is { } ordinal ? " entity " + ordinal.ToString(culture) : string.Empty;
            output.WriteLine("  note " + note.MemberName + entity + ": " + note.Reason);
        }

        if (set.Notes.Count > MaximumNotesWritten)
        {
            output.WriteLine(string.Create(culture, $"  ... {set.Notes.Count - MaximumNotesWritten} more notes"));
        }

        var actorNotes = set.Actors.Sum(static actor => actor.Notes.Count);
        var templateNotes = set.Templates.Sum(static template => template.Notes.Count);
        output.WriteLine(string.Create(culture,
            $"  notes on placed spawners {actorNotes}, on templates {templateNotes}"));
        foreach (var template in set.Templates.Where(static template => template.Notes.Count > 0))
        {
            output.WriteLine("  template " + template.MemberName + ": " + string.Join("; ", template.Notes));
        }
    }
}
