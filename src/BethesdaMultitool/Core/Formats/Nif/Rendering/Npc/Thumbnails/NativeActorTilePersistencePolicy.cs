// SPDX-License-Identifier: 0BSD
using System.Collections;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Thumbnails;

/// <summary>Admits only the canonical native tile profile to the existing persistent cache.</summary>
/// <remarks>
/// The recipe requests four samples, HDR scene color and the unmodified Gamma/ACES output transform.
/// Capability fallbacks still draw but never populate this recipe's disk entry. Process renderer overrides
/// conservatively disable both disk reads and writes, including overrides whose current value resembles a default.
/// </remarks>
internal static class NativeActorTilePersistencePolicy
{
    /// <summary>The sample count represented by the persistent native recipe.</summary>
    internal const int SampleCount = 4;

    /// <summary>Checks the process environment immediately before a cache lookup and around composition.</summary>
    /// <returns>True when no viewer override is present.</returns>
    internal static bool HasDefaultEnvironment() => HasDefaultEnvironment(Environment.GetEnvironmentVariables());

    /// <summary>Checks explicit environment values without changing process state.</summary>
    /// <param name="environment">The process variables to inspect.</param>
    /// <returns>False if any viewer override is present, including an empty value.</returns>
    internal static bool HasDefaultEnvironment(IDictionary environment)
    {
        ArgumentNullException.ThrowIfNull(environment);
        foreach (var key in environment.Keys)
        {
            if (key is string name && name.StartsWith("FALLOUT_VIEWER_", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
        }
        return true;
    }

    /// <summary>Checks the effective target and session, rather than assuming a requested profile was admitted.</summary>
    /// <param name="sampleCount">Actual target sample count.</param>
    /// <param name="hdrColor">Whether the actual scene color is the canonical HDR format.</param>
    /// <param name="defaultTonemap">Whether the target retained the exact default output settings.</param>
    /// <param name="defaultSession">Whether the static composed pose has no diagnostic, live deformation or coverage fallback.</param>
    /// <returns>True only for the profile stated by the native recipe.</returns>
    internal static bool AdmitsTarget(int sampleCount, bool hdrColor, bool defaultTonemap, bool defaultSession) =>
        sampleCount == SampleCount && hdrColor && defaultTonemap && defaultSession;
}
