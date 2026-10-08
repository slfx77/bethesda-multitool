using System.Globalization;
using System.Numerics;
using System.Text.Json.Nodes;
using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Tests.Core.Modeling.RealAsset;

/// <summary>Compares a KF document's skeleton without mistaking the KF's native block table for the skeleton's.</summary>
/// <remarks>
///     A node's declared components follow the source orthonormality contract, evaluated here from the stored words and
///     never from NifModelTransform: E = max |R R^T - I| &lt;= 1e-5 declares TRS components; anything else declares the
///     stored linear-slot components (exact-rest B1, RE-29), the stored translation, R^T as the slot and the stored scale
///     on every axis, each bit for bit, with the composite the element rule (each linear element the Float32 product of
///     the scale and one stored word). Problems name ": TRS ..." or ": linear-slot ..." so a control can tell them apart.
/// </remarks>
internal static class Cut2NifK3SkeletonComparisons
{
    /// <summary>The largest orthonormality error the source contract still declares as TRS components.</summary>
    private const double TrsTolerance = 1e-5;

    /// <summary>Exact names, occurrence order, roots and children, plus source translation and the engine's s R^T.</summary>
    public static List<string> Compare(ModelDocument document, JsonObject expectation)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(expectation);
        var problems = new List<string>();
        var graph = expectation["nodeGraph"]!.AsObject();
        var order = new List<(int Block, List<int> Children)>();
        var roots = new List<int>();
        foreach (var value in expectation["footerRoots"]!.AsArray())
        {
            var block = value!.GetValue<int>();
            if (block >= 0)
            {
                roots.Add(Place(graph, block, new HashSet<int>(), order, problems));
            }
        }

        if (document.Nodes.Count != order.Count)
        {
            problems.Add($"node count: expected {order.Count}, actual {document.Nodes.Count}");
        }

        if (document.Scenes.Count != 1 || !document.Scenes[0].RootNodeIndices.SequenceEqual(roots))
        {
            problems.Add("roots: the typed scene differs from the stored footer occurrence order");
        }

        for (var i = 0; i < Math.Min(order.Count, document.Nodes.Count); i++)
        {
            var (block, children) = order[i];
            var expected = graph[block.ToString(CultureInfo.InvariantCulture)]!.AsObject();
            var actual = document.Nodes[i];
            if (!string.Equals(actual.Name, expected["name"]!.GetValue<string>(), StringComparison.Ordinal))
            {
                problems.Add($"node {i} (block {block}): name");
            }

            if (!actual.Children.SequenceEqual(children))
            {
                problems.Add($"node {i} (block {block}): children");
            }

            CompareTransform(actual.LocalTransform, expected, i, problems);
            CompareComponents(actual, expected, i, problems);
            CompareLinearComponents(actual, expected, i, problems);
        }

