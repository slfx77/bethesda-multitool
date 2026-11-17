using BethesdaMultitool.Core.Formats.Travels.OblivionPsp;
using BethesdaMultitool.Core.Worlds.OblivionPsp;
using Xunit;
using static BethesdaMultitool.Tests.Core.Formats.Travels.OblivionPspFixtures;

namespace BethesdaMultitool.Tests.Core.Worlds.OblivionPsp;

/// <summary>
///     The Oblivion PSP member catalog on synthetic members written by <c>OblivionPspFixtures</c> and
///     <see cref="OblivionPspPlacedObjectsTestData" /> (no production writer): ordinals, roles, addresses, labels and their
///     repeat suffix, attachments, the bounds, the strict refusal, the loose dictionary shape, the zone rule and the two
///     name rules. Each test names the wrong implementation it catches.
/// </summary>
/// <remarks>
///     The member "Box": a class registry declaring one <c>CStaticObject</c>; resources 0 a texture dictionary (path
///     <c>z:\box\box.txd</c>), 1 the CLUMP "Crate" (the crate clump), 2 an RWS (path <c>z:\box\fx.rws</c>, the effect stream:
///     group start, PI dictionary, CLUMP, group end), 3 an <c>rwID_HANIMANIMATION</c> of four bytes with no path, 4 an RWS
///     holding only a group start and end (path <c>z:\box\empty.rws</c>); one entity <c>CStaticObject</c> named "chest"
///     attaching resource 2.
/// </remarks>
public sealed class OblivionPspMemberCatalogTests
{
    private const string BoxFxPath = @"z:\box\fx.rws";

    private const string StrictPrefix = "the member does not read strictly: ";

    private static readonly Guid DictionaryGuid = new("60000000-0000-0000-0000-000000000001");

    private static readonly Guid CrateGuid = new("60000000-0000-0000-0000-000000000002");

    private static readonly Guid FxGuid = new("60000000-0000-0000-0000-000000000003");

    private static readonly Guid AnimationGuid = new("60000000-0000-0000-0000-000000000004");

    private static readonly Guid EmptyGuid = new("60000000-0000-0000-0000-000000000005");

    private static readonly Guid ChestGuid = new("60000000-0000-0000-0000-000000000006");

    private static readonly Guid SecondCrateGuid = new("60000000-0000-0000-0000-000000000007");

    private static readonly Guid LidGuid = new("60000000-0000-0000-0000-000000000008");

    private static readonly byte[] AnimationPayload = [1, 2, 3, 4];

    private static readonly byte[] FourZeros = [0, 0, 0, 0];

    private static readonly OblivionPspMemberRole[] BoxRoles =
    [
        OblivionPspMemberRole.TextureDictionary,
        OblivionPspMemberRole.Clump,
        OblivionPspMemberRole.Rws,
        OblivionPspMemberRole.Other,
        OblivionPspMemberRole.RwsWithoutClump
    ];

    private static readonly int[] BoxOrdinals = [0, 1, 2, 3, 4];

    private static readonly int[] BoxModelOrdinals = [1, 2];

    private static readonly int[] BoxDictionaryOrdinals = [0];

    private static readonly string?[] BoxAddresses = [null, "Box/0001.clump", "Box/0002.rws", null, null];

    private static readonly string[] BoxLabels = ["box", "Crate", "fx", "resource 3", "empty"];

    private static readonly string[] BoxRowTexts =
        ["0000 dictionary: box", "0001 clump: Crate", "0002 rws: fx", "0003 resource: resource 3", "0004 rws: empty"];

    private static readonly string[] RepeatedLabels = ["box", "Box (resource 1)", "Box (resource 2)", "Lid"];

    private static readonly string[] CrossRoleLabels = ["Lid (resource 0)", "Lid (resource 1)"];

    private static readonly OblivionPspMemberAttachment[] ChestThenLid =
    [
        new(0, "CStaticObject", "chest"),
        new(1, "CStaticObject", "lid")
    ];

