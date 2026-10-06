using System.Globalization;
using System.Text.Json.Nodes;
using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Tests.Core.Modeling.RealAsset;

/// <summary>The exact refreshed bear census; this is deliberately not a generic legacy-type allowance.</summary>
internal static class Cut2NifK3BearClassifications
{
    /// <summary>Each of the 188 independently measured blocks must keep its exact kind and source-family reason.</summary>
    public static List<string> Compare(ModelSourceCoverage coverage, JsonObject expectation)
    {
        ArgumentNullException.ThrowIfNull(coverage);
        ArgumentNullException.ThrowIfNull(expectation);
        var expected = Expected(expectation);
        var problems = new List<string>();
        var actual = coverage.Classifications.ToDictionary(static row => row.ElementIdentity, StringComparer.Ordinal);
        foreach (var (identity, reason) in expected)
        {
            if (!actual.TryGetValue(identity, out var row))
            {
                problems.Add($"{identity}: classification missing");
                continue;
            }

            var kind = reason is null ? ModelSourceCoverageKind.Typed : ModelSourceCoverageKind.NativeOnly;
            if (row.Kind != kind || (reason is not null && !string.Equals(row.Reason, reason, StringComparison.Ordinal)))
            {
                problems.Add($"{identity}: expected {kind} '{reason}', actual {row.Kind} '{row.Reason}'");
            }
        }

        foreach (var identity in actual.Keys.Except(expected.Keys, StringComparer.Ordinal))
        {
            problems.Add($"{identity}: classification outside the measured source census");
        }

        return problems;
    }

    private static Dictionary<string, string?> Expected(JsonObject expectation)
    {
        if (expectation["sha256"]!.GetValue<string>() != Cut2NifK3MigrationExpectations.BearSha256)
        {
            throw new InvalidDataException("The bear classification oracle cannot classify a different source pin.");
        }

        var problems = new List<string>();
        var placed = Cut2NifK1Comparisons.ExpectedPlacements(expectation, problems).ToHashSet();
        var fields = expectation["sourceFields"]!.AsObject();
        if (fields.Count != 188 || placed.Count != 33 || problems.Count != 0)
        {
            throw new InvalidDataException("The measured bear census or hierarchy changed.");
        }

        var expected = new Dictionary<string, string?>(StringComparer.Ordinal);
        foreach (var (identity, source) in fields)
        {
            var value = source!["fields"]!.AsObject();
            var block = int.Parse(identity, CultureInfo.InvariantCulture);
            var type = value["type"]!.GetValue<string>();
            string? reason = type switch
            {
                "NiNode" when placed.Contains(block) => null,
                "NiTransformController" when value["interpolator"]!.GetValue<int>() == -1 &&
                    value["active"]!.GetValue<bool>() && !value["managerControlled"]!.GetValue<bool>() =>
                    "no interpolator: no curve",
                "NiBSBoneLODController" => "runtime bone LOD",
                "BSBound" or "BSXFlags" or "NiStringExtraData" => "other extra data",
                "bhkBlendController" or "bhkSphereShape" or "bhkRigidBody" or "bhkBlendCollisionObject" or
                    "bhkCapsuleShape" or "bhkLimitedHingeConstraint" or "bhkRagdollConstraint" => "Havok (later-cut 2)",
                _ => throw new InvalidDataException($"Unmeasured bear classification at block {identity}: {type}.")
            };
            expected.Add("block:" + identity, reason);
        }

        return expected;
    }
}
