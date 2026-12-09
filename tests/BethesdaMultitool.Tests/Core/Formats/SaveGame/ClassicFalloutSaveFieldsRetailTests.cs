using BethesdaMultitool.Core.Formats.SaveGame;
using BethesdaMultitool.Core.Formats.Tactics;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.SaveGame;

[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", BucketBTestGuard.Category)]
public sealed class ClassicFalloutSaveFieldsRetailTests
{
    [Fact]
    public void Fallout1ProjectsCharacterDateAndCampaignGlobalsFromTheStagedSlot()
    {
        var details = Staged(BethesdaGame.Fallout1, "Fallout (2023-6-13, Steam - Final)");
        Has(details, "Character", "Name", "Cal");
        Has(details, "Character", "Strength", "7");
        Has(details, "Character", "Max hit points", "34");
        Has(details, "Location", "Current map", "V13ENT.sav");
        Has(details, "Time", "Game date", "2161-12-05");
        Has(details, "Time", "Game clock (raw)", "264861");
        Has(details, "Game variables", "NUM_RADSCORPIONS", "9");
        Has(details, "Game variables", "VAULT_WATER", "150");
        Assert.Equal(618, details.Fields.Count(f => f.Section == "Game variables"));
        var slot = Path.GetDirectoryName(details.SourcePath)!;
        var byDirectory = ClassicFalloutSaveFields.TryRead(slot);
        Assert.NotNull(byDirectory);
        Assert.Equal(details.SourcePath, byDirectory.SourcePath);
    }

    [Fact]
    public void Fallout2ProjectsTheSavedReputationAndTrialState()
    {
        var details = Staged(BethesdaGame.Fallout2, "Fallout 2 (2022-7-1, Steam - Final)");
        Has(details, "Character", "Name", "Shaquanda");
        Has(details, "Location", "Current map", "ARVILLAG.sav");
        Has(details, "Time", "Game date", "2241-07-25");
        Has(details, "Time", "Game clock (raw)", "315657");
        Has(details, "Game variables", "GVAR_PLAYER_REPUTATION", "15");
        Has(details, "Game variables", "GVAR_START_ARROYO_TRIAL", "1");
        Has(details, "Game variables", "GVAR_TOWN_REP_ARROYO", "65");
        Assert.Equal(696, details.Fields.Count(f => f.Section == "Game variables"));
    }

    [Fact]
    public void TacticsProjectsMissionClockAndSavedCampaignState()
    {
        var details = Staged(BethesdaGame.FalloutTactics,
            "Fallout Tactics - Brotherhood of Steel (2023-6-13, Steam - Final)");
        Has(details, "Save", "Name", "Snake");
        Has(details, "Location", "Mission", "Brahmin Wood");
        Has(details, "Location", "Mission path", "campaigns/missions/core/mission01.mis");
        Has(details, "Location", "Current location ID", "mission_name_01");
        Has(details, "Time", "Game time", "Jan 1 2197.  06:29");
        Has(details, "Campaign variables", "CVAR_M10_MUTANTLAB", "SALVAGED");
        Assert.Equal(95, details.Fields.Count(f => f.Section == "Campaign variables"));
    }

    [Fact]
    public void TacticsListsTheCampaignSaveAndSkipsItsExtractedMissionSnapshot()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var source = RealAssetPaths.SampleFile(Path.Combine("Builds",
            "Fallout Tactics - Brotherhood of Steel (2023-6-13, Steam - Final)", "core", "user", "save", "Snake.sav"));
        Assert.SkipWhen(source is null, RealAssetPaths.SkipMessage("staged Tactics retail save"));
        var original = File.ReadAllBytes(source);
        var archive = TacticsSaveFile.Parse(original, Path.GetFileName(source));
        var mission = Assert.Single(archive.Entries, e => e.Path == "user/$$current$$/mission01.sav");
        using var temp = new CliExeRunner.TempDirectory();
        var directory = Directory.CreateDirectory(Path.Combine(temp.Path, "core", "user", "save"));
        var campaignPath = Path.Combine(directory.FullName, "campaign.sav");
        var snapshotPath = Path.Combine(directory.FullName, "mission.sav");
        File.WriteAllBytes(campaignPath, original);
        File.WriteAllBytes(snapshotPath, mission.Bytes.ToArray());

        var onlySlot = Assert.Single(ClassicFalloutSaveFields.EnumeratePaths(BethesdaGame.FalloutTactics, temp.Path));
        Assert.Equal(campaignPath, onlySlot, StringComparer.OrdinalIgnoreCase);
        Assert.Null(ClassicSaveDetails.TryRead(snapshotPath));
    }

    [Theory]
    [InlineData(BethesdaGame.Fallout1, "Fallout")]
    [InlineData(BethesdaGame.Fallout2, "Fallout 2")]
    [InlineData(BethesdaGame.FalloutTactics, "Fallout Tactics")]
    public void SteamInstallDiscoversOnlyReadableSavesForItsGame(BethesdaGame game, string steamFolder)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.SteamGameDirectory(steamFolder, string.Empty);
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage(steamFolder));
        var paths = ClassicFalloutSaveFields.EnumeratePaths(game, root).ToList();
        Assert.SkipWhen(paths.Count == 0, RealAssetPaths.SkipMessage($"a played {steamFolder} Steam save"));
        foreach (var path in paths)
        {
            var details = ClassicFalloutSaveFields.TryRead(path);
            Assert.NotNull(details);
            Assert.Equal(game, details.Game);
            Assert.Contains(details.Fields, f => f.Section == "Location" && f.Value.Length > 0);
            Assert.Contains(details.Fields, f => f.Section == "Time" && f.Value.Length > 0);
        }
    }

    private static ClassicSaveDetails Staged(BethesdaGame game, string build)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.SampleDirectory(Path.Combine("Builds", build));
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage(build));
        var paths = ClassicFalloutSaveFields.EnumeratePaths(game, root);
        var path = Assert.Single(paths, p => game == BethesdaGame.FalloutTactics
            ? Path.GetFileName(p).Equals("Snake.sav", StringComparison.OrdinalIgnoreCase)
            : Path.GetFileName(Path.GetDirectoryName(p)!).Equals("SLOT01", StringComparison.OrdinalIgnoreCase));
        var details = ClassicFalloutSaveFields.TryRead(path);
        Assert.NotNull(details);
        Assert.Equal(game, details.Game);
        return details;
    }

    private static void Has(ClassicSaveDetails details, string section, string name, string value)
    {
        var field = Assert.Single(details.Fields, f => f.Section == section && f.Name == name && f.Value == value);
        Assert.Equal(section is "Game variables" or "Campaign variables", field.IsSourceName);
    }
}