    private static readonly OblivionPspMemberRole[] DeclaredTypeRoles =
    [
        OblivionPspMemberRole.World,
        OblivionPspMemberRole.RwsWithoutClump,
        OblivionPspMemberRole.Other
    ];

    private static readonly string[] DeclaredTypeRowTexts =
        ["0000 world: soap", "0001 rws: rws 1", "0002 resource: resource 2"];

    /// <summary>
    ///     Every resource in stored order with its ordinal and role; the models are the CLUMP and the RWS that holds one, the
    ///     dictionary list the one dictionary; the RWS keeps its first CLUMP chunk at the offset the fixture's bytes put it
    ///     (after the group start and the PI dictionary). Catches: ordinals counted over every chunk (the registry first,
    ///     so 1 to 5); an RWS without a CLUMP listed as a model; the PI dictionary or the group start taken as the CLUMP.
    /// </summary>
    [Fact]
    public void Catalog_ListsEveryResourceInStoredOrder()
    {
        var catalog = Read("Box", Box());

        Assert.Equal(OblivionPspMemberShape.Entry, catalog.Shape);
        Assert.NotNull(catalog.Registry);
        Assert.Equal(BoxOrdinals, catalog.Resources.Select(static resource => resource.Ordinal));
        Assert.Equal(BoxRoles, catalog.Resources.Select(static resource => resource.Role));
        Assert.Equal(BoxModelOrdinals, catalog.Models.Select(static resource => resource.Ordinal));
        Assert.Equal(BoxDictionaryOrdinals, catalog.TextureDictionaries.Select(static resource => resource.Ordinal));
        Assert.Equal(1, catalog.EntityCount);
        Assert.Equal(0, catalog.OtherChunks);
        Assert.False(catalog.DeclaresZone);
        Assert.Equal(OblivionPspPlacedModelKind.Clump, catalog.Resources[1].ModelKind);
        Assert.Equal(OblivionPspPlacedModelKind.Rws, catalog.Resources[2].ModelKind);
        Assert.Null(catalog.Resources[1].FirstClump);
        var firstClump = catalog.Resources[2].FirstClump;
        Assert.True(firstClump.HasValue);
        Assert.Equal(OblivionPspPlacedObjectsTestData.GroupStart("FX_Test").Length +
                     OblivionPspPlacedObjectsTestData.PiDictionary("glow").Length,
            firstClump.GetValueOrDefault().HeaderOffset);
        Assert.Equal(OblivionPspPlacedObjectsTestData.FxClump().Length, firstClump.GetValueOrDefault().Length);
        Assert.Null(catalog.Resources[4].FirstClump);
        Assert.Equal("Crate", catalog.Resources[1].Wrapper.Name);
        Assert.Equal(CrateGuid, catalog.Resources[1].Wrapper.Guid);
        Assert.Equal("rwID_HANIMANIMATION", catalog.Resources[3].Wrapper.TypeName);
    }

