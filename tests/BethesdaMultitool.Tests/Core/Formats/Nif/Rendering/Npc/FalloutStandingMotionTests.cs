// SPDX-License-Identifier: 0BSD
using System.Text;
using BethesdaMultitool.Core.Formats.Esm.Conversion.Models;
using BethesdaMultitool.Core.Formats.Havok;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Appearance;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Appearance.Scanning;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;
using BethesdaMultitool.Core.Games;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Npc;

/// <summary>
///     Which body subgraph a Fallout 4 person stands in: the race's table read in record order, then the entry whose
///     actor keywords the person all carries, the most keywords first, as the game qualifies them.
/// </summary>
public sealed class FalloutStandingMotionTests
{
    private const uint Human = 0x13746, TemplateRace = 0x166729;
    private const uint FemaleKeyword = 0x84486, Irritated = 0x24593, Injured = 0x345ae;
    private const string Animations = @"Actors\Character\Animations";
    private const string Neutral = Animations + @"\MT\Neutral";
    private const string Angry = Animations + @"\MT\Irritated";

    /// <summary>A man with no keywords takes the entry that asks for none.</summary>
    [Fact]
    public void APlainManStandsInTheNeutralFolders()
    {
        var notes = new List<string>();
        Assert.Equal([Neutral, Animations], Folders([], female: false, notes));
        Assert.Empty(notes);
    }

    /// <summary>A woman takes the female entry; first-person and targeted entries never qualify.</summary>
    [Fact]
    public void AWomanTakesTheFemaleEntry() => Assert.Equal([Neutral + @"\Female", Neutral], Folders([], true, []));

    /// <summary>Of the entries that fit, the one asking for more keywords wins, wherever it stands.</summary>
    [Fact]
    public void TheEntryWithTheMostKeywordsWins()
    {
        Assert.Equal([Angry + @"\Female", Angry], Folders([Irritated], true, []));
        Assert.Equal([Angry, Neutral], Folders([Irritated], false, []));
    }

    /// <summary>Equal fits take the first in the table, and the notes say so.</summary>
    [Fact]
    public void EqualFitsTakeTheFirstAndSaySo()
    {
        var notes = new List<string>();
        Assert.Equal([Neutral + @"\Female", Neutral], Folders([Irritated], true, notes, combined: false));
        Assert.Contains(notes, static note => note.StartsWith("2 body subgraphs", StringComparison.Ordinal));
    }

    /// <summary>Without the female keyword's default object a woman stands as a man, with a note.</summary>
    [Fact]
    public void AMissingFemaleKeywordIsNoted()
    {
        var notes = new List<string>();
        Assert.Equal([Neutral, Animations], Folders([], true, notes, femaleObject: false));
        Assert.Contains(notes, static note => note.Contains(FalloutSubgraphSelection.FemaleKeywordObject, StringComparison.Ordinal));
    }

    /// <summary>A race with a table of its own uses it, not its template race's.</summary>
    [Fact]
    public void ARacesOwnTableComesFirst()
    {
        var index = Index(combined: true, femaleObject: true);
        var race = new RaceScanEntry { SubgraphTemplateRaceFormId = TemplateRace, Subgraphs = [Entry([], ["Own"])] };
        Assert.Equal(["Own"], FalloutSubgraphSelection.Folders(index, race, [], false, []).ToArray());
    }

    /// <summary>Each entry ends at its flags; a table that stops inside one is noted.</summary>
    [Fact]
    public void TheTableReaderClosesEachEntryAtItsFlags()
    {
        AnalyzerSubrecordInfo[] fields =
        [
            Field("SAKD", BitConverter.GetBytes(FemaleKeyword)), Field("SGNM", Text("MTBehavior.hkx")),
            Field("SAPT", Text(Neutral + @"\Female")), Field("SAPT", Text(Neutral)), Field("SRAF", [0, 0, 0, 0]),
            Field("STKD", BitConverter.GetBytes(Irritated)), Field("SRAF", [1, 0, 1, 0]), Field("SAPT", Text("Rest"))
        ];
        var issues = new List<string>();
        var table = FalloutSubgraphTableReader.Read(fields, false, issues);
        Assert.Equal(2, table.Count);
        Assert.Equal([FemaleKeyword], table[0].ActorKeywords);
        Assert.Equal("MTBehavior.hkx", table[0].BehaviorGraph);
        Assert.Equal([Neutral + @"\Female", Neutral], table[0].AnimationFolders);
        Assert.Equal(0, table[0].Role);
        Assert.False(table[0].FirstPerson);
        Assert.Equal([Irritated], table[1].TargetKeywords);
        Assert.Equal(1, table[1].Role);
        Assert.True(table[1].FirstPerson);
        Assert.Contains(issues, static issue => issue.Contains("ends inside an entry", StringComparison.Ordinal));
    }

