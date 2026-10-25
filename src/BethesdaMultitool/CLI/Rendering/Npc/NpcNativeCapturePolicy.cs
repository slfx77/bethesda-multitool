using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.CLI.Rendering.Npc;

/// <summary>Admits the existing native actor presentation without silently ignoring sprite-only options.</summary>
internal static class NpcNativeCapturePolicy
{
    /// <summary>Limits native CLI admission to the game families qualified by original actor captures.</summary>
    internal static bool ShouldUseNativeCapture(BethesdaGame game, bool forceGpu)
    {
        return forceGpu && game is BethesdaGame.Skyrim or BethesdaGame.Oblivion or BethesdaGame.FalloutNewVegas;
    }

    /// <summary>Requires original-source qualification for every selected record kind before rendering a batch.</summary>
    internal static void ValidateSelection(BethesdaGame game, bool hasNpcs, bool hasCreatures)
    {
        if ((hasNpcs && game is not (BethesdaGame.Skyrim or BethesdaGame.FalloutNewVegas)) ||
            (hasCreatures && game is not (BethesdaGame.Oblivion or BethesdaGame.FalloutNewVegas)))
        {
            throw new NotSupportedException(
                "Native actor capture currently admits Skyrim NPCs, Fallout: New Vegas NPCs and creatures, and Oblivion creatures.");
        }
    }

    /// <summary>Refuses humanoid-only composition switches instead of ignoring them for a selected creature.</summary>
    internal static void ValidateCreatureOptions(NpcRenderSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        if (settings.HeadOnly || settings.NoEgm || settings.NoEgt)
        {
            throw new NotSupportedException(
                "Native creature capture requires the complete creature; head-only and humanoid morph switches are not supported.");
        }
    }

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
        if (settings.Portrait && settings.HeadOnly)
        {
            throw new NotSupportedException("Native portraits require complete actor composition; --head-only cannot be combined with --portrait.");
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
