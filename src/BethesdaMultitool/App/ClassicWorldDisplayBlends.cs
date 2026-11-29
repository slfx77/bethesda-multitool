using BethesdaMultitool.Core.Worlds.Shadowkey;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.WinUI.Direct3D12.Scenes;

namespace BethesdaMultitool;

/// <summary>
///     The display-blend factory a classic world scene draws with, shared by Explore &gt; Maps' presenter
///     (ClassicWorldMapPane) and <c>render classic-world</c> (<see cref="ClassicWorldNativeCapture" />), so the capture
///     declares what the live view declares: a Shadowkey zone's reached stock Blend effect materials
///     (<see cref="ShadowkeyDisplayBlends.Select" />). Every other document gets no declaration.
/// </summary>
internal static class ClassicWorldDisplayBlends
{
    /// <summary>The declaration for the composed document's default scene, or null when it declares no material.</summary>
    /// <param name="composed">The exact composed document the view prepares.</param>
    /// <returns>The declaration, bound to that document and scene, or null.</returns>
    /// <exception cref="ArgumentNullException">The document is null.</exception>
    /// <exception cref="InvalidDataException">The document's indices are outside their domains (the scene fails).</exception>
    internal static NativeSceneDisplayBlends? Create(ModelDocument composed)
    {
        ArgumentNullException.ThrowIfNull(composed);
        var selection = ShadowkeyDisplayBlends.Select(composed, composed.DefaultSceneIndex);
        return selection.Materials.Count == 0
            ? null
            : new NativeSceneDisplayBlends(composed, composed.DefaultSceneIndex, selection.Materials);
    }
}
