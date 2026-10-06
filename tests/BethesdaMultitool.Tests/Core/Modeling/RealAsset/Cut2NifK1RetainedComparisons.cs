using System.Globalization;
using System.Text.Json.Nodes;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Tests.Core.Modeling.RealAsset;

/// <summary>Independent owning-link and source-family decisions for twenty measured graphs, with exact raw retention.</summary>
internal static class Cut2NifK1RetainedComparisons
{
    /// <summary>Every source identity must retain its own kind and exact native reason; aggregate counts cannot authorize it.</summary>
    public static List<string> Classifications(ModelSourceCoverage coverage, JsonObject expectation)
    {
        var expected = Expected(expectation);
        var actual = coverage.Classifications.ToDictionary(static row => row.ElementIdentity, StringComparer.Ordinal);
        var problems = new List<string>();
        foreach (var (identity, reason) in expected)
        {
            var kind = reason is null ? ModelSourceCoverageKind.Typed : ModelSourceCoverageKind.NativeOnly;
            if (!actual.TryGetValue(identity, out var row) || row.Kind != kind ||
                !string.Equals(row.Reason, reason, StringComparison.Ordinal))
            {
                problems.Add($"{identity}: expected {kind} '{reason}'");
            }
        }

        problems.AddRange(actual.Keys.Except(expected.Keys, StringComparer.Ordinal)
            .Select(static identity => identity + ": outside the measured census"));
        return problems;
    }

    /// <summary>Exact block bytes, extents, version, input reference and source-derived target are compared independently.</summary>
    public static List<string> NativeRows(IEnumerable<SceneNativeState> rows, JsonObject expectation)
    {
        var targets = Cut2NifK1NativeIdentity.Targets(expectation);
        var reference = Cut2NifK1NativeIdentity.Reference(expectation);
        var actual = new Dictionary<string, SceneNativeState>(StringComparer.Ordinal);
        var problems = new List<string>();
        foreach (var row in rows.Where(static row => row.Kind == "bmt.nif.block"))
        {
            var identity = row.SourceLocation?.ElementIdentity;
            if (identity is null || !actual.TryAdd(identity, row))
            {
                problems.Add("missing or repeated native source identity");
            }
        }

        foreach (var (key, source) in expectation["sourceFields"]!.AsObject())
        {
            var identity = "block:" + key;
            if (!actual.Remove(identity, out var row))
            {
                problems.Add(identity + ": native row missing");
                continue;
            }

            var layout = expectation["blockLayout"]![int.Parse(key, CultureInfo.InvariantCulture)]!.AsArray();
            var bytes = Convert.FromHexString(source!["sourceHex"]!.GetValue<string>());
            var payload = JsonNode.Parse(row.PayloadJson)!.AsObject();
            if (!row.HasRawContent || !row.CopyRawContent().AsSpan().SequenceEqual(bytes) ||
                row.Version != 1 || row.Target != targets[key] ||
                row.SourceLocation!.SourceIdentity != reference.SourceId ||
                row.SourceLocation.AssetReference != reference ||
                row.SourceLocation.ByteOffset != layout[0]!.GetValue<long>() ||
                row.SourceLocation.ByteLength != layout[1]!.GetValue<long>() ||
                payload["index"]!.GetValue<int>() != int.Parse(key, CultureInfo.InvariantCulture) ||
                payload["type"]!.GetValue<string>() != source["fields"]!["type"]!.GetValue<string>())
            {
                problems.Add(identity + ": native source bytes, extent or identity changed");
            }
        }

        problems.AddRange(actual.Keys.Select(static identity => identity + ": extra native row"));
        return problems;
    }

    private static Dictionary<string, string?> Expected(JsonObject expectation)
    {
        var sha256 = expectation["sha256"]!.GetValue<string>();
        if (!Cut2NifK1RetainedExpectations.Pins.TryGetValue(sha256, out var pin))
        {
            throw new InvalidDataException("Unreviewed source pin: no K1 classification is authorized.");
        }

        var fields = expectation["sourceFields"]!.AsObject();
        var problems = new List<string>();
        var placed = Cut2NifK1Comparisons.ExpectedPlacements(expectation, problems).ToHashSet();
        if (fields.Count != pin.Blocks || placed.Count != pin.Nodes || problems.Count != 0 ||
            expectation["header"]!["blockCount"]!.GetValue<int>() != pin.Blocks)
        {
            throw new InvalidDataException("Measured source census or placement changed.");
        }

        // Owning references only: controller/collision targets and constraint EntityA/EntityB are back pointers.
        var reached = new HashSet<int>();
        var pending = new Stack<int>(expectation["footerRoots"]!.AsArray().Select(static root => root!.GetValue<int>()));
        while (pending.TryPop(out var block))
        {
            if (block < 0 || !reached.Add(block))
            {
                continue;
            }

            var value = fields[block.ToString(CultureInfo.InvariantCulture)]?["fields"]?.AsObject()
                ?? throw new InvalidDataException("Owning source reference is outside the measured census.");
            string[] links = value["type"]!.GetValue<string>() switch
            {
                "NiNode" => ["extraData", "controller", "properties", "collision", "children", "effects"],
                "NiTransformController" => ["nextController", "interpolator"],
                "NiBSBoneLODController" or "bhkBlendController" => ["nextController"],
                "bhkBlendCollisionObject" => ["body"],
                "bhkRigidBody" => ["shape", "constraints"],
                _ => []
            };
            foreach (var link in links)
            {
                if (value[link] is JsonArray array)
                {
                    foreach (var child in array)
                    {
                        pending.Push(child!.GetValue<int>());
                    }
                }
                else
                {
                    pending.Push(value[link]!.GetValue<int>());
                }
            }
        }

        if (reached.Count != pin.Blocks)
        {
            throw new InvalidDataException("A family reason cannot replace an unproved owning-reference reach.");
        }

        var expected = new Dictionary<string, string?>(StringComparer.Ordinal);
        foreach (var (identity, source) in fields)
        {
            var value = source!["fields"]!.AsObject();
            var type = value["type"]!.GetValue<string>();
            string? reason = type switch
            {
                "NiNode" when placed.Contains(int.Parse(identity, CultureInfo.InvariantCulture)) => null,
                "NiTransformController" when value["interpolator"]!.GetValue<int>() == -1 &&
                    value["active"]!.GetValue<bool>() && !value["managerControlled"]!.GetValue<bool>() =>
                    "no interpolator: no curve",
                "NiBSBoneLODController" => "runtime bone LOD",
                // These exact records contain neither sequence nor manager nor an expressible free-running curve.
                "NiTextKeyExtraData" => "text keys outside a clip",
                "BSBound" or "BSXFlags" or "NiStringExtraData" => "other extra data",
                "bhkBlendController" or "bhkSphereShape" or "bhkRigidBody" or "bhkBlendCollisionObject" or
                    "bhkCapsuleShape" or "bhkLimitedHingeConstraint" or "bhkRagdollConstraint" or
                    "bhkMalleableConstraint" or "bhkConvexVerticesShape" => "Havok (later-cut 2)",
                _ => throw new InvalidDataException($"Unqualified source semantics at block {identity}: {type}.")
            };
            expected.Add("block:" + identity, reason);
        }

        return expected;
    }
}
