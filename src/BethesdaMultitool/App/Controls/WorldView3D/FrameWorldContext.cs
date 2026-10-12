using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.WorldData;

namespace BethesdaMultitool;

/// <summary>
///     The world one World-tab render body draws, resolved ONCE per body on the UI thread (R1 cut C1): the worldspace
///     picker's selection and the sky context it resolves to together with the selected interior. Before C1 every
///     frame-path helper (tonemap, weather transition, atmosphere, sky, water appearance) re-read
///     <c>WorldspaceComboBox.SelectedIndex</c> on its own, several times per frame. The live frame, the capture, the
///     top-down and the export tile now resolve this value where they first need the world
///     (<c>WorldView3DControl.ResolveFrameWorldContext</c>) and hand it to those helpers, so no helper reads XAML while
///     a body records.
/// </summary>
/// <param name="WorldspaceSelectionIndex">
///     The picker's raw selected index: -1 when nothing is selected, one past the last worldspace for the
///     unlinked-exterior entry.
/// </param>
/// <param name="SelectedExteriorWorldspace">The worldspace the picker selects, independent of interior mode.</param>
/// <param name="Sky">The sky context of the selected interior or exterior.</param>
internal readonly record struct FrameWorldContext(
    int WorldspaceSelectionIndex,
    WorldspaceRecord? SelectedExteriorWorldspace,
    ResolvedSkySceneContext Sky);
