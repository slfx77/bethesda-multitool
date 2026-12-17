using System.Numerics;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Walk;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering;

/// <summary>The search for the surface that a decal without a box lies on.</summary>
public sealed class PlacedDecalSearchTests
{
    [Fact]
    public void TheNearestGroundWins()
    {
        var search = new PlacedDecalSearch12(Vector3.Zero, -Vector3.UnitZ, 1000f);
        search.AddGround(120f);
        search.AddGround(80f);
        search.AddGround(90f);

        Assert.True(search.Advance(static (_, _) => throw new InvalidOperationException("No object is ahead.")));
        Assert.Equal(new Vector3(0f, 0f, -80f), search.Found);
    }

    [Fact]
    public void NothingWithinReachLeavesTheDecalOut()
    {
        var search = new PlacedDecalSearch12(Vector3.Zero, -Vector3.UnitZ, 1000f);
        search.AddGround(1001f);

        Assert.True(search.Advance(static (_, _) => CollisionMeshResolution.TerminalUnavailable));
        Assert.Null(search.Found);
    }

    [Fact]
    public void OnlyObjectsThatTheLineCanMeetAreRead()
    {
        var asked = new List<string>();
        var search = new PlacedDecalSearch12(Vector3.Zero, Vector3.UnitY, 1000f);
        search.AddObstacles(
        [
            Obstacle("far.nif", new Vector3(0f, 400f, 0f), 50f),
            Obstacle("near.nif", new Vector3(10f, 100f, 0f), 50f),
            Obstacle("aside.nif", new Vector3(200f, 100f, 0f), 50f),
            Obstacle("behind.nif", new Vector3(0f, -100f, 0f), 50f),
            Obstacle("out of reach.nif", new Vector3(0f, 1100f, 0f), 50f)
        ]);

        Assert.True(search.Advance((path, _) =>
        {
            asked.Add(path);
            return CollisionMeshResolution.TerminalUnavailable;
        }));
        Assert.Equal(["near.nif", "far.nif"], asked);
    }

    [Fact]
    public void ASearchWaitsForAModelAndGoesOnThere()
    {
        var asked = new List<string>();
        var read = false;
        var search = new PlacedDecalSearch12(Vector3.Zero, Vector3.UnitY, 1000f);
        search.AddObstacles(
        [
            Obstacle("first.nif", new Vector3(0f, 100f, 0f), 50f),
            Obstacle("second.nif", new Vector3(0f, 300f, 0f), 50f)
        ]);

        Assert.False(search.Advance(Resolve));
        Assert.Equal(["first.nif"], asked);
        read = true;
        Assert.True(search.Advance(Resolve));
        Assert.Equal(["first.nif", "first.nif", "second.nif"], asked);
        return;

        CollisionMeshResolution Resolve(string path, PlacedObjectCategory category)
        {
            asked.Add(path);
            return read ? CollisionMeshResolution.TerminalUnavailable : CollisionMeshResolution.Unresolved;
        }
    }

    private static PlacedDecalObstacle12 Obstacle(string path, Vector3 center, float radius)
    {
        return new PlacedDecalObstacle12(path, PlacedObjectCategory.Unknown, Matrix4x4.Identity, center, radius);
    }
}
