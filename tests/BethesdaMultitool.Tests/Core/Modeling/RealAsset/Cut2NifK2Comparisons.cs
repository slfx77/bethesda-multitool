using System.Globalization;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Animation;

namespace BethesdaMultitool.Tests.Core.Modeling.RealAsset;

/// <summary>
///     Independent K2 probe values against the existing lossless runtime views. Reuses the animation oracle for
///     keys, splines and sequences and closes its three scalar-interpolator exclusions for this measured bound.
/// </summary>
internal static class Cut2NifK2Comparisons
{
    /// <summary>Compares every measured block extent, animation fact and payload without normalizing source values.</summary>
    public static List<string> Compare(byte[] bytes, JsonObject expected)
    {
        var report = NifAnimationViewOracle.Compare(bytes, expected, NifAnimationViewJsonOptions.Faithful);
        var problems = report.Diffs;
        if (report.ExpectedPayloads != report.ComparedPayloads)
        {
            problems.Add("Not every expected payload was compared.");
        }

        if (report.NotComparedControllerMembers.Count != 0)
        {
            problems.Add("A K2 stream unexpectedly contains uncompared controller fields.");
        }

        var info = NifParser.Parse(bytes);
        if (info is null)
        {
            problems.Add("No parsed NIF header.");
            return problems;
        }

        var layout = expected["blockLayout"]!.AsArray();
        if (layout.Count != info.Blocks.Count)
        {
            problems.Add("Block-layout count differs.");
        }

        for (var i = 0; i < Math.Min(layout.Count, info.Blocks.Count); i++)
        {
            var pair = layout[i]!.AsArray();
            var block = info.Blocks[i];
            if (pair[0]!.GetValue<int>() != block.DataOffset || pair[1]!.GetValue<int>() != block.Size)
            {
                problems.Add($"Block {i} offset or size differs.");
            }
        }

        var compared = 0;
        foreach (var (key, node) in expected["animation"]!.AsObject())
        {
            var fields = node!.AsObject();
            var type = fields["type"]!.GetValue<string>();
            if (type is not ("NiFloatInterpolator" or "NiBoolInterpolator" or "NiPoint3Interpolator"))
            {
                continue;
            }

            var index = int.Parse(key, CultureInfo.InvariantCulture);
            var block = info.Blocks[index];
            JsonObject? actual = null;
            switch (type)
            {
                case "NiFloatInterpolator":
                    if (NifGeomMorpherReader.TryReadFloatInterpolatorView(bytes, info, block, out var scalar))
                    {
                        actual = new JsonObject { ["valueBits"] = scalar.ValueBits, ["data"] = scalar.DataRef };
                    }

                    break;
                case "NiBoolInterpolator":
                    if (NifPropertyInterpolatorReader.TryReadBoolInterpolatorView(bytes, info, block, out var flag))
                    {
                        actual = new JsonObject { ["value"] = flag.Value, ["data"] = flag.DataRef };
                    }

                    break;
                case "NiPoint3Interpolator":
                    if (NifPropertyInterpolatorReader.TryReadPoint3InterpolatorView(bytes, info, block, out var point))
                    {
                        actual = new JsonObject
                        {
                            ["valueBits"] = new JsonArray(JsonValue.Create(point.XBits), JsonValue.Create(point.YBits),
                                JsonValue.Create(point.ZBits)),
                            ["data"] = point.DataRef
                        };
                    }

                    break;
            }

            if (actual is null)
            {
                problems.Add($"Animation {key} {type}: runtime view refused the block.");
                continue;
            }

            NifAnimationJsonComparer.CompareMembers(fields, actual, $"animation {key} {type}", problems,
                fields.Select(static field => field.Key).Where(static name => name is not ("type" or "kind"))
                    .ToArray());
            compared++;
        }

        if (report.ExpectedAnimationBlocks != report.ComparedAnimationBlocks + compared ||
            report.NotCompared.Values.Sum() != compared)
        {
            problems.Add("Not every K2 animation fact was compared.");
        }

        return problems;
    }
}
