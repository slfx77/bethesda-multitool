using System.Globalization;
using System.Numerics;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Travels.OblivionPsp;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Worlds.OblivionPsp;
using Xunit;
using static BethesdaMultitool.Tests.Core.Formats.Travels.OblivionPspFixtures;

namespace BethesdaMultitool.Tests.Core.Worlds.OblivionPsp;

/// <summary>
///     The spare-part sets, the bodies and heads of the template characters and the actor list built from them, on
///     synthetic packs. The command indices are typed here from the survey (TestOutput/mobile-20261111/PSP-ACTORS/SURVEY.md
///     1.9: <c>CCharacterBehaviour</c> head 10, body 11, set 12 from 2007-1-11; head 11 and body 12 in 2006-11-21), never
///     read from <see cref="OblivionPspActorBody" />.
/// </summary>
public sealed class OblivionPspActorBodyTests : IDisposable
{
    private const string Loot = "CEnemyBehaviourLoot";
    private const string Character = "CCharacterBehaviour";
    private const string Spare = "cSpareParts";
    private const string January31 = "2007-1-31";
    private const string November21 = "2006-11-21";

    private static readonly HashSet<string> NoEditorIds = new(StringComparer.Ordinal);
    private static readonly byte[] Payload = [1, 2, 3, 4];
    private static readonly string[] SetNames = ["Head", "Body", "Body2"];
    private static readonly string[] HeadPartNames = ["GuardHead", "GuardHead", "MageHead", string.Empty];
    private static readonly int[] HeadOrdinals = [0, 1, 2, 3];
    private static readonly string[] ZurulStats = ["Body", "Head", "Animation set"];
    private static readonly uint[] ListedIds = [1, 3];

    private readonly string _root = Path.Combine(Path.GetTempPath(), $"bmt-psp-actor-body-{Guid.NewGuid():N}");

