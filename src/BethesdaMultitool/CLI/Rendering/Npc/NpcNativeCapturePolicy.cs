using BethesdaMultitool.CLI.Shared;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.CLI.Rendering.Npc;

/// <summary>Admits the existing native actor presentation without silently ignoring sprite-only options.</summary>
internal static class NpcNativeCapturePolicy
{
    /// <summary>Requires explicit paired HKX source selection without reinterpreting the existing KF option.</summary>
    /// <param name="settings">The existing render command request before source or native allocation.</param>
    /// <exception cref="ArgumentException">The explicit source pair or sample time is incomplete or invalid.</exception>
    /// <exception cref="NotSupportedException">The request would silently substitute another composition/rendering route.</exception>
    internal static void ValidateHavokOptions(NpcRenderSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ValidateAnimationStepsOptions(settings);
        ValidateIdleTimeOptions(settings);
        if (settings.HavokAnimation is null && settings.HavokSkeleton is null && settings.AnimationTime is null)
        {
            return;
        }
        if (string.IsNullOrWhiteSpace(settings.HavokAnimation) || string.IsNullOrWhiteSpace(settings.HavokSkeleton))
        {
            throw new ArgumentException(CliText.Get("Cli_HavokPairRequired"));
        }
        if (settings.AnimationTime is { } time && (!float.IsFinite(time) || time < 0))
        {
            throw new ArgumentException(CliText.Get("Cli_HavokTimeInvalid"));
        }
        if (!settings.ForceGpu || settings.ForceCpu || settings.HeadOnly || settings.BindPose || settings.AnimOverride is not null)
        {
            throw new NotSupportedException(CliText.Get("Cli_HavokOptionsUnsupported"));
        }
    }

    /// <summary>Requires an explicit update history without silently substituting a fixed-time or sprite pose.</summary>
    /// <param name="settings">The render request before opening any source or native resource.</param>
    /// <exception cref="ArgumentException">The update history is empty, invalid or combined with explicit HKX sampling.</exception>
    /// <exception cref="NotSupportedException">The request cannot render the complete authored neutral pose.</exception>
    internal static void ValidateAnimationStepsOptions(NpcRenderSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        if (settings.AnimationSteps is not { } steps)
        {
            if (settings.AnimationFrames)
            {
                throw new ArgumentException(CliText.Get("Cli_AnimationFramesStepsRequired"));
            }
            return;
        }
        if (steps.Length == 0 || steps.Any(static delta => !float.IsFinite(delta) || delta < 0))
        {
            throw new ArgumentException(CliText.Get("Cli_AnimationStepsInvalid"));
        }
        if (settings.HavokAnimation is not null || settings.HavokSkeleton is not null || settings.AnimationTime is not null)
        {
            throw new ArgumentException(CliText.Get("Cli_AnimationStepsConflictingSample"));
        }
        if (!settings.ForceGpu || settings.ForceCpu || settings.HeadOnly || settings.BindPose || settings.AnimOverride is not null)
        {
            throw new NotSupportedException(CliText.Get("Cli_AnimationStepsOptionsUnsupported"));
        }
    }

    /// <summary>
    ///     Admits an authored-idle sample time only for a full native actor with no other pose source, so the option
    ///     is never silently ignored or combined with a pose it cannot draw.
    /// </summary>
    /// <param name="settings">The render request before opening any source or native resource.</param>
    /// <exception cref="ArgumentException">The sample time is not finite or is negative.</exception>
    /// <exception cref="NotSupportedException">The idle sample is combined with another pose route.</exception>
    internal static void ValidateIdleTimeOptions(NpcRenderSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        if (settings.IdleAnimationTime is not { } seconds)
        {
            return;
        }
        if (!float.IsFinite(seconds) || seconds < 0)
        {
            throw new ArgumentException(CliText.Get("Cli_IdleTimeInvalid"));
        }
        if (!settings.ForceGpu || settings.ForceCpu || settings.HeadOnly || settings.BindPose ||
            settings.AnimOverride is not null || settings.Portrait || settings.HavokAnimation is not null ||
            settings.HavokSkeleton is not null || settings.AnimationTime is not null ||
            settings.AnimationSteps is not null || settings.AnimationFrames)
        {
            throw new NotSupportedException(CliText.Get("Cli_IdleTimeOptionsUnsupported"));
        }
    }

    /// <summary>Rejects unsupported game interpretation before either native or legacy rendering is selected.</summary>
    /// <param name="settings">The already admitted animation options.</param>
    /// <param name="game">The game identified by the loaded original actor source.</param>
    /// <exception cref="NotSupportedException">Explicit HKX or composed neutral-idle sampling uses an unsupported game.</exception>
    internal static void ValidateAnimationGame(NpcRenderSettings settings, BethesdaGame game)
    {
        ArgumentNullException.ThrowIfNull(settings);
        if (settings.IdleAnimationTime is not null && !BethesdaViewerActorIdleAnimation.AppliesTo(game))
        {
            throw new NotSupportedException(CliText.Get("Cli_IdleTimeGameUnsupported"));
        }
        if (game == BethesdaGame.Skyrim) { return; }
        if (settings.AnimationSteps is not null)
        {
            throw new NotSupportedException(CliText.Get("Cli_AnimationStepsOriginalSkyrimRequired"));
        }
        if (settings.HavokAnimation is not null)
        {
            throw new NotSupportedException(CliText.Get("Cli_HavokOriginalSkyrimRequired"));
        }
    }

    /// <summary>Chooses native capture for the appearance resolver. TES3 uses its own scene builder.</summary>
    internal static bool ShouldUseNativeCapture(BethesdaGame game, bool forceGpu)
    {
        return forceGpu && SupportsNpcs(game);
    }

    private static bool SupportsNpcs(BethesdaGame game) => game is BethesdaGame.Skyrim or BethesdaGame.Oblivion or
        BethesdaGame.Fallout3 or BethesdaGame.FalloutNewVegas or BethesdaGame.Fallout4 or BethesdaGame.Fallout76;

    /// <summary>Requires original-source qualification for every selected record kind before rendering a batch.</summary>
    internal static void ValidateSelection(BethesdaGame game, bool hasNpcs, bool hasCreatures)
    {
        // Both TES3 record kinds are drawn by the same Morrowind scene builder as the Actors tab.
        if (game == BethesdaGame.Morrowind) return;
        if ((hasNpcs && !SupportsNpcs(game)) ||
            (hasCreatures && game is not (BethesdaGame.Oblivion or BethesdaGame.Fallout3 or BethesdaGame.FalloutNewVegas)))
        {
            throw new NotSupportedException($"Native capture does not support the selected actor kind in {game}.");
        }
    }

    /// <summary>Refuses humanoid-only composition switches instead of ignoring them for a selected creature.</summary>
    internal static void ValidateCreatureOptions(NpcRenderSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        if (settings.AnimationSteps is not null)
        {
            throw new NotSupportedException(CliText.Get("Cli_AnimationStepsOriginalSkyrimRequired"));
        }
        if (settings.HavokAnimation is not null)
        {
            throw new NotSupportedException(CliText.Get("Cli_HavokOriginalSkyrimRequired"));
        }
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
        ValidateHavokOptions(settings);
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
