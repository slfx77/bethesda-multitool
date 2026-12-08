using BethesdaMultitool.Core.Formats.Esm.Records;
using BethesdaMultitool.Core.Formats.Esm.Runtime;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Appearance;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Npc;

/// <summary>
///     Retail check that RaceRecordScanner reads the Fallout 3 and New Vegas RACE ICON of head parts 2 to 5 (mouth,
///     lower teeth, upper teeth, tongue) per sex, and that NpcAppearanceFactory carries it onto the appearance under
///     the <c>textures\</c> root. The engine textures each part from that ICON
///     (facegen_shader_binding_decompiled_pdb_xenon.txt:2447-2458), so these races must not look human.
///     <para>
///         Expected values were read from both installed masters with an independent Python RACE reader; the three
///         races have the same FormIDs and the same head-part fields in both. Every race names the human mouth, teeth
///         and tongue meshes, so only the texture tells them apart. AfricanAmericanRaider: MouthRaider and the Raider
///         teeth and tongue for both sexes. Ghoul: MouthHuman with the Ghoul teeth and tongue. CaucasianOldAged: the
///         Raider teeth and tongue for the male only, the human ones for the female. Wrong readings rejected: an ICON
///         assigned to the wrong INDX (one slot early or late), to both sexes, or left unread (null, the NIF's own
///         human texture) fails at least one assertion.
///     </para>
/// </summary>
[Trait("Category", BucketBTestGuard.Category)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class FalloutRaceFacePartTextureRetailTests(ITestOutputHelper output)
{
    private const uint AfricanAmericanRaiderRaceFormId = 0x0004BF72;
    private const uint GhoulRaceFormId = 0x00003B3E;
    private const uint CaucasianOldAgedRaceFormId = 0x000987DF;

    private const string MouthHuman = @"Characters\Mouth\MouthHuman.dds";
    private const string MouthRaider = @"Characters\Mouth\MouthRaider.dds";
    private const string TeethLowerRaider = @"Characters\Mouth\TeethLowerRaider.dds";
    private const string TeethUpperRaider = @"Characters\Mouth\TeethUpperRaider.dds";
    private const string TongueRaider = @"Characters\Mouth\TongueRaider.dds";
    private const string TeethLowerGhoul = @"Characters\Mouth\TeethLowerGhoul.dds";
    private const string TeethUpperGhoul = @"Characters\Mouth\TeethUpperGhoul.dds";
    private const string TongueGhoul = @"Characters\Mouth\TongueGhoul.dds";
    private const string TeethLowerHuman = @"Characters\Mouth\TeethLowerHuman.dds";
    private const string TeethUpperHuman = @"Characters\Mouth\TeethUpperHuman.dds";
    private const string TongueHuman = @"Characters\Mouth\TongueHuman.dds";

    [Theory]
    [InlineData(BethesdaGame.Fallout3)]
    [InlineData(BethesdaGame.FalloutNewVegas)]
    public async Task RaceIcons_ForMouthTeethAndTongue_AreScannedPerSexAndReachTheAppearance(BethesdaGame game)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var token = TestContext.Current.CancellationToken;
        var master = game == BethesdaGame.Fallout3
            ? RealAssetPaths.Masters.Fallout3()
            : RealAssetPaths.Masters.FalloutNv();
        Assert.SkipWhen(master is null, RealAssetPaths.SkipMessage($"Installed {game} master"));

        var index = await LoadIndexAsync(master!, token);
        Assert.Equal(game, index.Game);

        var raider = Assert.Contains(AfricanAmericanRaiderRaceFormId, index.Races);
        Assert.Equal("AfricanAmericanRaider", raider.EditorId);
        Assert.Equal(MouthRaider, raider.MaleMouthTexturePath, true);
        Assert.Equal(MouthRaider, raider.FemaleMouthTexturePath, true);
        Assert.Equal(TeethLowerRaider, raider.MaleLowerTeethTexturePath, true);
        Assert.Equal(TeethUpperRaider, raider.MaleUpperTeethTexturePath, true);
        Assert.Equal(TongueRaider, raider.MaleTongueTexturePath, true);
        Assert.Equal(TongueRaider, raider.FemaleTongueTexturePath, true);

        var ghoul = Assert.Contains(GhoulRaceFormId, index.Races);
        Assert.Equal("Ghoul", ghoul.EditorId);
        Assert.Equal(MouthHuman, ghoul.MaleMouthTexturePath, true);
        Assert.Equal(TeethLowerGhoul, ghoul.MaleLowerTeethTexturePath, true);
        Assert.Equal(TeethLowerGhoul, ghoul.FemaleLowerTeethTexturePath, true);
        Assert.Equal(TeethUpperGhoul, ghoul.MaleUpperTeethTexturePath, true);
        Assert.Equal(TongueGhoul, ghoul.MaleTongueTexturePath, true);

        var aged = Assert.Contains(CaucasianOldAgedRaceFormId, index.Races);
        Assert.Equal("CaucasianOldAged", aged.EditorId);
        Assert.Equal(MouthHuman, aged.MaleMouthTexturePath, true);
        Assert.Equal(TeethLowerRaider, aged.MaleLowerTeethTexturePath, true);
        Assert.Equal(TeethUpperRaider, aged.MaleUpperTeethTexturePath, true);
        Assert.Equal(TongueRaider, aged.MaleTongueTexturePath, true);
        Assert.Equal(MouthHuman, aged.FemaleMouthTexturePath, true);
        Assert.Equal(TeethLowerHuman, aged.FemaleLowerTeethTexturePath, true);
        Assert.Equal(TeethUpperHuman, aged.FemaleUpperTeethTexturePath, true);
        Assert.Equal(TongueHuman, aged.FemaleTongueTexturePath, true);

        // The lowest-FormID male of the raider race with no template: its appearance takes the race's ICON paths.
        var (formId, npc) = index.Npcs
            .Where(pair => pair.Value.RaceFormId == AfricanAmericanRaiderRaceFormId && !pair.Value.IsFemale &&
                           pair.Value.TemplateFormId is not > 0)
            .OrderBy(pair => pair.Key)
            .First();
        var appearance = new NpcAppearanceFactory(index).Build(formId, npc, Path.GetFileName(master));
        output.WriteLine($"{game}: raider appearance from NPC_ {formId:X8} {npc.EditorId}");
        Assert.Equal(@"textures\" + MouthRaider, appearance.MouthTexturePath, true);
        Assert.Equal(@"textures\" + TeethLowerRaider, appearance.LowerTeethTexturePath, true);
        Assert.Equal(@"textures\" + TeethUpperRaider, appearance.UpperTeethTexturePath, true);
        Assert.Equal(@"textures\" + TongueRaider, appearance.TongueTexturePath, true);
    }

    private static async Task<NpcAppearanceIndex> LoadIndexAsync(string master, CancellationToken token)
    {
        var loaded = await RealAssetEsmCache.LoadAsync(master, token);
        var accessor = loaded.Accessor ?? throw new InvalidOperationException("Retail ESM memory mapping is missing.");
        var scan = Assert.IsType<EsmRecordScanResult>(loaded.RawResult.EsmRecords);
        return NpcAppearanceIndexBuilder.Build(
            new MmfMemoryAccessor(accessor),
            loaded.RawResult.FileSize,
            scan.MainRecords,
            scan.BigEndianRecords > 0,
            scan.Game,
            cancellationToken: token);
    }
}
