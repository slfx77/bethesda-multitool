using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Worlds;

/// <summary>
///     A classic world document source whose scene documents carry Shared palette light programs: it publishes each
///     program's environment through the delegate it is given, before the document naming it is returned
///     (<see cref="ClassicWorldAdapter.Open" /> attaches a <see cref="ClassicPaletteLightRegistry" />).
/// </summary>
/// <remarks>
///     A source that is never attached draws as it did before palette light programs (BMT's own unlit bakes), so a reader
///     used outside a world view, or a test that opens a source directly, never names an environment nothing resolves.
/// </remarks>
internal interface IClassicPaletteLightSource
{
    /// <summary>Attaches the publisher; called once, right after the source opens and before it loads anything.</summary>
    /// <param name="publish">Registers one environment; thread-safe.</param>
    void AttachPaletteLights(Action<ScenePaletteLightEnvironment> publish);
}
