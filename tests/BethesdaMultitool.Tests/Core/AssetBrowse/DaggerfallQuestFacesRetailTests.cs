using System.Globalization;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Vfs;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     Opt-in (<c>RUN_BUCKET_B=1</c>) checks of the quest page's faces over every quest of the Steam install, the 1.0
///     CD and the 1996 demo (Betony): how many face actions there are and what their records state, how many candidate
///     faces that leaves, and that every candidate draws from the install's own sheets and ART_PAL.COL; and, on the
///     1.0 CD, that every quest page draws them through the mounted install as Explore opens it (Steam's pages:
///     <c>DaggerfallQuestPageRetailTests</c>).
/// </summary>
/// <remarks>
///     The figures were measured for DF-QUEST-PORTRAITS by a read-only Python mirror of the QBN tiling and of this
///     package's candidate rule (the package's <c>tools/measure_faces.py</c>), whose face action counts reproduce the
///     pinned "HUD faces" of <c>DaggerfallQuestViewRetailTests</c> (Steam 23, CD 22). Every FACE sheet of every
///     Daggerfall build holds ten records and KIDS00I0 four (the 1995 demos ship no KIDS00I0 and decode no quest).
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class DaggerfallQuestFacesRetailTests
{
    private const string BetonyArena2 =
        @"Builds\The Elder Scrolls II - Daggerfall (1996-10-21, PC - Demo)\Dag\DAGDEMO\ARENA2";

    [Fact]
    public void Steam_TheFaceCensus_AndEveryCandidateDraws()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var arena2 = RealAssetPaths.Classics.Daggerfall();
        Assert.SkipWhen(arena2 is null, RealAssetPaths.SkipMessage("Daggerfall (ARENA2)"));

        AssertCensus(arena2, DaggerfallQbnBuild.Release107,
            "actions 23, op 55 21, op 63 2, quests 21; op 55 female 6, male 1, either 14; children yes 4, no 7, " +
            "unstated 12; candidates 714");
    }

    [Fact]
    public void Cd_TheFaceCensus_AndEveryCandidateDraws()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var arena2 = RealAssetPaths.Classics.DaggerfallCdArena2();
        Assert.SkipWhen(arena2 is null, RealAssetPaths.SkipMessage("the Daggerfall 1.0 CD (ARENA2)"));

        AssertCensus(arena2, DaggerfallQbnBuild.Release10,
            "actions 22, op 55 20, op 63 2, quests 20; op 55 female 6, male 1, either 13; children yes 4, no 6, " +
            "unstated 12; candidates 674");
    }

    [Fact]
    public void Betony_TheFaceCensus_AndEveryCandidateDraws()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var arena2 = RealAssetPaths.SampleDirectory(BetonyArena2);
        Assert.SkipWhen(arena2 is null, RealAssetPaths.SkipMessage(BetonyArena2));

        // The demo's own COUNT.DAT gives the operand counts; the build only names the opcodes, which faces do not use.
        AssertCensus(arena2, DaggerfallQbnBuild.Release107,
            "actions 5, op 55 4, op 63 1, quests 5; op 55 female 1, male 0, either 3; children yes 0, no 1, " +
            "unstated 4; candidates 194");
    }

    /// <summary>
    ///     The 1.0 CD opened as Explore opens a game root, PACKED.DAT layered in: every quest page prepared through the
    ///     mounted file system draws its faces from it, 674 pictures in 20 of the 231 quests, nothing left undrawn (the
    ///     sheets and ART_PAL.COL are loose in ARENA2, measured). ⛔ Near miss: a mounted read the preparation refuses
    ///     (a path spelled otherwise than the mount's entry, a bound too small), which leaves every sheet undrawn while
    ///     the census above, reading the files directly, stays green.
    /// </summary>
    [Fact]
    public async Task Cd_EveryQuestPage_DrawsItsFacesThroughTheMountedInstall()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var arena2 = RealAssetPaths.Classics.DaggerfallCdArena2();
        Assert.SkipWhen(arena2 is null, RealAssetPaths.SkipMessage("the Daggerfall 1.0 CD (ARENA2)"));
        var install = Directory.GetParent(Path.TrimEndingDirectorySeparator(arena2))?.FullName
                      ?? throw new InvalidOperationException("ARENA2 has no install parent.");
        // The fixture's session disposes it first, when the fixture goes; a second Dispose does nothing.
        using var mounted = GameFileSystem.OpenGameRoot(GameProfiles.For(BethesdaGame.Daggerfall), install);
        await using var fixture = await PreviewFixture.CreateAsync(mounted, DaggerfallQbnBuild.Release10);
        var leaves = fixture.Source.Session.Root.Children
            .Where(child => child.Kind != AssetNodeKind.Folder &&
                            child.Name.EndsWith(".QBN", StringComparison.OrdinalIgnoreCase))
            .ToList();

        var refused = new List<string>();
        var notDrawn = new List<string>();
        var faceQuests = 0;
        var pictures = 0;
        foreach (var leaf in leaves)
        {
            var preview = await fixture.Previews.PrepareAsync(leaf, TestContext.Current.CancellationToken);
            if (preview.Status != DaggerfallQuestPreparationStatus.Prepared)
            {
                refused.Add(leaf.Name + ": " + preview.Status.ToString() + " " + preview.Reason);
                continue;
            }

            notDrawn.AddRange(preview.Faces.NotDrawn.Select(name => leaf.Name + ": " + name));
            faceQuests += preview.Faces.Pictures.Count > 0 ? 1 : 0;
            pictures += preview.Faces.Pictures.Count;
        }

        Assert.Empty(refused);
        Assert.Empty(notDrawn);
        Assert.Equal((231, 20, 674), (leaves.Count, faceQuests, pictures));
    }

    private static void AssertCensus(string arena2, DaggerfallQbnBuild build, string expected)
    {
        var opcodes = DaggerfallQbnOpcodes.ForDataRoot(arena2, build);
        var views = DaggerfallQuestFile.EnumerateNames(arena2)
            .Select(name => DaggerfallQuestView.Build(DaggerfallQuestFile.Load(arena2, name, opcodes))).ToList();
        var perQuest = views.Select(view => DaggerfallQuestFaces.Of(view)).ToList();
        var faces = perQuest.SelectMany(list => list).ToList();
        var npcFaces = faces.Where(face => face.Opcode == 55).ToList();

        var census = string.Create(CultureInfo.InvariantCulture,
            $"actions {faces.Count}, op 55 {npcFaces.Count}, op 63 {faces.Count(face => face.Opcode == 63)}, " +
            $"quests {perQuest.Count(list => list.Count > 0)}; " +
            $"op 55 female {npcFaces.Count(face => face.Sexes is [DaggerfallQuestFaceSex.Female])}, " +
            $"male {npcFaces.Count(face => face.Sexes is [DaggerfallQuestFaceSex.Male])}, " +
            $"either {npcFaces.Count(face => face.Sexes.Count == 2)}; " +
            $"children yes {faces.Count(face => face.Children == DaggerfallQuestFaceChildren.Yes)}, " +
            $"no {faces.Count(face => face.Children == DaggerfallQuestFaceChildren.No)}, " +
            $"unstated {faces.Count(face => face.Children == DaggerfallQuestFaceChildren.Unstated)}; " +
            $"candidates {faces.Sum(face => face.Candidates.Count)}");
        Assert.Equal(expected, census);

        // Every candidate of every quest draws from the install's own files: none is named as not drawn.
        foreach (var list in perQuest.Where(list => list.Count > 0))
        {
            var gallery = DaggerfallQuestFacePictures.Draw(list, (name, limit) => ReadFile(arena2, name, limit),
                TestContext.Current.CancellationToken);
            Assert.Empty(gallery.NotDrawn);
            Assert.Equal(list.Sum(face => face.Candidates.Count), gallery.Pictures.Count);
            Assert.All(gallery.Pictures, picture => Assert.InRange(picture.Width,
                19 * DaggerfallQuestFacePictures.Scale, 35 * DaggerfallQuestFacePictures.Scale));
        }
    }

    private static byte[]? ReadFile(string arena2, string name, int limit)
    {
        var path = Directory.EnumerateFiles(arena2).FirstOrDefault(file =>
            string.Equals(Path.GetFileName(file), name, StringComparison.OrdinalIgnoreCase));
        return path is null || new FileInfo(path).Length > limit ? null : File.ReadAllBytes(path);
    }
}
