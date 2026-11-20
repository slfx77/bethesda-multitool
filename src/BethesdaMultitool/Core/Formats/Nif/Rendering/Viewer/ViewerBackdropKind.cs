namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;

/// <summary>What the person set behind the live model previews (Settings, Viewer background).</summary>
internal enum ViewerBackdropKind
{
    /// <summary>The app's navy, #1A1A2E: today's look, and what nothing set or any bad value gives.</summary>
    Navy,

    /// <summary>One color of the person's choice.</summary>
    Color,

    /// <summary>A picture of the person's choice, copied into the app's own folder.</summary>
    Image
}
