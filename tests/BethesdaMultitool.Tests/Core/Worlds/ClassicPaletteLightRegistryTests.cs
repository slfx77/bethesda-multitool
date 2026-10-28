using System.Numerics;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Worlds;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Worlds;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds;

/// <summary>
///     The pane-wide palette light registry (palette light Stage A, P0): resolution by id, one content per id, generation
///     lifetimes, and the attachment a classic world source makes when its adapter opens.
/// </summary>
public sealed class ClassicPaletteLightRegistryTests
{
    /// <summary>
    ///     An id resolves once registered; the same content registered again (another read, another generation) is
    ///     accepted; other content under the same id is refused. ⛔ Near miss: an unregistered id resolves to nothing.
    /// </summary>
    [Fact]
    public void AnIdNamesOneContent()
    {
        var registry = new ClassicPaletteLightRegistry();
        var first = Environment("terrain", "1");

        Assert.Null(registry.Resolve("terrain"));
        registry.Register(1, first);
        registry.Register(1, Environment("terrain", "1"));
        registry.Register(2, Environment("terrain", "1"));

        Assert.Same(first, registry.Resolve("terrain"));
        Assert.Equal(1, registry.Count);
        Assert.Throws<InvalidOperationException>(() => registry.Register(3, Environment("terrain", "2")));
        Assert.Same(first, registry.Resolve("terrain"));
        Assert.Null(registry.Resolve("other"));
    }

    /// <summary>
    ///     A retired generation releases only what no living generation registered, so a source shown again in the same
    ///     pane keeps resolving while the earlier one is retired. ⛔ Near miss: retiring the first generation would drop an
    ///     environment the second one still draws.
    /// </summary>
    [Fact]
    public void RetiringAGenerationKeepsWhatAnotherGenerationRegistered()
    {
        var registry = new ClassicPaletteLightRegistry();
        registry.Register(1, Environment("shared", "1"));
        registry.Register(2, Environment("shared", "1"));
        registry.Register(1, Environment("only-first", "1"));

        registry.Retire(1);

        Assert.NotNull(registry.Resolve("shared"));
        Assert.Null(registry.Resolve("only-first"));
        Assert.Equal(new[] { "shared" }, registry.Registered(2).Select(static environment => environment.Id));
        Assert.Empty(registry.Registered(1));
        registry.Retire(2);
        Assert.Equal(0, registry.Count);
    }

    /// <summary>
    ///     A classic world source attaches its adapter's palette light source to the registry it was given, under its own
    ///     generation, when the adapter opens; disposing the source retires the generation. ⛔ Near miss: a source whose
    ///     adapter is no palette light source is never attached, and a source given no registry gets its own.
    /// </summary>
    [Fact]
    public async Task ASourceAttachesItsAdapterUnderItsGeneration_AndRetiresIt()
    {
        var token = TestContext.Current.CancellationToken;
        var registry = new ClassicPaletteLightRegistry();
        var lit = new LitSource();
        var adapter = new ClassicWorldAdapter(BethesdaGame.Arena, (_, _) => lit, static _ => null);
        var source = new ClassicWorldSource(GameProfiles.For(BethesdaGame.Arena), adapter, "root", 7, registry);

        Assert.Null(lit.Publish);
        await source.LoadCatalogAsync(token);
        Assert.NotNull(lit.Publish);
        lit.Publish(Environment("lit", "1"));
        Assert.NotNull(registry.Resolve("lit"));
        Assert.Single(registry.Registered(7));
        await source.DisposeAsync();
        Assert.Null(registry.Resolve("lit"));

        var plainAdapter = new ClassicWorldAdapter(BethesdaGame.Arena, (_, _) => new PlainSource(), static _ => null);
        await using var own = new ClassicWorldSource(GameProfiles.For(BethesdaGame.Arena), plainAdapter, "root", 8);
        await own.LoadCatalogAsync(token);
        Assert.NotSame(registry, own.PaletteLights);
        Assert.Equal(0, own.PaletteLights.Count);
    }

    /// <summary>A minimal environment whose digest follows its revision.</summary>
    private static ScenePaletteLightEnvironment Environment(string id, string revision)
    {
        return new ScenePaletteLightEnvironment(id, Matrix4x4.Identity, [new ScenePaletteLightState("default")],
            revision: revision);
    }

    /// <summary>A document source that draws palette light programs and records its publisher.</summary>
    private sealed class LitSource : PlainSource, IClassicPaletteLightSource
    {
        public Action<ScenePaletteLightEnvironment>? Publish { get; private set; }

        public void AttachPaletteLights(Action<ScenePaletteLightEnvironment> publish)
        {
            Publish = publish;
        }
    }

    /// <summary>A document source with an empty catalog.</summary>
    private class PlainSource : IClassicWorldDocumentSource
    {
        public long CurrentGeneration => 1;

        public ValueTask<WorldCatalog> LoadCatalogAsync(CancellationToken cancellationToken = default)
        {
            return ValueTask.FromResult(new WorldCatalog(1, [], []));
        }

        public ValueTask<WorldMapPresentation?> LoadMapAsync(WorldEntry entry,
            CancellationToken cancellationToken = default)
        {
            return ValueTask.FromResult<WorldMapPresentation?>(null);
        }

        public ValueTask<WorldScenePresentation?> LoadSceneAsync(WorldEntry entry,
            CancellationToken cancellationToken = default)
        {
            return ValueTask.FromResult<WorldScenePresentation?>(null);
        }

        public ValueTask DisposeAsync()
        {
            return ValueTask.CompletedTask;
        }
    }
}
