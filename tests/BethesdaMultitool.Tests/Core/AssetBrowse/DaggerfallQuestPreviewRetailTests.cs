using System.Diagnostics;
using System.Text.Json;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Vfs;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>Opt-in selected-fixture receipts only; no all-quest parsing, native media or GUI acceptance.</summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class DaggerfallQuestPreviewRetailTests
{
    private static readonly string[] UnexecutedGates =
        ["native playback", "GUI", "Q5 navigation", "all-quest incoming references", "probable sibling search"];

    [Theory]
    [InlineData("S0000002.QRC")]
    [InlineData("S0000977.QRC")]
    [InlineData("P0B1XL08.QBN")]
    [InlineData("P0B10L08.QRC")]
    public async Task Steam_SelectedQuest_RecordsAdmissionAndActualProvenance(string selected)
    {
        var arena2 = RequireArena2(cd: false);
        var result = await PrepareSelected(arena2, selected, DaggerfallQbnBuild.Release107);
        Assert.Equal(DaggerfallQuestPreparationStatus.Prepared, result.Status);
        Assert.NotNull(result.Admission);
        Assert.NotNull(result.Document);
        Assert.Equal(selected[..^4], result.Quest!.Name);
        Assert.Equal(DaggerfallQuestAvailability.NotPrepared, result.StartedBy);
        Assert.Equal(DaggerfallQuestAvailability.NotPrepared, result.ProbablePairing);
    }

    [Fact]
    public async Task Steam_TextOnlyOwnName_RequiresFreshObservedAbsenceAndDoesNotAdoptProbableSibling()
    {
        var result = await PrepareSelected(RequireArena2(cd: false), "P0B10L08.QRC", DaggerfallQbnBuild.Release107);
        Assert.Equal(DaggerfallQuestPreparationStatus.Prepared, result.Status);
        Assert.Equal(DaggerfallQuestAvailability.Readable, result.Text!.Availability);
        Assert.Equal(DaggerfallQuestAvailability.AbsentObserved, result.Program!.Availability);
        Assert.Equal("P0B10L08", result.Quest!.Name);
        Assert.Null(result.Quest.Program);
        Assert.Equal(0, result.Admission!.QbnBytes);
        Assert.Equal(DaggerfallQuestAvailability.NotPrepared, result.ProbablePairing);
    }

    [Fact]
    public async Task Cd_SelectedQuest_ReportsExactMountedRouteAvailability()
    {
        var result = await PrepareSelected(RequireArena2(cd: true), "S0000002.QRC", DaggerfallQbnBuild.Release10);
        // CD metadata routes may be unavailable (for example, PACKED.DAT-only). That is recorded separately,
        // and cannot be counted as successful named metadata merely because the selected readable quest passes.
        Assert.Equal(DaggerfallQuestPreparationStatus.Prepared, result.Status);
        Assert.NotNull(result.Quest!.Program);
        Assert.Equal(DaggerfallQbnBuild.Release10, result.Quest.Program.Opcodes.Build);
        Assert.All(result.OptionalComponents, component => Assert.True(component.Availability is
            DaggerfallQuestAvailability.Readable or DaggerfallQuestAvailability.Unavailable));
    }

    private static string RequireArena2(bool cd)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = cd ? RealAssetPaths.Classics.DaggerfallCdArena2() : RealAssetPaths.Classics.Daggerfall();
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage(cd ? "Daggerfall CD ARENA2" : "Daggerfall Steam ARENA2"));
        return root;
    }

    private static async Task<DaggerfallQuestPreview> PrepareSelected(string arena2, string selected, DaggerfallQbnBuild build)
    {
        var install = Directory.GetParent(Path.TrimEndingDirectorySeparator(arena2))?.FullName
            ?? throw new InvalidOperationException("ARENA2 has no install parent.");
        // Use the existing game's mount recipe, private archive owners, and actual Bethesda source adapter.
        await using var fixture = await PreviewFixture.CreateAsync(
            GameFileSystem.OpenGameRoot(GameProfiles.For(BethesdaGame.Daggerfall), install), build);
        var before = GC.GetTotalAllocatedBytes(precise: true);
        var start = Stopwatch.GetTimestamp();
        var result = await fixture.Previews.PrepareAsync(fixture.Node(selected), TestContext.Current.CancellationToken);
        var elapsed = Stopwatch.GetElapsedTime(start);
        var allocated = GC.GetTotalAllocatedBytes(precise: true) - before;
        TestContext.Current.TestOutputHelper?.WriteLine(JsonSerializer.Serialize(new
        {
            selected,
            build = build.ToString(),
            result.SourceId,
            result.SourceGeneration,
            status = result.Status.ToString(),
            result.Reason,
            result.Program,
            result.Text,
            result.Admission,
            optionalComponents = result.OptionalComponents,
            preparationMilliseconds = elapsed.TotalMilliseconds,
            processWideAllocatedBytesDuringPreparation = allocated,
            allocationScope = "Diagnostic process-wide delta; no forced collection or total heap acceptance claim.",
            gatesNotExecuted = UnexecutedGates
        }));
        return result;
    }
}