    public OblivionPspActorBodyTests()
    {
        Directory.CreateDirectory(_root);
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, true);
        }
    }

    /// <summary>The fold upper-cases a to z only: a culture upper-casing would also change the u with diaeresis.</summary>
    [Fact]
    public void Fold_UpperCasesAsciiLettersOnly()
    {
        Assert.Equal("ZURUL_BODY 2 \u00fc", OblivionPspSpareParts.Fold("Zurul_body 2 \u00fc"));
    }

    /// <summary>
    ///     A set opens with its <c>cSpareParts</c> entity's name and lists every resource of its member in stored order;
    ///     a member with no such entity, or whose name is empty, makes no set.
    /// </summary>
    [Fact]
    public void SpareParts_AreReadFromTheirEntity()
    {
        var set = Read(Members());

        Assert.Equal(SetNames, set.SpareParts.Select(static parts => parts.SetName));
        var heads = set.SpareParts[0];
        Assert.Equal("Heads", heads.MemberName);
        Assert.Equal(HeadPartNames, heads.Parts.Select(static part => part.Name));
        Assert.Equal(HeadOrdinals, heads.Parts.Select(static part => part.Ordinal));
        Assert.Equal("rwID_RWS", heads.Parts[0].TypeName);
    }

    /// <summary>
    ///     The lookup folds both names, skips a resource that is no CLUMP though it carries the name (the RWS stored
    ///     first), and searches only the first set of the name.
    /// </summary>
    [Fact]
    public void FindClump_FoldsAndTakesTheFirstClumpOfTheFirstSet()
    {
        var set = Read(Members());

        var found = OblivionPspSpareParts.FindClump(set.SpareParts, "head", "guardhead");

        Assert.True(found.HasValue);
        var (heads, part) = found.GetValueOrDefault();
        Assert.Equal("Heads", heads.MemberName);
        Assert.Equal(1, part.Ordinal);
        OblivionPspSparePart[] mage = [new("MageHead", OblivionPspResourceWrapper.ClumpType, 0)];
        OblivionPspSparePartSet[] twice =
        [
            new("Head", "First", 1, []),
            new("Head", "Second", 2, mage)
        ];
        Assert.Null(OblivionPspSpareParts.FindClump(twice, "Head", "MageHead"));
    }

    /// <summary>
    ///     A 2007-1-31 template with no model of its own takes its body from Body2 when Body lacks the part, and its
    ///     head from the Head set; the set at index 12 is kept as stored.
    /// </summary>
    [Fact]
    public void Body_ComesFromBody2WhenBodyLacksIt()
    {
        var body = Resolve(January31, "CEnemyBehaviourLoot.Zurul");

        Assert.NotNull(body);
        Assert.Equal("Body2/0001.clump", body.BodyAddress);
        Assert.Equal("Body2", body.BodySet);
        Assert.Equal("ZURUL_BODY", body.BodyPartName);
        Assert.Equal("Heads/0001.clump", body.HeadAddress);
        Assert.Equal("guardhead", body.HeadPartName);
        Assert.Equal("Body2", body.AnimationSet);
        Assert.Null(body.UnavailableReason);
    }

    /// <summary>
    ///     The November 2006 indices are one higher: the same template read with the January indices takes its head name
    ///     as its body and finds no body.
    /// </summary>
    [Fact]
    public void NovemberIndices_AreOneHigher()
    {
        var november = Resolve(November21, "CEnemyBehaviourLoot.Prisoner");
        var january = Resolve(January31, "CEnemyBehaviourLoot.Prisoner");

        Assert.NotNull(november);
        Assert.Equal("Body/0000.clump", november.BodyAddress);
        Assert.Equal("Heads/0002.clump", november.HeadAddress);
        Assert.Null(november.AnimationSet);
        Assert.NotNull(january);
        Assert.Null(january.BodyAddress);
        Assert.Equal("MageHead", january.BodyPartName);
        Assert.Contains("neither set Body nor set Body2", january.UnavailableReason, StringComparison.Ordinal);
    }

    /// <summary>A template's own CLUMP is its body even when it names a body part too.</summary>
    [Fact]
    public void OwnClump_IsTheBody()
    {
        var body = Resolve(January31, "CEnemyBehaviourLoot.Guard");

        Assert.NotNull(body);
        Assert.Equal("CEnemyBehaviourLoot.Guard/0000.clump", body.BodyAddress);
        Assert.Null(body.BodySet);
        Assert.Equal("Prison_Guard", body.BodyPartName);
    }

    /// <summary>An effect (RWS) is never a body, and a template naming no part says so.</summary>
    [Fact]
    public void EffectOnly_HasNoBody()
    {
        var body = Resolve(January31, "CEnemyBehaviourLoot.Mage");

        Assert.NotNull(body);
        Assert.Null(body.BodyAddress);
        Assert.Contains("only an effect", body.UnavailableReason, StringComparison.Ordinal);
    }

    /// <summary>A build the indices are not known for names no part; a container is no character.</summary>
    [Fact]
    public void UnknownBuild_And_Container()
    {
        var unknown = Resolve(null, "CEnemyBehaviourLoot.Zurul");

        Assert.NotNull(unknown);
        Assert.Null(unknown.BodyAddress);
        Assert.Null(unknown.HeadPartName);
        Assert.Contains("not known", unknown.UnavailableReason, StringComparison.Ordinal);
        Assert.Null(Resolve(January31, "CContainerBehaviour.Box"));
    }

    /// <summary>The template records carry the body fields, and the actor list lists exactly the characters.</summary>
    [Fact]
    public void TemplateRecords_ListTheCharacters()
    {
        var set = Read(Members());
        var records = OblivionPspActorRecords.Build(set, null, January31, NoEditorIds, new OblivionPspMemberFields());

        var list = ClassicActorLists.For(BethesdaGame.OblivionPsp, records);

        Assert.NotNull(list);
        Assert.Equal(4, list.Actors.Count);
        var zurul = Assert.Single(list.Actors, static actor => actor.OblivionPspModel?.Body == "Body2/0001.clump");
        Assert.Equal("Body2", zurul.OblivionPspModel?.BodySet);
        Assert.Equal("Heads/0001.clump", zurul.OblivionPspModel?.Head);
        Assert.Equal("Character", zurul.Kind);
        Assert.Equal(ZurulStats, zurul.Stats.Select(static stat => stat.Name));
        Assert.Equal("Body2/0001.clump (Body2)", zurul.Stats[0].Value);
        var guard = Assert.Single(list.Actors,
            static actor => actor.OblivionPspModel?.Body == "CEnemyBehaviourLoot.Guard/0000.clump");
        Assert.Null(guard.OblivionPspModel?.BodySet);
        Assert.Equal(2, list.Actors.Count(static actor => actor.OblivionPspModel?.Body is null));
    }

    /// <summary>Only template records that state a body or its absence are listed; another record type is not.</summary>
    [Fact]
    public void ActorList_SkipsRecordsWithoutABodyStatement()
    {
        GenericEsmRecord[] records =
        [
            Record("OPTM", 1, ("ActorBody", "Body/0000.clump"), ("ActorBodySource", "own model")),
            Record("OPTM", 2),
            Record("OPTM", 3, ("ActorBodyUnavailable", "It attaches no model of its own and names no body part.")),
            Record("OPSP", 4, ("ActorBody", "Body/0001.clump"), ("ActorBodySource", "Body"))
        ];

        var list = OblivionPspActors.Build(records, "OblivionPsp");

        Assert.Equal(ListedIds, list.Actors.Select(static actor => actor.FormId));
        Assert.Equal("Body/0000.clump (own model)", list.Actors[0].Stats[0].Value);
        Assert.Null(list.Actors[0].OblivionPspModel?.BodySet);
        Assert.Equal("none: It attaches no model of its own and names no body part.", list.Actors[1].Stats[0].Value);
    }

    private static GenericEsmRecord Record(string type, uint formId, params (string Field, string Value)[] fields)
    {
        return new GenericEsmRecord
        {
            FormId = formId,
            RecordType = type,
            EditorId = "R" + formId.ToString(CultureInfo.InvariantCulture),
            Fields = fields.ToDictionary(static pair => pair.Field, static pair => (object?)pair.Value,
                StringComparer.Ordinal)
        };
    }

    private OblivionPspActorBody? Resolve(string? label, string member)
    {
        var set = Read(Members());
        var template = Assert.Single(set.Templates, candidate => candidate.MemberName == member);
        return OblivionPspActorBody.Resolve(template, set.SpareParts, label);
    }

    private static (string Name, byte[] Data)[] Members()
    {
        var guard = new Guid("b0b0b0b0-0000-0000-0000-000000000001");
        var effect = new Guid("b0b0b0b0-0000-0000-0000-000000000002");
        return
        [
            ("Heads", SpareSet("Head",
                Resource("GuardHead", Id(1), "rwID_RWS", "g.rws", Payload),
                Resource("GuardHead", Id(2), "rwID_CLUMP", "g.dff", Payload),
                Resource("MageHead", Id(3), "rwID_CLUMP", "m.dff", Payload),
                Resource(string.Empty, Id(4), "rwID_TEXDICTIONARY", "h.txd", Payload))),
            ("Body", SpareSet("Body", Resource("MageHead2", Id(5), "rwID_CLUMP", "b.dff", Payload))),
            ("Body2", SpareSet("Body2",
                Resource("Rhalta_Mage_Body", Id(6), "rwID_CLUMP", "r.dff", Payload),
                Resource("Zurul_Body", Id(7), "rwID_CLUMP", "z.dff", Payload))),
            ("Unnamed", SpareSet(string.Empty, Resource("Zurul_Body", Id(8), "rwID_CLUMP", "u.dff", Payload))),
            ("CEnemyBehaviourLoot.Zurul", Template([],
                [],
                (10, "guardhead"), (11, "ZURUL_BODY"), (12, "Body2"))),
            ("CEnemyBehaviourLoot.Prisoner", Template([],
                [],
                (11, "MageHead"), (12, "MAGEHEAD2"))),
            ("CEnemyBehaviourLoot.Guard", Template([Resource("Guard", guard, "rwID_CLUMP", "c.dff", Payload)],
                [guard],
                (10, "GuardHead"), (11, "Prison_Guard"), (12, "Body"))),
            ("CEnemyBehaviourLoot.Mage", Template([Resource(string.Empty, effect, "rwID_RWS", "e.rws", Payload)],
                [effect])),
            ("CContainerBehaviour.Box", Concat(Registry(("CContainerBehaviour", 1)),
                Entity("CContainerBehaviour", Id(9), 0, Named(string.Empty), Place(Placement(Vector3.Zero)))))
        ];
    }

    private static byte[] SpareSet(string name, params byte[][] resources)
    {
        List<byte[]> parts = [Registry((Spare, 1))];
        parts.AddRange(resources);
        parts.Add(Entity(Spare, Id(100), 0, Section(Spare, (0u, Padded(name))), Named(string.Empty)));
        return Concat([.. parts]);
    }

    private static byte[] Template(byte[][] resources, Guid[] attachments, params (uint Index, string Text)[] parts)
    {
        List<byte[]> sections = [];
        if (attachments.Length > 0)
        {
            sections.Add(Attach(attachments));
        }

        if (parts.Length > 0)
        {
            sections.Add(Section(Character, parts.Select(static part => (part.Index, Padded(part.Text))).ToArray()));
        }

        sections.Add(Named(string.Empty));
        sections.Add(Place(Placement(Vector3.Zero)));
        List<byte[]> members = [Registry((Loot, 1))];
        members.AddRange(resources);
        members.Add(Entity(Loot, Id(200), 0, [.. sections]));
        return Concat([.. members]);
    }

    private static Guid Id(int number)
    {
        return new Guid(number, 0x0B0D, 0x0001, 0, 0, 0, 0, 0, 0, 0, 0);
    }

    private OblivionPspActorSet Read((string Name, byte[] Data)[] members)
    {
        var path = Path.Combine(_root, Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture) + ".ARC");
        File.WriteAllBytes(path, Pack(members));
        using var pack = OblivionPspPackSource.OpenFile(path);
        return OblivionPspActorSet.Load(pack, TestContext.Current.CancellationToken);
    }
}
