using System.Text;
using BethesdaMultitool.Core.Modeling.Scene.Redguard;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.Scene.Redguard;

/// <summary>Default world selection and honest required-versus-optional companion names, without filesystem discovery.</summary>
public sealed class RedguardSceneCompanionPlanTests
{
    /// <summary>ISLAND's first registering index selects day assets, regardless of source line order.</summary>
    [Fact]
    public void FirstRegisteringIndexWinsAndNamesStaySourceDerived()
    {
        using var stream = new MemoryStream(Encoding.ASCII.GetBytes(
            "world_map[7]=maps/ISLAND.RGM\nworld_palette[7]=3dart/night.COL\n" +
            "world_map[1]=maps\\island.rgm\nworld_palette[1]=3dart\\island.COL\nworld_world[1]=maps/ISLAND.WLD\n"));
        var plan = RedguardSceneCompanionPlan.Read(stream, "ISLAND.RGM", CancellationToken.None);
        Assert.Equal(1, plan.WorldIndex);
        Assert.Equal("ISLAND.ROB", plan.ArchiveName);
        Assert.Equal(new[] { "island.COL", "art_pal.COL" }, plan.PaletteCandidates);
        Assert.Contains("world_palette[7]", Encoding.ASCII.GetString(plan.RegistryBytes.Span), StringComparison.Ordinal);
        Assert.Equal("ISLAND.WLD", plan.TerrainCandidate);
        Assert.False(plan.TerrainIsOptional);
        Assert.True(stream.CanRead);
    }

    /// <summary>An unregistered map exposes ordered fallback candidates without claiming they exist.</summary>
    [Fact]
    public void UnregisteredMapHasExplicitFallbackCandidates()
    {
        using var stream = new MemoryStream(Encoding.ASCII.GetBytes("[world]\n"));
        var plan = RedguardSceneCompanionPlan.Read(stream, "HIDEOUT.RGM", CancellationToken.None);
        Assert.Null(plan.WorldIndex);
        Assert.Equal(new[] { "HIDEOUT.COL", "art_pal.COL" }, plan.PaletteCandidates);
        Assert.Equal("HIDEOUT.WLD", plan.TerrainCandidate);
        Assert.True(plan.TerrainIsOptional);
    }

    /// <summary>Registered indoor maps do not invent terrain from their basename.</summary>
    [Fact]
    public void RegisteredIndoorMapDoesNotAskForSameStemTerrain()
    {
        using var stream = new MemoryStream(Encoding.ASCII.GetBytes("world_map[3]=maps/PALACE.RGM\n"));
        var plan = RedguardSceneCompanionPlan.Read(stream, "PALACE.RGM", CancellationToken.None);
        Assert.Equal(3, plan.WorldIndex);
        Assert.Null(plan.TerrainCandidate);
        Assert.Equal(new[] { "PALACE.COL", "art_pal.COL" }, plan.PaletteCandidates);
        Assert.False(plan.TerrainIsOptional);
    }

    /// <summary>Malformed basenames and canceled reads cannot escape the caller's companion scope.</summary>
    [Fact]
    public void RefusesInvalidNamesAndCancellation()
    {
        using var stream = new MemoryStream(Encoding.ASCII.GetBytes("[world]\n"));
        Assert.Throws<InvalidDataException>(() => RedguardSceneCompanionPlan.Read(stream, "../..", CancellationToken.None));
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        Assert.Throws<OperationCanceledException>(() => RedguardSceneCompanionPlan.Read(stream, "MAP.RGM", cancellation.Token));
        Assert.Equal(0, stream.Position);
        Assert.True(stream.CanRead);
    }
}
