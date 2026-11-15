// SPDX-License-Identifier: 0BSD
using System.Collections;
using System.Numerics;
using System.Runtime.CompilerServices;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Esm.Models.World;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Lighting;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Scene;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.WorldData;
using Xunit;

namespace BethesdaMultitool.Tests.Core.WorldData;

/// <summary>Emitter lookup stays independent of placement baking while retaining cache ownership and game semantics.</summary>
public sealed class WorldPlacedLightCacheTests
{
    private const uint LightId = 0x500;

    /// <summary>Pins source order, meshless admission, disabled metadata and the existing family-specific radius.</summary>
    /// <param name="game">The selected source game.</param>
    /// <param name="radius">The independently expected radius after the source game's placement rule.</param>
    [Theory]
    [InlineData(BethesdaGame.FalloutNewVegas, 80f)]
    [InlineData(BethesdaGame.Fallout76, 200f)]
    public void LookupPreservesEmitterSemanticsWithoutBakingGeometry(BethesdaGame game, float radius)
    {
        var cell = new CellRecord
        {
            PlacedObjects =
            [
                Placement(1),
                Placement(2, "fixture.nif"),
                Placement(3) with { IsInitiallyDisabled = true },
                Placement(4) with { BaseFormId = LightId + 1 },
                Placement(5) with { RecordType = "ACHR" },
                Placement(6) with { X = float.NaN },
                Placement(7) with { BaseFormId = LightId + 2 }
            ]
        };
        var cache = Cache(game);
        cache.XespDisabledRefs = new HashSet<uint> { 2 };
        cache.LightIndex = new Dictionary<uint, LightRecord>
        {
            [LightId] = Light(),
            [LightId + 1] = Light() with { FormId = LightId + 1, Flags = PlacedLight.OffByDefaultFlag }
        };

        var lights = cache.GetPlacedLights(cell);

        Assert.Collection(lights,
            light => { Assert.Equal(1u, light.FormId); Assert.False(light.IsInitiallyDisabled); },
            light => { Assert.Equal(2u, light.FormId); Assert.True(light.IsInitiallyDisabled); },
            light => { Assert.Equal(3u, light.FormId); Assert.True(light.IsInitiallyDisabled); },
            light => { Assert.Equal(4u, light.FormId); Assert.True(light.IsInitiallyDisabled); });
        Assert.All(lights, light =>
        {
            Assert.Equal(new Vector3(10, 20, 30), light.Position);
            Assert.Equal(radius, light.Radius);
            Assert.Equal(new Vector3(1, 0, 0), light.Color);
            Assert.Equal(0.5f, light.Intensity);
        });
        Assert.Same(lights, cache.GetPlacedLights(cell));
        Assert.Equal(1, cache.GetStats().EntryCount);
        Assert.Equal(4L * Unsafe.SizeOf<PlacedLight>(), cache.GetStats().EstimatedBytes);
    }

    /// <summary>An emitter request does not consult combined geometry even when ordinary baking would fail there.</summary>
    [Fact]
    public void LookupDoesNotEnterTheUnrelatedPlacementBake()
    {
        var cell = CombinedCell();
        var cache = Cache(BethesdaGame.Fallout4);
        cache.SetCombinedArt(new UnavailableArtSource());

        Assert.Single(cache.GetPlacedLights(cell));
        Assert.Equal(1, cache.GetStats().EntryCount);
        Assert.Throws<InvalidOperationException>(() => cache.GetPlacementList(cell));
        Assert.Equal(1, cache.GetStats().EntryCount);
    }

    /// <summary>Either request order installs the light and geometry products exactly once.</summary>
    /// <param name="lightsFirst">Whether emitter lookup precedes the mesh request.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PlacementBakeReusesTheEmitterCache(bool lightsFirst)
    {
        var cell = new CellRecord { PlacedObjects = [Placement(1), Placement(2, "fixture.nif")] };
        var cache = Cache(BethesdaGame.Fallout76);
        var firstLights = lightsFirst ? cache.GetPlacedLights(cell) : null;
        var placements = cache.GetPlacementList(cell);
        var lights = cache.GetPlacedLights(cell);

        Assert.Equal(2u, Assert.Single(placements).FormId);
        Assert.Equal(2, lights.Count);
        if (firstLights is not null)
        {
            Assert.Same(firstLights, lights);
        }

        Assert.Same(placements, cache.GetPlacementList(cell));
        Assert.Same(lights, cache.GetPlacedLights(cell));
        Assert.Equal(2, cache.GetStats().EntryCount);
        Assert.Equal(Unsafe.SizeOf<RenderableReference>() + 2L * Unsafe.SizeOf<PlacedLight>(),
            cache.GetStats().EstimatedBytes);
    }

