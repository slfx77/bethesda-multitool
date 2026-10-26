using System.Globalization;
using BethesdaMultitool.Core.Formats.Esm.Enums;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Semantic.LoadOrder;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;

/// <summary>Resolves the authored original-Skyrim weapon-adjustment multiplier from retained GMST inventories.</summary>
/// <remarks>
/// Uses the same unmerged source contract and case-insensitive editor-ID precedence as speech timing.
/// The source view proves completeness before absence can select the native 0.5 default. A malformed or
/// ambiguous winning source never falls back to that default or an earlier plugin. This does not calculate a pose.
/// </remarks>
internal static class OriginalSkyrimWeaponAdjustmentMultiplierResolver
{
    /// <summary>The exact setting registered by original TESV.</summary>
    internal const string EditorId = "fBodyMorphWeaponAdjustMult";
    /// <summary>Original TESV's native value before any source GMST override.</summary>
    internal const float NativeDefault = 0.5f;

    /// <summary>Resolves one setting while the caller retains the original selected source view.</summary>
    /// <param name="selection">The already parsed load order, including every original GMST inventory and its physical evidence.</param>
    /// <param name="cancellationToken">Cancels before resolution or between source records.</param>
    /// <returns>A source-backed value, explicit native default, or unavailable evidence; never a guessed multiplier.</returns>
    internal static OriginalSkyrimWeaponAdjustmentMultiplierResolution Resolve(LoadOrderSelectionView selection,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(selection);
        cancellationToken.ThrowIfCancellationRequested();
        if (selection.Records.Game != BethesdaGame.Skyrim)
        {
            return new(null, false, null, [], [], "Weapon-adjustment multiplier resolution requires original Skyrim source records.");
        }
        if (!selection.HasCompleteGameSettingSources)
        {
            return new(null, false, null, [], [], "Weapon-adjustment multiplier resolution requires every ordered original plugin's complete GMST inventory; no default is inferred.");
        }

        var candidates = new List<OriginalSkyrimWeaponAdjustmentMultiplierCandidate>();
        var diagnostics = new List<string>();
        var winningDefinitionCount = 0;
        var lastUncertainIdentitySource = -1;
        for (var sourceIndex = 0; sourceIndex < selection.GameSettingSources.Count; sourceIndex++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var source = selection.GameSettingSources[sourceIndex];
            var definitions = 0;
            foreach (var setting in source.Settings)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var evidence = setting.RawEvidence;
                if (evidence is not { IsFramingComplete: true, HasCompleteEditorIds: true })
                {
                    lastUncertainIdentitySource = sourceIndex;
                    diagnostics.Add(string.Create(CultureInfo.InvariantCulture,
                        $"{source.Name} holds GMST record 0x{setting.FormId:X8} at {setting.Offset} without complete raw identity evidence; it may conceal {EditorId}."));
                }
                if (!IsTarget(setting.EditorId) && !(evidence?.EditorIds.Any(IsTarget) ?? false))
                {
                    continue;
                }

                candidates.Add(new(sourceIndex, source.Name, setting));
                definitions++;
                if (!HasQualifiedFloat(setting))
                {
                    diagnostics.Add(string.Create(CultureInfo.InvariantCulture,
                        $"{source.Name} holds {EditorId} record 0x{setting.FormId:X8} at {setting.Offset} without one complete raw identity and an exact finite float value."));
                }
            }

            if (definitions > 0)
            {
                winningDefinitionCount = definitions;
            }
            if (definitions > 1)
            {
                diagnostics.Add(string.Create(CultureInfo.InvariantCulture,
                    $"{source.Name} defines {EditorId} {definitions} times; record order cannot choose a winner within that source."));
            }
        }

        var found = candidates.ToArray();
        var reported = diagnostics.ToArray();
        if (found.Length == 0)
        {
            if (lastUncertainIdentitySource >= 0)
            {
                return new(null, false, null, found, reported,
                    "An original Skyrim GMST record lacks complete raw identity evidence; absence and the native default cannot be established.");
            }
            return new(NativeDefault, true, null, found, reported,
                "The complete original Skyrim source set has no override; the native weapon-adjustment multiplier is 0.5.");
        }

        var winner = found[^1];
        if (lastUncertainIdentitySource >= winner.SourceIndex)
        {
            return new(null, false, null, found, reported,
                "A winning or later source has incomplete raw GMST identity evidence; earlier definitions and the native default are not fallbacks.");
        }
        if (winningDefinitionCount > 1)
        {
            return new(null, false, null, found, reported,
                $"The winning source {winner.SourcePath} defines {EditorId} more than once; no value is selected.");
        }
        if (!HasQualifiedFloat(winner.Record))
        {
            return new(null, false, null, found, reported,
                $"The winning source {winner.SourcePath} has no raw-qualified finite float {EditorId}; earlier definitions and the native default are not fallbacks.");
        }

        return new(winner.Record.FloatValue, false, winner, found, reported,
            $"The winning source {winner.SourcePath} supplies the authored weapon-adjustment multiplier.");
    }

    /// <summary>Requires raw source proof while retaining every finite float without a pose admission policy.</summary>
    private static bool HasQualifiedFloat(GameSettingRecord record) =>
        record.RawEvidence is { IsFramingComplete: true, HasUnambiguousEditorId: true, HasExactFloatData: true } evidence &&
        IsTarget(evidence.EditorIds[0]) && IsTarget(record.EditorId) &&
        record.ValueType == GameSettingType.Float && record.FloatValue is { } value && float.IsFinite(value);

    private static bool IsTarget(string? editorId) => string.Equals(editorId, EditorId, StringComparison.OrdinalIgnoreCase);
}