    /// <summary>
    ///     A model's address is the member, its ordinal in four digits and clump or rws; no other resource has one; the
    ///     address reads back; a stem of five digits reads too ("Box/00002.rws" is ordinal 2); a null text throws; a
    ///     resource that is no model has no address to make. Catches: an address built from the label
    ///     ("Box/Crate.clump"); three digits; exactly four digits required; null answered false; an address given to the
    ///     dictionary or to the RWS without a CLUMP.
    /// </summary>
    [Fact]
    public void Catalog_AddressesAreOrdinals()
    {
        var catalog = Read("Box", Box());

        Assert.Equal(BoxAddresses, catalog.Resources.Select(static resource => resource.Address));
        Assert.True(OblivionPspMemberCatalog.TryParseAddress("Box/0002.rws", out var entryName, out var ordinal,
            out var role));
        Assert.Equal("Box", entryName);
        Assert.Equal(2, ordinal);
        Assert.Equal(OblivionPspMemberRole.Rws, role);
        Assert.True(OblivionPspMemberCatalog.TryParseAddress("Weapons/0039.clump", out entryName, out ordinal, out role));
        Assert.Equal("Weapons", entryName);
        Assert.Equal(39, ordinal);
        Assert.Equal(OblivionPspMemberRole.Clump, role);
        Assert.True(OblivionPspMemberCatalog.TryParseAddress("Box/00002.rws", out entryName, out ordinal, out role));
        Assert.Equal("Box", entryName);
        Assert.Equal(2, ordinal);
        Assert.Equal(OblivionPspMemberRole.Rws, role);
        Assert.Throws<ArgumentNullException>(static () =>
            OblivionPspMemberCatalog.TryParseAddress(null!, out _, out _, out _));
        Assert.Throws<ArgumentException>(static () =>
            OblivionPspMemberCatalog.AddressOf("Box", 0, OblivionPspMemberRole.TextureDictionary));
        Assert.Throws<ArgumentException>(static () =>
            OblivionPspMemberCatalog.AddressOf("Box", 4, OblivionPspMemberRole.RwsWithoutClump));
    }

    /// <summary>
    ///     Texts that are no address. Catches: one to three digits accepted ("Box/2.rws", "Box/001.clump"); any extension
    ///     accepted (".dff"); the extension compared ignoring case ("RWS") or trimmed ("rws "); a path of two segments read
    ///     by its last ("a/b/0001.clump"); an empty member name or an empty text; a stem that is not all digits (also
    ///     "0002.clump" before ".rws"); an ordinal past int that throws instead of answering false.
    /// </summary>
    /// <param name="text">The text.</param>
    [Theory]
    [InlineData("Box/2.rws")]
    [InlineData("Box/001.clump")]
    [InlineData("Box/0002.dff")]
    [InlineData("Box/0002.RWS")]
    [InlineData("a/b/0001.clump")]
    [InlineData("/0001.clump")]
    [InlineData("Box/00a2.rws")]
    [InlineData("Box/0002")]
    [InlineData("Box\\0002.rws")]
    [InlineData("")]
    [InlineData("Box/99999999999.rws")]
    [InlineData("Box/0002.clump.rws")]
    [InlineData("Box/0002.rws ")]
    public void Catalog_OtherTextsAreNoAddress(string text)
    {
        Assert.False(OblivionPspMemberCatalog.TryParseAddress(text, out _, out _, out _));
    }

    /// <summary>
    ///     The label tiers in order: the wrapper Name ("Crate"); else the authoring stem without its extension ("fx", "box",
    ///     "empty"); else the first attaching entity's name ("chest", when the RWS has no path); else the role word and the
    ///     ordinal ("rws 2", when no entity attaches it either; "resource 3" for the animation). Catches: the declared type
    ///     as the label; the extension kept ("fx.rws"); the entity before the Name or the stem.
    /// </summary>
    [Fact]
    public void Catalog_LabelsFollowTheTiers()
    {
        Assert.Equal(BoxLabels, Read("Box", Box()).Resources.Select(static resource => resource.Label));
        Assert.Equal("chest", Read("Box", Box(string.Empty)).Resources[2].Label);
        Assert.Equal("rws 2", Read("Box", Box(string.Empty, false)).Resources[2].Label);
    }