    /// <summary>
    ///     The rig comes from the project's one character, each path written from the project's folder: the Scorched's
    ///     character steps up to the human rig, whose authored ".HKT" is kept as ".hkx".
    /// </summary>
    [Fact]
    public void TheRigIsTheOneTheProjectsCharacterNames()
    {
        var files = new Dictionary<string, Havok2010Packfile>(StringComparer.OrdinalIgnoreCase)
        {
            [@"meshes\actors\scorched\scorchedproject.hkx"] = Project(@"Characters\ScorchedCharacter.hkx"),
            [@"meshes\actors\scorched\Characters\ScorchedCharacter.hkx"] = Character(@"..\Character\CharacterAssets\skeleton.HKT")
        };
        Assert.Equal(@"meshes\actors\Character\CharacterAssets\skeleton.hkx",
            FalloutActorRig.Find(@"meshes\actors\scorched\scorchedproject.hkx", path => files.GetValueOrDefault(path)));
        Assert.Throws<InvalidDataException>(() => FalloutActorRig.Find(@"meshes\actors\other\project.hkx",
            path => files.GetValueOrDefault(path)));
    }

    /// <summary>A project with no character or two, one that moves its characters, and a path out of meshes are refused.</summary>
    [Fact]
    public void AProjectWithoutOneCharacterOrLeavingMeshesIsRefused()
    {
        Assert.Throws<InvalidDataException>(() => FalloutActorRig.Find("p.hkx", _ => Project()));
        Assert.Throws<InvalidDataException>(() => FalloutActorRig.Find("p.hkx", _ => Project("a.hkx", "b.hkx")));
        Assert.Throws<NotSupportedException>(() => FalloutActorRig.Find("p.hkx", _ => Project("a.hkx") with
        {
            ProjectStrings = [new Havok2010ProjectStringData(default, [], [], ["a.hkx"], [], null, null, "Elsewhere", null, null)]
        }));
        Assert.Throws<InvalidDataException>(() => FalloutActorRig.Join(@"meshes\p.hkx", @"..\skeleton.hkt"));
        Assert.Equal(@"meshes\a\c.hkx", FalloutActorRig.Join(@"meshes\a\b\p.hkx", @".\..\c.hkx"));
    }

    /// <summary>The standing idle is looked for in each folder in turn, below the meshes folder.</summary>
    [Fact]
    public void TheStandingClipIsSoughtInEachFolderInTurn() =>
        Assert.Equal([@"meshes\" + Neutral + @"\Female\PoseA_Idle1.hkx", @"meshes\a\b\PoseA_Idle1.hkx"],
            FalloutActorStandingPose.ClipPaths([Neutral + @"\Female\", "a/b", " "]).ToArray());

    private static Havok2010Packfile Project(params string?[] characters) => Empty() with
    {
        ProjectStrings = [new Havok2010ProjectStringData(default, [], [], [.. characters], [], null, null, null, null, null)]
    };

    private static Havok2010Packfile Character(string rig) => Empty() with
    {
        CharacterStrings = [new Havok2010CharacterStringData(default, [], [], "Character", rig, rig, "Behaviors\\Root.hkx")]
    };

    private static Havok2010Packfile Empty() => new([], [], [], [], default, [], [], [], [], []);

    private static string[] Folders(uint[] keywords, bool female, List<string> notes, bool combined = true,
        bool femaleObject = true)
    {
        var index = Index(combined, femaleObject);
        return FalloutSubgraphSelection.Folders(index, index.Races[Human], keywords, female, notes).ToArray();
    }

    /// <summary>The human race borrows its table, which holds entries that must never qualify around the real ones.</summary>
    private static NpcAppearanceIndex Index(bool combined, bool femaleObject)
    {
        var index = new NpcAppearanceIndex { Game = BethesdaGame.Fallout4 };
        if (femaleObject)
        {
            index.FalloutDefaultObjects[FalloutSubgraphSelection.FemaleKeywordObject] = FemaleKeyword;
        }
        List<FalloutSubgraph> table =
        [
            Entry([Injured], ["Injured"]),
            Entry([FemaleKeyword], ["Targeted"], target: [Irritated]),
            Entry([FemaleKeyword], ["First person"], firstPerson: true),
            Entry([], [Neutral, Animations]),
            Entry([], ["Weapon"], role: 1),
            Entry([FemaleKeyword], [Neutral + @"\Female", Neutral]),
            Entry([Irritated], [Angry, Neutral])
        ];
        if (combined)
        {
            table.Add(Entry([Irritated, FemaleKeyword], [Angry + @"\Female", Angry]));
        }
        index.Races[TemplateRace] = new RaceScanEntry { Subgraphs = table };
        index.Races[Human] = new RaceScanEntry { SubgraphTemplateRaceFormId = TemplateRace };
        return index;
    }

    private static FalloutSubgraph Entry(uint[] actor, string[] folders, uint[]? target = null, ushort role = 0,
        bool firstPerson = false) => new(actor, target ?? [], "MTBehavior.hkx", folders, role, firstPerson);

    private static AnalyzerSubrecordInfo Field(string signature, byte[] data) =>
        new() { Signature = signature, Data = data, Offset = 0 };

    private static byte[] Text(string value) => Encoding.ASCII.GetBytes(value + "\0");
}
