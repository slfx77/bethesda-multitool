namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Export;

/// <summary>Pure routing rules for NIF GLB export: preference resolution and the writer decision.</summary>
internal static class NifGlbExportRouting
{
    /// <summary>The reason recorded when the native writer was asked for.</summary>
    public const string NativeRequestedReason = "The native GLB writer was requested.";

    /// <summary>Chooses the writer for a preference and an eligibility result.</summary>
    /// <param name="preference">What the caller asked for.</param>
    /// <param name="eligibility">
    ///     Whether the input can take the normalized route. Ignored for <see cref="NifGlbWriterPreference.Native" />,
    ///     whose callers never compute it.
    /// </param>
    /// <returns>
    ///     Native: the native route at stage <see cref="NifGlbDeclineStage.Requested" />. Auto: the normalized route
    ///     when eligible, else the native route carrying the declining stage and reason. Normalized: the normalized
    ///     route when eligible, else a refused decision carrying the declining stage and reason.
    /// </returns>
    /// <exception cref="ArgumentOutOfRangeException">The preference is not defined.</exception>
    /// <exception cref="ArgumentNullException">The eligibility is null.</exception>
    public static NifGlbExportDecision Decide(NifGlbWriterPreference preference, NifGlbEligibility eligibility)
    {
        ArgumentNullException.ThrowIfNull(eligibility);
        if (!Enum.IsDefined(preference))
        {
            throw new ArgumentOutOfRangeException(nameof(preference), preference, "Unknown GLB writer preference.");
        }

        if (preference == NifGlbWriterPreference.Native)
        {
            return new NifGlbExportDecision(NifGlbExportRoute.Native, preference, NifGlbDeclineStage.Requested,
                NativeRequestedReason, false);
        }

        if (eligibility.IsEligible)
        {
            return new NifGlbExportDecision(NifGlbExportRoute.Normalized, preference, NifGlbDeclineStage.None,
                null, false);
        }

        return preference == NifGlbWriterPreference.Auto
            ? new NifGlbExportDecision(NifGlbExportRoute.Native, preference, eligibility.Stage,
                eligibility.Reason, false)
            : new NifGlbExportDecision(NifGlbExportRoute.Normalized, preference, eligibility.Stage,
                eligibility.Reason, true);
    }

    /// <summary>Resolves the effective preference: explicit option, then environment value, then call-site default.</summary>
    /// <param name="explicitOption">A command-line or caller option; null when not given.</param>
    /// <param name="environmentValue">
    ///     The raw <see cref="EnvironmentVariables.Cli.GlbWriter" /> value. Null, empty or blank means unset. An
    ///     unrecognized value is ignored (the call-site default applies), so a typo cannot fail an export;
    ///     <see cref="TryParsePreference" /> lets a caller detect and report it.
    /// </param>
    /// <param name="callSite">The production entry point whose default applies last.</param>
    /// <returns>The effective preference; always Native for a pinned call site.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The call site or explicit option is not defined.</exception>
    public static NifGlbWriterPreference ResolvePreference(
        NifGlbWriterPreference? explicitOption,
        string? environmentValue,
        NifGlbExportCallSite callSite)
    {
        if (explicitOption is { } option && !Enum.IsDefined(option))
        {
            throw new ArgumentOutOfRangeException(nameof(explicitOption), option, "Unknown GLB writer preference.");
        }

        if (NifGlbExportDefaults.IsPinnedNative(callSite))
        {
            return NifGlbWriterPreference.Native;
        }

        if (explicitOption is { } chosen)
        {
            return chosen;
        }

        return TryParsePreference(environmentValue, out var fromEnvironment)
            ? fromEnvironment
            : NifGlbExportDefaults.For(callSite);
    }

    /// <summary>Parses a preference name: <c>native</c>, <c>auto</c> or <c>normalized</c>, trimmed, case-insensitive.</summary>
    /// <param name="value">The raw text.</param>
    /// <param name="preference">The parsed preference, or Native when parsing fails.</param>
    /// <returns>True only for one of the three names; numbers and other spellings are rejected.</returns>
    public static bool TryParsePreference(string? value, out NifGlbWriterPreference preference)
    {
        switch (value?.Trim().ToUpperInvariant())
        {
            case "NATIVE":
                preference = NifGlbWriterPreference.Native;
                return true;
            case "AUTO":
                preference = NifGlbWriterPreference.Auto;
                return true;
            case "NORMALIZED":
                preference = NifGlbWriterPreference.Normalized;
                return true;
            default:
                preference = NifGlbWriterPreference.Native;
                return false;
        }
    }
}