    /// <summary>
    ///     <see cref="OblivionPspMemberCatalog.LabelOf" /> alone: the Name wins over an attaching entity's name; the stem
    ///     takes the last segment after either slash and drops the text from the LAST dot; a dot that opens the segment is
    ///     kept; an empty entity name falls through to the role word, and so does a null first name even when a later
    ///     entity has one. Catches: the entity before the Name; the first dot ("b" for "b.c.dff"); a leading dot taken as
    ///     an extension (an empty stem); the first non-empty name among the attachments; a null name dereferenced.
    /// </summary>
    [Fact]
    public void LabelOf_ReadsEachTier()
    {
        OblivionPspMemberAttachment[] chest = [new(0, "CStaticObject", "chest")];
        OblivionPspMemberAttachment[] unnamed = [new(0, "CStaticObject", string.Empty)];
        OblivionPspMemberAttachment[] none = [];
        OblivionPspMemberAttachment[] unnamedThenChest =
            [new(0, "CStaticObject", null), new(1, "CStaticObject", "chest")];

        Assert.Equal("Crate", OblivionPspMemberCatalog.LabelOf(Wrapper("Crate", @"z:\box\crate.dff"), 1,
            OblivionPspMemberRole.Clump, chest));
        Assert.Equal("b.c", OblivionPspMemberCatalog.LabelOf(Wrapper(string.Empty, "z:/a/b.c.dff"), 1,
            OblivionPspMemberRole.Clump, chest));
        Assert.Equal(".hidden", OblivionPspMemberCatalog.LabelOf(Wrapper(string.Empty, @"z:\a\.hidden"), 1,
            OblivionPspMemberRole.Clump, none));
        Assert.Equal("clump 39", OblivionPspMemberCatalog.LabelOf(Wrapper(string.Empty, string.Empty), 39,
            OblivionPspMemberRole.Clump, unnamed));
        Assert.Equal("world 5", OblivionPspMemberCatalog.LabelOf(Wrapper(string.Empty, @"z:\a\"), 5,
            OblivionPspMemberRole.World, none));
        Assert.Equal("rws 7", OblivionPspMemberCatalog.LabelOf(Wrapper(string.Empty, string.Empty), 7,
            OblivionPspMemberRole.RwsWithoutClump, unnamedThenChest));
    }

    /// <summary>
    ///     Two CLUMPs named "Box" at ordinals 1 and 2 get " (resource 1)" and " (resource 2)"; the dictionary "box" (lower
    ///     case, its stem) and the CLUMP "Lid" keep their labels; the label before the suffix is still "Box". Catches: no
    ///     suffix; a suffix on every label; a padded ordinal ("resource 0001"); labels compared ignoring case (which
    ///     would suffix "box" too).
    /// </summary>
    [Fact]
    public void Catalog_RepeatedLabelsGetTheSuffix()
    {
        var member = Concat(
            Resource(string.Empty, DictionaryGuid, "rwID_TEXDICTIONARY", @"z:\box\box.txd",
                Dictionary(OblivionPspWorldTestData.Clut, "crate")),
            Resource("Box", CrateGuid, "rwID_CLUMP", string.Empty, OblivionPspPlacedObjectsTestData.CrateClump()),
            Resource("Box", SecondCrateGuid, "rwID_CLUMP", string.Empty, OblivionPspPlacedObjectsTestData.CrateClump()),
            Resource("Lid", LidGuid, "rwID_CLUMP", string.Empty, OblivionPspPlacedObjectsTestData.CrateClump()));

        var catalog = Read("Lids", member);

        Assert.Null(catalog.Registry);
        Assert.Equal(RepeatedLabels, catalog.Resources.Select(static resource => resource.Label));
        Assert.Equal("0001 clump: Box (resource 1)", catalog.Resources[1].RowText);
        Assert.Equal("Box", OblivionPspMemberCatalog.LabelOf(catalog.Resources[1].Wrapper, 1,
            OblivionPspMemberRole.Clump, catalog.Resources[1].AttachedBy));
        Assert.Equal("Lids/0001.clump", catalog.Resources[1].Address);
    }

    /// <summary>
    ///     The repeat suffix compares every resource of the member, whatever its role: a dictionary whose stem is "Lid"
    ///     and a CLUMP named "Lid" both get it. Catches: labels compared among models only (what the census's M4L
    ///     counts); labels compared within one role.
    /// </summary>
    [Fact]
    public void Catalog_RepeatSuffixCoversEveryRole()
    {
        var member = Concat(
            Resource(string.Empty, DictionaryGuid, "rwID_TEXDICTIONARY", @"z:\box\Lid.txd",
                Dictionary(OblivionPspWorldTestData.Clut, "crate")),
            Resource("Lid", LidGuid, "rwID_CLUMP", string.Empty, OblivionPspPlacedObjectsTestData.CrateClump()));

        var catalog = Read("Lids", member);

        Assert.Equal(CrossRoleLabels, catalog.Resources.Select(static resource => resource.Label));
        Assert.Equal("0000 dictionary: Lid (resource 0)", catalog.Resources[0].RowText);
        Assert.Equal("Lids/0001.clump", catalog.Resources[1].Address);
    }

    /// <summary>
    ///     The row text is the four-digit ordinal, the role word and the label. Catches: an unpadded ordinal ("1 clump:");
    ///     the declared type as the role word ("rwID_CLUMP"); "rws" missing for the RWS without a CLUMP.
    /// </summary>
    [Fact]
    public void Catalog_RowText()
    {
        Assert.Equal(BoxRowTexts, Read("Box", Box()).Resources.Select(static resource => resource.RowText));
    }

    /// <summary>
    ///     A role follows the declared type, never the payload: an <c>rwID_WORLD</c> is a World; an <c>rwID_RWS</c> whose
    ///     four bytes are no chunk stream is an RWS without a CLUMP and the member still reads; a clump payload declared
    ///     <c>rwID_X</c> is Other. None is a model. Catches: the role taken from the payload's root chunk; a world listed
    ///     as Other; an unreadable RWS refusing the member.
    /// </summary>
    [Fact]
    public void Catalog_RolesFollowTheDeclaredType()
    {
        var member = Concat(
            Resource("soap", DictionaryGuid, "rwID_WORLD", string.Empty, GreyboxWorld()),
            Resource(string.Empty, FxGuid, "rwID_RWS", string.Empty, AnimationPayload),
            Resource(string.Empty, CrateGuid, "rwID_X", string.Empty, OblivionPspPlacedObjectsTestData.CrateClump()));

        var catalog = Read("Mixed", member);

        Assert.Equal(DeclaredTypeRoles, catalog.Resources.Select(static resource => resource.Role));
        Assert.Equal(DeclaredTypeRowTexts, catalog.Resources.Select(static resource => resource.RowText));
        Assert.Empty(catalog.Models);
        Assert.All(catalog.Resources, static resource => Assert.Null(resource.Address));
        Assert.Null(catalog.Resources[1].FirstClump);
    }

    /// <summary>
    ///     An entity's attachment names the FIRST resource of its GUID, as the entry reader's FindResource does: of two
    ///     resources sharing a GUID only the first lists the entity, with its ordinal, class and name; an entity that
    ///     attaches one GUID nine times is listed eight times (the bound). Catches: every resource of the GUID listed;
    ///     the last one listed; no bound.
    /// </summary>
    [Fact]
    public void Catalog_AttachedByIsTheFirstResourceOfTheGuid()
    {
        var member = Concat(
            Registry(("CStaticObject", 1)),
            Resource(string.Empty, FxGuid, "rwID_RWS", @"z:\box\a.rws", OblivionPspPlacedObjectsTestData.FxRws()),
            Resource(string.Empty, FxGuid, "rwID_RWS", @"z:\box\b.rws", OblivionPspPlacedObjectsTestData.FxRws()),
            Entity("CStaticObject", ChestGuid, 0, Named("chest"), Attach(FxGuid)));

        var catalog = Read("Twins", member);

        var single = Assert.Single(catalog.Resources[0].AttachedBy);
        Assert.Equal(new OblivionPspMemberAttachment(0, "CStaticObject", "chest"), single);
        Assert.Empty(catalog.Resources[1].AttachedBy);

        var nine = Enumerable.Repeat(FxGuid, 9).ToArray();
        var crowded = Concat(
            Registry(("CStaticObject", 1)),
            Resource(string.Empty, FxGuid, "rwID_RWS", @"z:\box\a.rws", OblivionPspPlacedObjectsTestData.FxRws()),
            Entity("CStaticObject", ChestGuid, 0, Named("chest"), Attach(nine)));
        Assert.Equal(8, Read("Crowded", crowded).Resources[0].AttachedBy.Count);
    }

    /// <summary>
    ///     The entity tier takes the FIRST attaching entity in stored order, whatever its name: "chest" before "lid"; an
    ///     unnamed first entity gives the role word and the ordinal, not the second entity's name; an attached GUID that
    ///     no resource of the member has is ignored. Catches: the last attaching entity's name; the first non-empty
    ///     name; attachments listed newest first; a throw on a GUID the member does not hold.
    /// </summary>
    [Fact]
    public void Catalog_FirstAttachingEntityNamesTheResource()
    {
        var named = Concat(
            Registry(("CStaticObject", 2)),
            Resource(string.Empty, FxGuid, "rwID_RWS", string.Empty, OblivionPspPlacedObjectsTestData.FxRws()),
            Entity("CStaticObject", ChestGuid, 0, Named("chest"), Attach(EmptyGuid, FxGuid)),
            Entity("CStaticObject", LidGuid, 0, Named("lid"), Attach(FxGuid)));
        var unnamed = Concat(
            Registry(("CStaticObject", 2)),
            Resource(string.Empty, FxGuid, "rwID_RWS", string.Empty, OblivionPspPlacedObjectsTestData.FxRws()),
            Entity("CStaticObject", ChestGuid, 0, Attach(FxGuid)),
            Entity("CStaticObject", LidGuid, 0, Named("lid"), Attach(FxGuid)));

        var first = Read("Pair", named).Resources[0];
        Assert.Equal(ChestThenLid, first.AttachedBy);
        Assert.Equal("chest", first.Label);

        var second = Read("Pair", unnamed).Resources[0];
        Assert.Null(second.AttachedBy[0].EntityName);
        Assert.Equal("rws 0", second.Label);
    }

    /// <summary>
    ///     The size bound refuses before anything is read: 65 bytes under a 64-byte bound refuse with the size text (the
    ///     bytes are zeros, which the strict reader would refuse with another text); a valid 64-byte member (a registry of
    ///     one class with no entity) reads under 64 and is refused under 63. Catches: the bound tested with greater or
    ///     equal; no bound; the bound applied after the strict read.
    /// </summary>
    [Fact]
    public void Catalog_SizeBound()
    {
        var exact = Registry(("ABCDEFGHIJKLMNOPQRSTUVWXYZABCDEF", 0));
        Assert.Equal(64, exact.Length);

        Assert.Null(OblivionPspMemberCatalog.TryRead("x", new byte[65], 64, out var error));
        Assert.Equal("The member 'x' is 65 bytes, more than the catalog's 64-byte bound.", error);

        var read = OblivionPspMemberCatalog.TryRead("x", exact, 64, out error);
        Assert.NotNull(read);
        Assert.Null(error);
        Assert.Empty(read.Resources);

        Assert.Null(OblivionPspMemberCatalog.TryRead("x", exact, 63, out error));
        Assert.Equal("The member 'x' is 64 bytes, more than the catalog's 63-byte bound.", error);
    }

    /// <summary>
    ///     The resource bound: 1,025 resources are refused with the count, 1,024 read. Catches: no bound; the bound tested
    ///     with greater or equal.
    /// </summary>
    [Fact]
    public void Catalog_ResourceBound()
    {
        Assert.Null(OblivionPspMemberCatalog.TryRead("Many", ManyResources(1025), out var error));
        Assert.Equal("The member 'Many' holds 1025 resources, more than the catalog's 1024.", error);

        var read = OblivionPspMemberCatalog.TryRead("Many", ManyResources(1024), out error);
        Assert.NotNull(read);
        Assert.Null(error);
        Assert.Equal(1024, read.Resources.Count);
        Assert.Equal("1023 resource: resource 1023", read.Resources[1023].RowText);
    }

    /// <summary>
    ///     A member the strict entry reader refuses (its registry declares two <c>CStaticObject</c> entities and it holds
    ///     one) is refused with that reader's reason after the fixed prefix. Catches: a lenient fallback (the flat survey
    ///     reader lists the member); the reason dropped.
    /// </summary>
    [Fact]
    public void Catalog_RefusesWhatTheStrictReaderRefuses()
    {
        var member = Concat(Registry(("CStaticObject", 2)), Entity("CStaticObject", ChestGuid, 0, Named("chest")));

        Assert.Null(OblivionPspMemberCatalog.TryRead("Broken", member, out var error));
        Assert.Equal(StrictPrefix + "The registry declares 2 CStaticObject entities; the entry holds 1.", error);
    }

    /// <summary>
    ///     A member that is one whole texture dictionary chunk is a loose dictionary: no registry, no resource, no entity,
    ///     not a zone. The same dictionary with four bytes after it is read strictly and refused. Catches: a refusal of the
    ///     loose dictionary; a resource invented for it; a rule that looks at the first chunk type only.
    /// </summary>
    [Fact]
    public void Catalog_LooseDictionaryShape()
    {
        var dictionary = Dictionary(OblivionPspWorldTestData.Clut, "a", "b");

        var catalog = Read("1_1_Prison.txd", dictionary);

        Assert.Equal(OblivionPspMemberShape.LooseDictionary, catalog.Shape);
        Assert.Null(catalog.Registry);
        Assert.Empty(catalog.Resources);
        Assert.Empty(catalog.Models);
        Assert.Empty(catalog.TextureDictionaries);
        Assert.Equal(0, catalog.EntityCount);
        Assert.False(catalog.DeclaresZone);

        Assert.Null(OblivionPspMemberCatalog.TryRead("Tail.txd", Concat(dictionary, FourZeros), out var error));
        Assert.StartsWith(StrictPrefix, error, StringComparison.Ordinal);
    }

    /// <summary>
    ///     The zone rule is the world catalog's: a registry declaring one <c>CZone</c> is a zone; a registry naming
    ///     <c>CZone</c> with a count of 0, and Box's registry (a <c>CStaticObject</c>), are not. Catches: "any registry is a
    ///     zone"; "a registry that names CZone is a zone" whatever its count.
    /// </summary>
    [Fact]
    public void Catalog_ZoneUsesTheCatalogRule()
    {
        var zone = Concat(Registry(("CZone", 1)), Entity("CZone", ChestGuid));

        Assert.True(Read("Hub_1", zone).DeclaresZone);
        Assert.False(Read("Empty", Registry(("CZone", 0))).DeclaresZone);
        Assert.False(Read("Box", Box()).DeclaresZone);
    }

    /// <summary>
    ///     A member name is a RenderWare stream's unless the text after its LAST dot is jpg, jpeg, png, xml, sdb, log, db
    ///     or txd, compared with ASCII letters folded. Catches: extensions compared with case ("a.LOG", "a.PNG"); the first
    ///     dot instead of the last; the Assets tree's extension table used instead ("X.Set", "X.s" are class streams, not
    ///     files).
    /// </summary>
    /// <param name="name">The member name.</param>
    /// <param name="expected">Whether it is a RenderWare member's name.</param>
    [Theory]
    [InlineData("Rhalta_2", true)]
    [InlineData("CContainerBehaviour.ClothSack", true)]
    [InlineData("Weapons", true)]
    [InlineData("X.Set", true)]
    [InlineData("X.s", true)]
    [InlineData("a.jpg.Set", true)]
    [InlineData("LegalScreen.jpg", false)]
    [InlineData("Italian.sdb", false)]
    [InlineData("journaldata.xml", false)]
    [InlineData("a.LOG", false)]
    [InlineData("x.db", false)]
    [InlineData("1_1_Prison.txd", false)]
    [InlineData("a.PNG", false)]
    [InlineData("b.jpeg", false)]
    public void RenderWareMemberName(string name, bool expected)
    {
        Assert.Equal(expected, OblivionPspMemberCatalog.IsRenderWareMemberName(name));
    }

    /// <summary>
    ///     A layer is the pack when its last path segment, after either slash, is GR.ARC in any case. Catches: a substring
    ///     match ("GR.ARC.bak"); a suffix match on the whole path ("MYGR.ARC"); a case-sensitive match ("gr.arc"); one
    ///     slash kind only.
    /// </summary>
    /// <param name="layerSource">The layer source.</param>
    /// <param name="expected">Whether it is the pack.</param>
    [Theory]
    [InlineData(@"C:\x\PSP_GAME\USRDIR\GR.ARC", true)]
    [InlineData("x/gr.arc", true)]
    [InlineData("GR.ARC", true)]
    [InlineData(@"C:\x\USRDIR", false)]
    [InlineData(null, false)]
    [InlineData(@"C:\x\GR.ARC.bak", false)]
    [InlineData(@"C:\x\MYGR.ARC", false)]
    public void IsPackLayer(string? layerSource, bool expected)
    {
        Assert.Equal(expected, OblivionPspMemberCatalog.IsPackLayer(layerSource));
    }

    /// <summary>The member Box (see the type remarks), with the RWS's path and its attachment as given.</summary>
    private static byte[] Box(string fxPath = BoxFxPath, bool attachFx = true)
    {
        var entity = attachFx
            ? Entity("CStaticObject", ChestGuid, 0, Named("chest"), Attach(FxGuid))
            : Entity("CStaticObject", ChestGuid, 0, Named("chest"));
        return Concat(
            Registry(("CStaticObject", 1)),
            Resource(string.Empty, DictionaryGuid, "rwID_TEXDICTIONARY", @"z:\box\box.txd",
                Dictionary(OblivionPspWorldTestData.Clut, "crate")),
            Resource("Crate", CrateGuid, "rwID_CLUMP", @"z:\box\crate.dff", OblivionPspPlacedObjectsTestData.CrateClump()),
            Resource(string.Empty, FxGuid, "rwID_RWS", fxPath, OblivionPspPlacedObjectsTestData.FxRws()),
            Resource(string.Empty, AnimationGuid, "rwID_HANIMANIMATION", string.Empty, AnimationPayload),
            Resource(string.Empty, EmptyGuid, "rwID_RWS", @"z:\box\empty.rws",
                Concat(OblivionPspPlacedObjectsTestData.GroupStart("E"), OblivionPspPlacedObjectsTestData.GroupEnd())),
            entity);
    }

    /// <summary>A member of the given number of four-byte resources of an unknown type, with no registry.</summary>
    private static byte[] ManyResources(int count)
    {
        var parts = new byte[count][];
        for (var index = 0; index < count; index++)
        {
            parts[index] = Resource(string.Empty, Guid.Empty, "rwID_X", string.Empty, AnimationPayload);
        }

        return Concat(parts);
    }

    /// <summary>A wrapper record with a name and an authoring path; the other fields do not reach a label.</summary>
    private static OblivionPspResourceWrapper Wrapper(string name, string path)
    {
        return new OblivionPspResourceWrapper(0, 0, 0, name, Guid.Empty, "rwID_CLUMP", path, string.Empty, 0, 0, 0);
    }

    /// <summary>Reads a member that must read.</summary>
    private static OblivionPspMemberCatalog Read(string name, byte[] member)
    {
        var catalog = OblivionPspMemberCatalog.TryRead(name, member, out var error);
        Assert.True(catalog is not null, error);
        return catalog;
    }
}
