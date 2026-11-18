using BethesdaMultitool.Core.EsmView.Dialogue;
using BethesdaMultitool.Core.Formats.Tes3;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Semantic;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Tes3;

/// <summary>
///     The game the loader gives the real Morrowind masters (MW-GAME-IDENTITY P1): the installed Steam Morrowind.esm,
///     Tribunal.esm and Bloodmoon.esm, the 2002-5-18 Xbox master and the Game of the Year Xbox master of 2003-10-21
///     (each begins "TES3": HEDR 1.2 on the 2002 Xbox master, 1.3 on the others), each loaded alone through the cache's
///     SemanticFileLoader route, and the Steam Data Files folder merged as <c>dialogue tree</c> merges it. Every one
///     must carry Morrowind in its scan and its collection, with IsTes3; before P1 each was Unknown. On Morrowind.esm
///     the Dialogue tab's player-line rule (DialogueStepRules.PlayerSpeaks with the load's game) answers no on topics
///     of the Greeting, Voice, Persuasion and Journal types and yes on regular topics; the topics and their types were
///     measured on the installed master on November 17, 2026 by
///     TestOutput/matrix-plan-20261116/MW-GAME-IDENTITY/scripts-p1/dial_types.py (dial-types-morrowind.txt beside it:
///     "Greeting 5" type 2 with 1,409 INFO records, "latest rumors" type 0 with 266, "little advice" type 0 with 236,
///     "Hello" type 1 with 3,260, "Intimidate Success" the first type 3 topic, "A1_6_AddhiranirrInformant" the first
///     type 4 topic). Near misses: any of them Unknown; PlayerSpeaks null (the Unknown arm).
/// </summary>
[Trait("Category", TestCategories.BucketB)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class Tes3GameIdentityRetailTests
{
    /// <summary>Each Steam master, loaded alone: Morrowind in the scan and the collection, with IsTes3.</summary>
    [Theory]
    [InlineData("Morrowind.esm")]
    [InlineData("Tribunal.esm")]
    [InlineData("Bloodmoon.esm")]
    public async Task ASteamMaster_LoadsAsMorrowind(string fileName)
    {
        var folder = SteamDataFiles();
        var path = Path.Combine(folder, fileName);
        Assert.SkipUnless(File.Exists(path), RealAssetPaths.SkipMessage(fileName));

        await AssertLoadsAsMorrowindAsync(path);
    }

    /// <summary>Each Xbox master (Data Files\Morrowind.esm of its build): Morrowind, with IsTes3.</summary>
    [Theory]
    [InlineData("xbox-2002")]
    [InlineData("xbox-goty")]
    public async Task AnXboxMaster_LoadsAsMorrowind(string build)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = build == "xbox-2002"
            ? RealAssetPaths.Consoles.MorrowindXboxBuild()
            : RealAssetPaths.Consoles.MorrowindXboxGotyBuild();
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("the Morrowind Xbox build (" + build + ")"));
        var path = Path.Combine(root, "Data Files", "Morrowind.esm");
        Assert.SkipUnless(File.Exists(path), RealAssetPaths.SkipMessage(path));

        await AssertLoadsAsMorrowindAsync(path);
    }

    /// <summary>
    ///     The Steam Data Files folder merged as <c>dialogue tree</c> on a folder merges it
    ///     (SemanticSourceSetBuilder.LoadMergedBaseDirectoryAsync: Morrowind, Tribunal, Bloodmoon): Morrowind, with
    ///     IsTes3. Near miss: a merge that keeps an Unknown game.
    /// </summary>
    [Fact]
    public async Task TheMergedDataFiles_LoadAsMorrowind()
    {
        var folder = SteamDataFiles();

        var merged = await SemanticSourceSetBuilder.LoadMergedBaseDirectoryAsync(folder,
            cancellationToken: TestContext.Current.CancellationToken);

        Assert.NotNull(merged);
        Assert.True(merged.Records.IsTes3);
        Assert.Equal(BethesdaGame.Morrowind, merged.Records.Game);
    }

    /// <summary>
    ///     On Morrowind.esm, the player's line by the load's own game: no on "Greeting 5" (Greeting), "Hello" (Voice),
    ///     "Intimidate Success" (Persuasion) and "A1_6_AddhiranirrInformant" (Journal); yes on "latest rumors" and
    ///     "little advice" (Regular Topic). Each topic's stored type is asserted first, as measured.
    /// </summary>
    [Theory]
    [InlineData("Greeting 5", Tes3DialogType.Greeting, false)]
    [InlineData("Hello", Tes3DialogType.Voice, false)]
    [InlineData("Intimidate Success", Tes3DialogType.Persuasion, false)]
    [InlineData("A1_6_AddhiranirrInformant", Tes3DialogType.Journal, false)]
    [InlineData("latest rumors", Tes3DialogType.RegularTopic, true)]
    [InlineData("little advice", Tes3DialogType.RegularTopic, true)]
    public async Task OnMorrowindEsm_ThePlayerSpeaksByTheTopicType(string topicName, Tes3DialogType type,
        bool playerSpeaks)
    {
        var path = Path.Combine(SteamDataFiles(), "Morrowind.esm");
        var loaded = await RealAssetEsmCache.LoadAsync(path, TestContext.Current.CancellationToken);
        var topic = Tes3DialogueTreeBuilder.For(loaded.Records).FindTopic(topicName);
        Assert.NotNull(topic);
        Assert.Equal(type, topic.Topic?.Tes3DialogType);

        var speaks = DialogueStepRules.PlayerSpeaks(topic, loaded.Records.Game);

        Assert.NotNull(speaks);
        Assert.Equal(playerSpeaks, speaks ?? !playerSpeaks);
    }

    /// <summary>
    ///     On Morrowind.esm every Choice step (Tes3DialogueTreeBuilder's synthetic topics, ids from
    ///     FirstChoiceStepFormId up) is the player's line, whatever its topic's type. Near miss: the Unknown arm
    ///     (null).
    /// </summary>
    [Fact]
    public async Task OnMorrowindEsm_EveryChoiceStepIsThePlayers()
    {
        var path = Path.Combine(SteamDataFiles(), "Morrowind.esm");
        var loaded = await RealAssetEsmCache.LoadAsync(path, TestContext.Current.CancellationToken);
        var steps = Tes3DialogueTreeBuilder.For(loaded.Records).ChoiceSteps;
        Assert.NotEmpty(steps);

        var answers = steps.Select(step => DialogueStepRules.PlayerSpeaks(step, loaded.Records.Game)).ToList();

        Assert.All(answers, answer => Assert.True(answer ?? false));
    }

    /// <summary>The installed Steam Data Files folder; skips when the opt-in is off or the game is absent.</summary>
    private static string SteamDataFiles()
    {
        var esm = RealAssetPaths.Masters.Morrowind();
        BucketBTestGuard.SkipUnlessEnabled();
        Assert.SkipWhen(esm is null, RealAssetPaths.SkipMessage("Morrowind.esm"));
        return Path.GetDirectoryName(esm)!;
    }

    /// <summary>
    ///     Loads <paramref name="path" /> through the cache and asserts the Morrowind label on both levels.
    /// </summary>
    private static async Task AssertLoadsAsMorrowindAsync(string path)
    {
        var loaded = await RealAssetEsmCache.LoadAsync(path, TestContext.Current.CancellationToken);

        var scan = loaded.RawResult.EsmRecords;
        Assert.NotNull(scan);
        Assert.True(scan.IsTes3);
        Assert.Equal(BethesdaGame.Morrowind, scan.Game);
        Assert.True(loaded.Records.IsTes3);
        Assert.Equal(BethesdaGame.Morrowind, loaded.Records.Game);
    }
}