    /// <summary>Art replacement invalidates an independently requested light entry, including its exact charge.</summary>
    [Fact]
    public void ArtReplacementInvalidatesLightsWithoutRequiringAMeshEntry()
    {
        var cell = CombinedCell();
        var cache = Cache(BethesdaGame.Fallout4);
        var first = cache.GetPlacedLights(cell);
        cache.SetCombinedArt(new UnavailableArtSource());

        Assert.Equal(0, cache.GetStats().EntryCount);
        Assert.Equal(0, cache.GetStats().EstimatedBytes);
        var current = cache.GetPlacedLights(cell);
        Assert.NotSame(first, current);
        Assert.Equal<PlacedLight>(first, current);
        Assert.Equal(1, cache.GetStats().EntryCount);
        Assert.Equal(Unsafe.SizeOf<PlacedLight>(), cache.GetStats().EstimatedBytes);
    }

    /// <summary>Publication races count one product; invalidation forces an unfinished old-generation lookup to retry.</summary>
    /// <param name="invalidate">Whether an art-generation change replaces an ordinary competing lookup.</param>
    /// <returns>The asynchronous race assertion.</returns>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ConcurrentLookupHonorsPublicationAndInvalidation(bool invalidate)
    {
        var token = TestContext.Current.CancellationToken;
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var release = new ManualResetEventSlim();
        var index = new BlockingLightIndex(Light(), entered, release, token);
        var cache = Cache(invalidate ? BethesdaGame.Fallout4 : BethesdaGame.Fallout76);
        cache.LightIndex = index;
        var cell = CombinedCell();
        var pending = Task.Run(() => cache.GetPlacedLights(cell), token);
        try
        {
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(10), token);
            IReadOnlyList<PlacedLight>? winner = null;
            if (invalidate)
            {
                cache.SetCombinedArt(new UnavailableArtSource());
            }
            else
            {
                winner = cache.GetPlacedLights(cell);
            }

            release.Set();
            var current = await pending.WaitAsync(TimeSpan.FromSeconds(10), token);
            Assert.Same(winner ?? current, cache.GetPlacedLights(cell));
            Assert.Equal(2, index.Lookups);
            Assert.Equal(1, cache.GetStats().EntryCount);
            Assert.Equal(Unsafe.SizeOf<PlacedLight>(), cache.GetStats().EstimatedBytes);
        }
        finally
        {
            release.Set();
            await pending.WaitAsync(TimeSpan.FromSeconds(10), token);
        }
    }

    /// <summary>Equal form IDs in distinct selected cell snapshots never share a cached emitter list.</summary>
    [Fact]
    public void CellAndWorldSnapshotIdentityRemainIndependent()
    {
        var cell = new CellRecord { FormId = 0x100, PlacedObjects = [Placement(1)] };
        var replacement = cell with { PlacedObjects = [Placement(1) with { X = 123 }] };
        var cache = Cache(BethesdaGame.Fallout76);
        var first = cache.GetPlacedLights(cell);
        var second = cache.GetPlacedLights(replacement);

        Assert.Equal(10f, Assert.Single(first).Position.X);
        Assert.Equal(123f, Assert.Single(second).Position.X);
        Assert.NotSame(first, second);
        var newWorld = Cache(BethesdaGame.FalloutNewVegas);
        Assert.Equal(80f, Assert.Single(newWorld.GetPlacedLights(cell)).Radius);
        Assert.Equal(200f, Assert.Single(cache.GetPlacedLights(cell)).Radius);
        Assert.Equal(2, cache.GetStats().EntryCount);
    }

    /// <summary>Unsupported grass never decodes LAND; the supported FNV path retains its 64 authored candidates.</summary>
    /// <param name="game">The selected source family.</param>
    /// <param name="expectedGrass">The expected number of generated grass references.</param>
    [Theory]
    [InlineData(BethesdaGame.FalloutNewVegas, 64)]
    [InlineData(BethesdaGame.Fallout76, 0)]
    public void GrassFamilyGatePrecedesTerrainDecode(BethesdaGame game, int expectedGrass)
    {
        var cell = new CellRecord
        {
            GridX = 0,
            GridY = 0,
            CellWorldSize = 4096,
            Heightmap = new() { HeightDeltas = new sbyte[1089] },
            LandVisualData = new()
            {
                TextureLayers = Enumerable.Range(0, 4).Select(q => new LandTextureLayer
                {
                    Kind = LandTextureLayerKind.Base,
                    TextureFormId = 0x700,
                    Quadrant = (byte)q
                }).ToList()
            }
        };
        var cache = Cache(game);
        cache.LandTextureIndex = new Dictionary<uint, LandscapeTextureRecord>
        {
            [0x700] = new() { FormId = 0x700, GrassFormIds = [0x701] }
        };
        cache.GrassIndex = new Dictionary<uint, GrassRecord>
        {
            [0x701] = new()
            {
                FormId = 0x701,
                ModelPath = "grass.nif",
                ModelBound = 32,
                Data = new GrassData { Density = 100, MaxSlope = 90, PositionRange = 512 }
            }
        };

        Assert.Empty(cache.GetPlacedLights(cell));
        Assert.Equal(1, cache.GetStats().EntryCount);
        var placements = cache.GetPlacementList(cell);
        Assert.Equal(expectedGrass, placements.Length);
        Assert.All(placements, placement =>
        {
            Assert.True(placement.IsGrass);
            Assert.Equal(0x701u, placement.FormId);
            Assert.Equal(0f, placement.WorldMatrix.Translation.Z);
        });
        Assert.Equal(expectedGrass == 0 ? 2 : 3, cache.GetStats().EntryCount);
        Assert.True(cache.GetTerrain(cell).HasTerrain);
        Assert.Equal(3, cache.GetStats().EntryCount);
    }

    /// <summary>Creates a source cache with one immutable light definition.</summary>
    /// <param name="game">The game whose existing emitter rules apply.</param>
    /// <returns>A fresh cache without baked products.</returns>
    private static WorldRenderCache Cache(BethesdaGame game) => new()
    {
        Game = game,
        LightIndex = new Dictionary<uint, LightRecord> { [LightId] = Light() }
    };

    /// <summary>Creates a literal red light used to discriminate radius and intensity propagation.</summary>
    /// <returns>The immutable source light definition.</returns>
    private static LightRecord Light() => new() { FormId = LightId, Radius = 100, Color = 0xff, Fade = 0.5f };

    /// <summary>Creates a light placement whose scale and extra radius distinguish supported game rules.</summary>
    /// <param name="id">The reference identity.</param>
    /// <param name="model">An optional mesh, independent of emitter admission.</param>
    /// <returns>The immutable placement.</returns>
    private static PlacedReference Placement(uint id, string? model = null) => new()
    {
        FormId = id,
        BaseFormId = LightId,
        ModelPath = model,
        X = 10,
        Y = 20,
        Z = 30,
        Scale = 2,
        Radius = -20
    };

    /// <summary>Creates a cell that participates in the existing combined-art invalidation generation.</summary>
    /// <returns>A fresh cell with one modeled light and one combined-art key.</returns>
    private static CellRecord CombinedCell() => new()
    {
        FormId = 0x100,
        CombinedMeshKeys = [0x8000ABCD],
        CombinedReferenceFormIds = [1],
        CombinedReferenceMeshKeys = [0x8000ABCD],
        CombinedObjectDefiningPlugin = "Fallout4.esm",
        PlacedObjects = [Placement(1, "fixture.nif")]
    };

    /// <summary>Fails if an emitter-only lookup accidentally enters combined mesh preparation.</summary>
    private sealed class UnavailableArtSource : ICombinedArtSource
    {
        /// <summary>Rejects the unrelated geometry capability query.</summary>
        public bool HasGeometryFiles => throw new InvalidOperationException("Geometry was consulted.");

        /// <summary>Rejects an unrelated mesh lookup.</summary>
        /// <param name="modelPath">The requested mesh.</param>
        /// <returns>Never returns.</returns>
        public bool HasModel(string modelPath) => throw new InvalidOperationException("Geometry was consulted.");

        /// <summary>Rejects an unrelated archive lookup.</summary>
        /// <param name="modelPath">The requested mesh.</param>
        /// <returns>Never returns.</returns>
        public bool IsInUnmountedSource(string modelPath) => throw new InvalidOperationException("Geometry was consulted.");
    }

    /// <summary>A borrowed synchronization gate pauses only the first light lookup to make cache races deterministic.</summary>
    /// <param name="light">The immutable source light.</param>
    /// <param name="entered">Notification that the first lookup has started.</param>
    /// <param name="release">Borrowed gate released and disposed by the test.</param>
    /// <param name="token">The test cancellation token.</param>
    private sealed class BlockingLightIndex(LightRecord light, TaskCompletionSource entered,
        ManualResetEventSlim release, CancellationToken token) : IReadOnlyDictionary<uint, LightRecord>
    {
        private readonly Dictionary<uint, LightRecord> _values = new() { [light.FormId] = light };
        private int _lookups;

        /// <summary>The number of lookups started across both competing callers.</summary>
        internal int Lookups => Volatile.Read(ref _lookups);
        /// <inheritdoc />
        public int Count => _values.Count;
        /// <inheritdoc />
        public IEnumerable<uint> Keys => _values.Keys;
        /// <inheritdoc />
        public IEnumerable<LightRecord> Values => _values.Values;
        /// <inheritdoc />
        public LightRecord this[uint key] => _values[key];
        /// <inheritdoc />
        public bool ContainsKey(uint key) => _values.ContainsKey(key);
        /// <inheritdoc />
        public IEnumerator<KeyValuePair<uint, LightRecord>> GetEnumerator() => _values.GetEnumerator();
        /// <inheritdoc />
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

        /// <inheritdoc />
        public bool TryGetValue(uint key, out LightRecord value)
        {
            if (Interlocked.Increment(ref _lookups) == 1)
            {
                entered.TrySetResult();
                release.Wait(token);
            }

            return _values.TryGetValue(key, out value!);
        }
    }
}
