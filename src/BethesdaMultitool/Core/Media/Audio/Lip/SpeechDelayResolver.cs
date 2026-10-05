using System.Globalization;
using BethesdaMultitool.Core.Formats.Esm.Enums;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;

namespace BethesdaMultitool.Core.Media.Audio.Lip;

/// <summary>Resolves the effective fSpeechDelay game setting from an explicitly ordered, unmerged GMST inventory.</summary>
/// <remarks>
///     <para>
///         Shared docs/m5-lip-clock-binding.md:83-87 and :161-170: the executable's static setting starts at zero and
///         only the master's GMST overrides it, so using that zero misses the master value. The setting is found by
///         its editor ID, case-insensitively as <see cref="GameSettingRegistry" /> does, inside each source in the
///         caller's load order; the last source that defines it wins and every earlier candidate stays reported.
///     </para>
///     <para>
///         FormIDs are reported but not compared across sources: an override's raw FormID depends on its plugin's
///         master list, which a <see cref="GameSettingRecord" /> does not carry. The last source defining the setting
///         must have exactly one finite float definition. Earlier malformed or duplicated definitions remain
///         diagnostics without invalidating a valid later winner. A finite negative value remains source information;
///         <see cref="LipSpeechSchedule.Create" /> separately refuses that unsupported scheduling case. The caller
///         proves the inventory complete and keeps its sources alive; this component neither discovers omitted GMSTs
///         nor infers the engine's load order.
///     </para>
/// </remarks>
public static class SpeechDelayResolver
{
    /// <summary>The setting's editor ID.</summary>
    public const string EditorId = "fSpeechDelay";

    /// <summary>Resolves the setting across sources ordered from first loaded to last loaded.</summary>
    /// <param name="orderedSources">Every source's complete GMST inventory, in explicit load order.</param>
    /// <param name="cancellationToken">Cancels the scan.</param>
    /// <returns>A resolved value with its overridden candidates, or a status explaining why no value is offered.</returns>
    /// <exception cref="ArgumentNullException">The source list is null.</exception>
    /// <exception cref="ArgumentException">The source list contains a null source.</exception>
    public static SpeechDelayResolution Resolve(IReadOnlyList<GameSettingSource> orderedSources,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(orderedSources);
        cancellationToken.ThrowIfCancellationRequested();
        var candidates = new List<SpeechDelayCandidate>();
        var diagnostics = new List<SpeechDelayDiagnostic>();
        var winningDefinitionCount = 0;
        for (var sourceIndex = 0; sourceIndex < orderedSources.Count; sourceIndex++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var source = orderedSources[sourceIndex]
                         ?? throw new ArgumentException("The ordered sources cannot contain null.", nameof(orderedSources));
            var definitions = 0;
            foreach (var setting in source.Settings)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (!string.Equals(setting.EditorId, EditorId, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                candidates.Add(new SpeechDelayCandidate(sourceIndex, source.Name, setting));
                definitions++;
                if (!HasFiniteFloat(setting))
                {
                    diagnostics.Add(new SpeechDelayDiagnostic(sourceIndex, source.Name,
                        SpeechDelayResolutionStatus.Malformed, string.Create(CultureInfo.InvariantCulture,
                            $"{source.Name} holds fSpeechDelay record 0x{setting.FormId:X8} without a finite float value.")));
                }
            }

            if (definitions > 0)
            {
                winningDefinitionCount = definitions;
            }

            if (definitions > 1)
            {
                diagnostics.Add(new SpeechDelayDiagnostic(sourceIndex, source.Name,
                    SpeechDelayResolutionStatus.Ambiguous, string.Create(CultureInfo.InvariantCulture,
                        $"{source.Name} defines fSpeechDelay {definitions} times; record order within that source cannot choose a winner.")));
            }
        }

        var found = candidates.ToArray();
        var reported = diagnostics.ToArray();
        if (found.Length == 0)
        {
            return new SpeechDelayResolution(SpeechDelayResolutionStatus.Missing, found, reported,
                "No source defines fSpeechDelay; no value is substituted.");
        }

        var winner = found[^1];
        if (winningDefinitionCount > 1)
        {
            return new SpeechDelayResolution(SpeechDelayResolutionStatus.Ambiguous, found, reported,
                string.Create(CultureInfo.InvariantCulture,
                    $"The winning source {winner.SourceName} defines fSpeechDelay more than once; no value is selected."));
        }

        if (!HasFiniteFloat(winner.Record))
        {
            return new SpeechDelayResolution(SpeechDelayResolutionStatus.Malformed, found, reported,
                string.Create(CultureInfo.InvariantCulture,
                    $"The winning source {winner.SourceName} has no finite float fSpeechDelay value; earlier definitions are not a fallback."));
        }

        return new SpeechDelayResolution(SpeechDelayResolutionStatus.Resolved, found, reported,
            string.Create(CultureInfo.InvariantCulture,
                $"{winner.SourceName} supplies the effective value; {found.Length - 1} earlier candidate(s) are overridden."));
    }

    /// <summary>Checks the stored numeric type without applying a playback admission rule to its value.</summary>
    private static bool HasFiniteFloat(GameSettingRecord record) =>
        record.ValueType == GameSettingType.Float && record.FloatValue is { } value && float.IsFinite(value);
}
