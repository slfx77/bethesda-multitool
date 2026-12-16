using BethesdaMultitool.Core.Worlds.VanBuren;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Worlds;
using Slfx77.Multitool.WinUI.Direct3D12.Scenes;

namespace BethesdaMultitool;

/// <summary>
///     The draw route of a classic world's 3D scene, shared by Explore &gt; Maps and <c>render classic-world</c>: a Van
///     Buren level's own (<see cref="VanBurenLevelDrawRoute" />, for a document with
///     <see cref="VanBurenLevelShading" /> materials), else Shared's palette light route, which leaves a document
///     without such programs to the stock path.
/// </summary>
internal static class ClassicWorldDrawRoutes
{
    /// <summary>The factory of a presenter that shows one scene after another.</summary>
    /// <param name="resolve">Resolves a palette light environment, or returns null.</param>
    /// <returns>The factory.</returns>
    internal static Func<WorldSceneDocument, ModelDocument, INativeSceneDrawRoute> ForScenes(
        Func<string, ScenePaletteLightEnvironment?> resolve)
    {
        var palette = ScenePaletteLightRouteFactory.CreateForScenes(resolve);
        return (scene, document) => VanBurenLevelDrawRoute.For(document) ?? palette(scene, document);
    }

    /// <summary>The factory of a capture of one document.</summary>
    /// <param name="document">The composed document.</param>
    /// <param name="resolve">Resolves a palette light environment, or returns null.</param>
    /// <param name="lens">The scene's lens control, or null.</param>
    /// <returns>The factory.</returns>
    internal static Func<INativeSceneDrawRoute> ForDocument(ModelDocument document,
        Func<string, ScenePaletteLightEnvironment?> resolve, IScenePaletteLightLensControl? lens)
    {
        var palette = ScenePaletteLightRouteFactory.ForDocument(document, resolve, lens);
        return () => VanBurenLevelDrawRoute.For(document) ?? palette();
    }
}
