namespace BethesdaMultitool.CLI.Rendering.Npc;

/// <summary>Admits the existing native actor presentation without silently ignoring sprite-only options.</summary>
internal static class NpcNativeCapturePolicy
{
    /// <summary>Validates options before opening native resources or composing an actor.</summary>
    /// <param name="settings">The existing render-npc command request.</param>
    /// <exception cref="ArgumentNullException">The request is missing.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The image dimension is outside 1 through 4096 pixels.</exception>
    /// <exception cref="NotSupportedException">The request requires an unimplemented native presentation.</exception>
    internal static void Validate(NpcRenderSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        if (settings.SpriteSize is < 1 or > 4096)
        {
            throw new ArgumentOutOfRangeException(nameof(settings), "Native actor capture size must be between 1 and 4096 pixels.");
        }
        if (!settings.ForceGpu || settings.ForceCpu)
        {
            throw new NotSupportedException("Native actor capture requires --gpu without --cpu.");
        }
        if (settings.DmpPath is not null || settings.DmpEquip || settings.CompareRaceTextureFgts || settings.ExportEgt ||
            settings.NoBilinear || settings.NoBump || settings.NoTex || settings.BumpStrength.HasValue ||
            settings.Skeleton || settings.Wireframe || settings.Camera.IsMultiView || settings.Camera.ElevationOverridden)
        {
            throw new NotSupportedException(
                "Native actor capture uses the live viewer's default camera, authored materials, and lighting. " +
                "Dump appearance, EGT diagnostics, sprite shading overrides, overlays, and alternate sprite cameras are not supported.");
        }
    }
}