        return problems;
    }

    private static int Place(JsonObject graph, int block, HashSet<int> path,
        List<(int Block, List<int> Children)> order, List<string> problems)
    {
        if (graph[block.ToString(CultureInfo.InvariantCulture)] is not JsonObject node || !path.Add(block))
        {
            problems.Add($"hierarchy: missing or cyclic block {block}");
            return -1;
        }

        var ordinal = order.Count;
        var children = new List<int>();
        order.Add((block, children));
        if (node["children"] is JsonArray links)
        {
            foreach (var value in links)
            {
                var child = value!.GetValue<int>();
                if (child >= 0)
                {
                    children.Add(Place(graph, child, path, order, problems));
                }
            }
        }

        path.Remove(block);
        return ordinal;
    }

    private static void CompareTransform(Matrix4x4 actual, JsonObject expected, int index, List<string> problems)
    {
        var translation = expected["translation"]!.AsArray();
        float[] actualTranslation = [actual.M41, actual.M42, actual.M43];
        for (var axis = 0; axis < 3; axis++)
        {
            // Composition can change signed zero, but must preserve every other source translation bit.
            if (BitConverter.SingleToUInt32Bits(Float(translation[axis]) + 0f) !=
                BitConverter.SingleToUInt32Bits(actualTranslation[axis] + 0f))
            {
                problems.Add($"node {index}: translation[{axis}]");
            }
        }

        var rotation = expected["rotation"]!.AsArray();
        var scale = Float(expected["scale"]);
        var tolerance = 1e-4f * Math.Max(1f, Math.Abs(scale));
        float[] linear = [actual.M11, actual.M12, actual.M13, actual.M21, actual.M22, actual.M23,
            actual.M31, actual.M32, actual.M33];
        for (var row = 0; row < 3; row++)
        {
            for (var column = 0; column < 3; column++)
            {
                // NIF stores a column-vector Matrix33; Shared stores the transposed row-vector product.
                var value = scale * Float(rotation[column * 3 + row]);
                if (!(Math.Abs(linear[row * 3 + column] - value) <= tolerance))
                {
                    problems.Add($"node {index}: linear[{row},{column}]");
                }
            }
        }

        if (actual.M14 != 0 || actual.M24 != 0 || actual.M34 != 0 || actual.M44 != 1)
        {
            problems.Add($"node {index}: affine column");
        }
    }

    private static float Float(JsonNode? value)
    {
        return checked((float)value!.GetValue<double>());
    }

    /// <summary>The source TRS contract is checked before animation can override individual components.</summary>
    private static void CompareComponents(SceneNode actual, JsonObject expected, int index, List<string> problems)
    {
        var source = expected["rotation"]!.AsArray().Select(static value => (double)Float(value)).ToArray();

        // This is the documented source contract, independently evaluated from the measured Matrix33.
        // Do not ask NifModelTransform to manufacture the expectation being compared with its own output.
        var expectedTrs = OrthonormalityError(source) <= TrsTolerance;
        if (actual.LocalTrs.HasValue != expectedTrs)
        {
            problems.Add($"node {index}: TRS representation differs from the source orthonormality contract");
            return;
        }

        if (actual.LocalTrs is not { } components)
        {
            return;
        }

        var determinant = source[0] * (source[4] * source[8] - source[5] * source[7]) -
                          source[1] * (source[3] * source[8] - source[5] * source[6]) +
                          source[2] * (source[3] * source[7] - source[4] * source[6]);
        var sign = determinant < 0 ? -1f : 1f;
        var scale = sign * Float(expected["scale"]);
        float[] scales = [components.Scale.X, components.Scale.Y, components.Scale.Z];
        float[] translations = [components.Translation.X, components.Translation.Y, components.Translation.Z];
        var translation = expected["translation"]!.AsArray();
        for (var axis = 0; axis < 3; axis++)
        {
            if (BitConverter.SingleToUInt32Bits(scales[axis]) != BitConverter.SingleToUInt32Bits(scale))
            {
                problems.Add($"node {index}: TRS scale[{axis}] differs from the original uniform source scale");
            }

            if (BitConverter.SingleToUInt32Bits(translations[axis]) !=
                BitConverter.SingleToUInt32Bits(Float(translation[axis])))
            {
                problems.Add($"node {index}: TRS translation[{axis}] differs from the stored source bits");
            }
        }

        // Quaternion signs are equivalent. Compare their orientation against (sign R)^T instead of choosing a sign.
        var orientation = Matrix4x4.CreateFromQuaternion(components.Rotation);
        float[] actualRotation = [orientation.M11, orientation.M12, orientation.M13, orientation.M21,
            orientation.M22, orientation.M23, orientation.M31, orientation.M32, orientation.M33];
        for (var row = 0; row < 3; row++)
        {
            for (var column = 0; column < 3; column++)
            {
                if (!(Math.Abs(actualRotation[row * 3 + column] - sign * source[column * 3 + row]) <= 1e-4))
                {
                    problems.Add($"node {index}: TRS orientation[{row},{column}] differs from the source rotation");
                }
            }
        }
    }

    /// <summary>
    ///     The exact-rest contract: linear-slot components exactly when the stored rotation fails the TRS rule, and then
    ///     the stored words bit for bit. An equal composite cannot stand in for this check: a scale folded into the slot
    ///     (slot s R^T with scale 1) composes to the same matrix but drives differently once a clip replaces the slot.
    /// </summary>
    private static void CompareLinearComponents(SceneNode actual, JsonObject expected, int index,
        List<string> problems)
    {
        var rotation = expected["rotation"]!.AsArray().Select(static value => Float(value)).ToArray();
        var expectedLinear = OrthonormalityError(rotation.Select(static value => (double)value).ToArray()) >
                             TrsTolerance;
        if (actual.LocalLinearTrs.HasValue != expectedLinear)
        {
            problems.Add($"node {index}: linear-slot presence differs from the source orthonormality contract");
            return;
        }

        if (actual.LocalLinearTrs is not { } linear)
        {
            return;
        }

        var scale = Float(expected["scale"]);
        var translation = expected["translation"]!.AsArray().Select(static value => Float(value)).ToArray();
        float[] translations = [linear.Translation.X, linear.Translation.Y, linear.Translation.Z];
        float[] scales = [linear.Scale.X, linear.Scale.Y, linear.Scale.Z];
        for (var axis = 0; axis < 3; axis++)
        {
            if (Bits(translations[axis]) != Bits(translation[axis]))
            {
                problems.Add($"node {index}: linear-slot translation[{axis}] differs from the stored source bits");
            }

            if (Bits(scales[axis]) != Bits(scale))
            {
                problems.Add($"node {index}: linear-slot scale[{axis}] differs from the stored uniform source scale");
            }
        }

        var slot = linear.RotationSlot;
        float[] slotLinear = [slot.M11, slot.M12, slot.M13, slot.M21, slot.M22, slot.M23, slot.M31, slot.M32, slot.M33];
        var local = actual.LocalTransform;
        float[] localLinear =
            [local.M11, local.M12, local.M13, local.M21, local.M22, local.M23, local.M31, local.M32, local.M33];
        for (var row = 0; row < 3; row++)
        {
            for (var column = 0; column < 3; column++)
            {
                // NIF stores a column-vector Matrix33; the slot is its transpose, word for word.
                var stored = rotation[column * 3 + row];
                if (Bits(slotLinear[row * 3 + column]) != Bits(stored))
                {
                    problems.Add($"node {index}: linear-slot rotation slot[{row},{column}] differs from the " +
                                 $"transposed stored rotation");
                }

                if (Bits(localLinear[row * 3 + column]) != Bits(scale * stored))
                {
                    problems.Add($"node {index}: linear-slot composite[{row},{column}] differs from the element rule");
                }
            }
        }

        if (new Vector4(slot.M14, slot.M24, slot.M34, slot.M44) != Vector4.UnitW ||
            new Vector3(slot.M41, slot.M42, slot.M43) != Vector3.Zero)
        {
            problems.Add($"node {index}: linear-slot rotation slot is not a pure linear matrix");
        }
    }

    /// <summary>E = max |R R^T - I| over the stored row-major words, in double.</summary>
    private static double OrthonormalityError(double[] source)
    {
        var error = 0.0;
        for (var row = 0; row < 3; row++)
        {
            for (var other = 0; other < 3; other++)
            {
                var dot = 0.0;
                for (var column = 0; column < 3; column++)
                {
                    dot += source[row * 3 + column] * source[other * 3 + column];
                }

                error = Math.Max(error, Math.Abs(dot - (row == other ? 1.0 : 0.0)));
            }
        }

        return error;
    }

    private static uint Bits(float value)
    {
        return BitConverter.SingleToUInt32Bits(value);
    }
}
