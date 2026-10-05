using System.Buffers.Binary;
using System.Globalization;
using System.Numerics;
using System.Text;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Modeling.Nif;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;
using static BethesdaMultitool.Tests.Core.Modeling.RealAsset.NifModelOracleSupport;

namespace BethesdaMultitool.Tests.Core.Modeling.RealAsset;

/// <summary>
///     The cut-2 slice K1 oracle's comparisons between a 20.0.0.4 scene graph read for its nodes
///     (<see cref="NifModelLegacySceneGraphReader" />) and the independent probe's record at scope <c>cut2</c>
///     (<see cref="Cut2NifK1Expectations" />): hop A1 over the probe's <c>nodeGraph</c> family (<see cref="NodeGraph" />:
///     the placement order the footer roots and Children links give, the scene roots, and per placed block its inline
///     name, children, stored flags, translation, nine rotation floats and scale bit for bit, with the typed local
///     transform against the engine's composition) and hop A2's classification (<see cref="ClassificationMismatches" />:
///     Typed is exactly the placed NiNode blocks, every other block native with a K1 reason). Each returns every mismatch,
///     so a test can run it on a mutated expectation as its control and see the mutation surface.
/// </summary>
internal static class Cut2NifK1Comparisons
{
    /// <summary>The one node type of the K1 bound; the read types its placed blocks and keeps every other block native.</summary>
    public const string NodeType = "NiNode";

    /// <summary>
    ///     The largest difference allowed between an element of a typed local transform's linear part and the engine's
    ///     s R^T, relative to max(1, |s|): the TRS rule keeps a quaternion only for a rotation orthonormal within
    ///     <see cref="NifModelTransform.OrthonormalTolerance" /> (1e-5), so its rebuilt rotation is within a small multiple
    ///     of that, and a matrix node is the stored product; a transposed or misplaced rotation is off by its asymmetry.
    /// </summary>
    private const float LinearTolerance = 1e-4f;

    private const string BlockPrefix = "block:";

    /// <summary>
    ///     The NativeOnly reasons a block of a 20.0.0.4 scene graph may carry
    ///     (<see cref="NifModelCoverage.ClassifyLegacySceneGraph" />): the two reachability reasons, the category reasons
    ///     the K1 read keeps (Havok, particles, extra data, other nodes, cameras and lights, multibounds, markers), and the
    ///     nodes-only reason for every other block.
    /// </summary>
    public static IReadOnlySet<string> LegacyNativeReasons { get; } = new HashSet<string>(StringComparer.Ordinal)
    {
        NifModelCoverage.LegacyNodesOnlyReason, NifModelCoverage.UnreachableReason,
        NifModelCoverage.OutsideHierarchyReason, NifModelCoverage.HavokReason, NifModelCoverage.ParticleNodeReason,
        NifModelCoverage.ParticleReason, NifModelCoverage.ExtraDataReason, NifModelCoverage.OtherNodeReason,
        NifModelCoverage.CameraLightReason, NifModelCoverage.MultiBoundReason, NifModelCoverage.MarkerReason
    };

    /// <summary>
    ///     The blocks the probe's hierarchy places, in the reader's pre-order (footer roots in stored order, then each
    ///     node's Children in stored order, null children skipped). A placed block the probe parsed no NiAVObject for, or a
    ///     block that is its own ancestor, is added to <paramref name="problems" /> and its branch is not entered.
    /// </summary>
    /// <param name="expectation">The K1 expectation record.</param>
    /// <param name="problems">Receives every problem the walk meets.</param>
    /// <returns>The placed blocks in pre-order.</returns>
    public static List<int> ExpectedPlacements(JsonObject expectation, List<string> problems)
    {
        ArgumentNullException.ThrowIfNull(expectation);
        ArgumentNullException.ThrowIfNull(problems);
        var graph = expectation["nodeGraph"]!.AsObject();
        var order = new List<int>();
        foreach (var root in Ints(expectation["footerRoots"]))
        {
            if (root >= 0)
            {
                Place(graph, root, new HashSet<int>(), order, problems);
            }
        }

        return order;
    }

    /// <summary>The blocks hop A2 expects Typed: the placed blocks of type <see cref="NodeType" />.</summary>
    /// <param name="expectation">The K1 expectation record.</param>
    /// <returns>The block indices.</returns>
    public static HashSet<int> ExpectedTyped(JsonObject expectation)
    {
        ArgumentNullException.ThrowIfNull(expectation);
        var graph = expectation["nodeGraph"]!.AsObject();
        return ExpectedPlacements(expectation, new List<string>())
            .Where(block => string.Equals(Text(graph[Key(block)]!["type"]), NodeType, StringComparison.Ordinal))
            .ToHashSet();
    }

    /// <summary>
    ///     Hop A1 over the probe's node graph: the document places exactly the probe's pre-order (each node's block read
    ///     from its <c>bmt.nif.block</c> row's occurrences), its one scene's roots are the footer roots, and per node the
    ///     display name is the probe's inline name, the children are the probe's non-null children in stored order, the
    ///     row's stored flags, translation, nine rotation floats and scale are the probe's bit for bit, and the typed local
    ///     transform carries the stored translation and s R^T (within <see cref="LinearTolerance" />).
    /// </summary>
    /// <param name="document">The read document.</param>
    /// <param name="expectation">The K1 expectation record.</param>
    /// <returns>Every mismatch, and how many nodes were compared.</returns>
    public static NifModelFieldComparison NodeGraph(ModelDocument document, JsonObject expectation)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(expectation);
        var mismatches = new List<string>();
        var expected = ExpectedPlacements(expectation, mismatches);
        var graph = expectation["nodeGraph"]!.AsObject();
        var rows = BlockRows(document);
        var blockOfNode = BlockOfNode(document, rows, mismatches);
        if (expected.Count != document.Nodes.Count)
        {
            mismatches.Add(string.Create(CultureInfo.InvariantCulture,
                $"the probe places {expected.Count} node(s); the document holds {document.Nodes.Count}."));
        }

        for (var node = 0; node < Math.Min(expected.Count, document.Nodes.Count); node++)
        {
            if (blockOfNode[node] != expected[node])
            {
                mismatches.Add(string.Create(CultureInfo.InvariantCulture,
                    $"node {node} is block {blockOfNode[node]}; the probe's pre-order places block {expected[node]} there."));
            }
        }

        CompareRoots(document, expectation, blockOfNode, mismatches);
        var compared = 0;
        for (var node = 0; node < document.Nodes.Count; node++)
        {
            var block = blockOfNode[node];
            if (block < 0 || graph[Key(block)] is not JsonObject probe || !rows.TryGetValue(block, out var row))
            {
                continue; // reported by the placement comparison above
            }

            CompareNode(document.Nodes[node], node, block, probe, row, blockOfNode, mismatches);
            compared++;
        }

        return new NifModelFieldComparison(mismatches, compared, []);
    }

    /// <summary>
    ///     Hop A2's classification check: the Typed blocks are exactly <paramref name="expectedTyped" />, every other block
    ///     is NativeOnly with one of <see cref="LegacyNativeReasons" />, a Havok block carries the Havok reason (or the
    ///     unreachable one), a placed NiTriShape or NiTriStrips carries the nodes-only reason, and nothing is Dropped.
    /// </summary>
    /// <param name="coverage">The read's coverage.</param>
    /// <param name="expectation">The K1 expectation record (for the placed blocks).</param>
    /// <param name="expectedTyped">The blocks expected Typed (<see cref="ExpectedTyped" />, or a control's variant).</param>
    /// <returns>Every mismatch.</returns>
    public static List<string> ClassificationMismatches(ModelSourceCoverage coverage, JsonObject expectation,
        IReadOnlySet<int> expectedTyped)
    {
        ArgumentNullException.ThrowIfNull(coverage);
        ArgumentNullException.ThrowIfNull(expectation);
        ArgumentNullException.ThrowIfNull(expectedTyped);
        var mismatches = new List<string>();
        var kinds = coverage.Elements.ToDictionary(static e => e.Identity, static e => e.Kind, StringComparer.Ordinal);
        var placed = ExpectedPlacements(expectation, new List<string>()).ToHashSet();
        var typed = new HashSet<int>();
        foreach (var classification in coverage.Classifications)
        {
            var identity = classification.ElementIdentity;
            var type = kinds[identity];
            var reason = classification.Reason ?? "";
            if (classification.Kind == ModelSourceCoverageKind.Typed)
            {
                typed.Add(BlockIndex(identity));
            }
            else if (classification.Kind != ModelSourceCoverageKind.NativeOnly)
            {
                mismatches.Add($"{identity} ({type}) is {classification.Kind}.");
            }
            else if (!LegacyNativeReasons.Contains(reason))
            {
                mismatches.Add($"{identity} ({type}) is NativeOnly with a reason outside the K1 set: '{reason}'.");
            }
            else if (type.StartsWith("bhk", StringComparison.Ordinal) &&
                     reason is not (NifModelCoverage.HavokReason or NifModelCoverage.UnreachableReason))
            {
                mismatches.Add($"{identity} ({type}) is Havok but carries '{reason}'.");
            }
            else if ((type is "NiTriShape" or "NiTriStrips") && placed.Contains(BlockIndex(identity)) &&
                     !string.Equals(reason, NifModelCoverage.LegacyNodesOnlyReason, StringComparison.Ordinal))
            {
                mismatches.Add($"{identity} ({type}) is placed geometry but carries '{reason}'.");
            }
        }

        foreach (var block in expectedTyped.Except(typed).Order())
        {
            mismatches.Add(string.Create(CultureInfo.InvariantCulture,
                $"block {block} is a placed {NodeType} the reader did not type."));
        }

        foreach (var block in typed.Except(expectedTyped).Order())
        {
            mismatches.Add(string.Create(CultureInfo.InvariantCulture,
                $"block {block} ({kinds[BlockPrefix + Key(block)]}) is Typed but is not a placed {NodeType}."));
        }

        return mismatches;
    }

    /// <summary>
    ///     The expectation with every parsed NiAVObject's name replaced by what the 20.2.0.7 layout reads from the same
    ///     bytes, hop A1's layout control: from 20.1.0.3 NiObjectNET Name is a header string-table index (nif.xml
    ///     <c>string</c>), so the four bytes where 20.0.0.4 stores the inline name's length are an index, into a string
    ///     table a 20.0.0.4 header does not have, so it names nothing.
    /// </summary>
    /// <param name="expectation">The K1 expectation record.</param>
    /// <param name="bytes">The file.</param>
    /// <returns>
    ///     The mutated record, how many blocks have a non-empty probe name, and how many blocks' first word is exactly the
    ///     Latin-1 length of the probe's inline name (the reading the control replaces).
    /// </returns>
    public static (JsonObject Mutated, int Named, int LengthWords) WithNamesReadAsStringIndices(
        JsonObject expectation, byte[] bytes)
    {
        ArgumentNullException.ThrowIfNull(expectation);
        ArgumentNullException.ThrowIfNull(bytes);
        var info = NifParser.Parse(bytes) ?? throw new InvalidDataException("NifParser could not parse the file.");
        var mutated = Cut1aProbeExpectations.Clone(expectation);
        var named = 0;
        var lengthWords = 0;
        foreach (var (key, value) in mutated["avObjects"]!.AsObject())
        {
            var entry = value!.AsObject();
            var block = int.Parse(key, CultureInfo.InvariantCulture);
            var name = Text(entry["name"]) ?? "";
            var word = BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(info.Blocks[block].DataOffset));
            named += name.Length > 0 ? 1 : 0;
            lengthWords += word == Encoding.Latin1.GetByteCount(name) ? 1 : 0;
            var indexed = word >= 0 && word < info.Strings.Count ? info.Strings[word] : null;
            entry["name"] = indexed;
            if (mutated["nodeGraph"]![key] is JsonObject node)
            {
                node["name"] = indexed;
            }
        }

        return (mutated, named, lengthWords);
    }

    private static void Place(JsonObject graph, int block, HashSet<int> path, List<int> order, List<string> problems)
    {
        if (graph[Key(block)] is not JsonObject node)
        {
            problems.Add(string.Create(CultureInfo.InvariantCulture,
                $"block {block} is placed, but the probe parsed no NiAVObject there."));
            return;
        }

        if (!path.Add(block))
        {
            problems.Add(string.Create(CultureInfo.InvariantCulture, $"block {block} is its own ancestor."));
            return;
        }

        order.Add(block);
        if (node["children"] is JsonArray children)
        {
            foreach (var child in Ints(children).Where(static child => child >= 0))
            {
                Place(graph, child, path, order, problems);
            }
        }

        path.Remove(block);
    }

    private static int[] BlockOfNode(ModelDocument document, Dictionary<int, JsonObject> rows, List<string> mismatches)
    {
        var blockOfNode = Enumerable.Repeat(-1, document.Nodes.Count).ToArray();
        foreach (var (block, row) in rows)
        {
            if (row["node"] is not JsonObject node)
            {
                continue;
            }

            foreach (var occurrence in Ints(node["occurrences"]))
            {
                if (occurrence < 0 || occurrence >= blockOfNode.Length || blockOfNode[occurrence] >= 0)
                {
                    mismatches.Add(string.Create(CultureInfo.InvariantCulture,
                        $"block {block} lists node occurrence {occurrence}, out of range or claimed twice."));
                    continue;
                }

                blockOfNode[occurrence] = block;
            }
        }

        return blockOfNode;
    }

    private static void CompareRoots(ModelDocument document, JsonObject expectation, int[] blockOfNode,
        List<string> mismatches)
    {
        var expected = Ints(expectation["footerRoots"]).Where(static root => root >= 0).ToList();
        if (document.Scenes.Count != 1)
        {
            mismatches.Add(string.Create(CultureInfo.InvariantCulture,
                $"the document holds {document.Scenes.Count} scene(s), not one."));
            return;
        }

        var roots = document.Scenes[0].RootNodeIndices
            .Select(node => node >= 0 && node < blockOfNode.Length ? blockOfNode[node] : -1).ToList();
        if (!roots.SequenceEqual(expected))
        {
            mismatches.Add(string.Create(CultureInfo.InvariantCulture,
                $"the scene roots are blocks [{string.Join(", ", roots)}]; the footer names [{string.Join(", ", expected)}]."));
        }
    }

    private static void CompareNode(SceneNode node, int nodeIndex, int block, JsonObject probe, JsonObject row,
        int[] blockOfNode, List<string> mismatches)
    {
        var where = string.Create(CultureInfo.InvariantCulture, $"node {nodeIndex} (block {block}, {Text(probe["type"])})");
        var name = Text(probe["name"]) ?? "";
        if (!string.Equals(node.Name, name, StringComparison.Ordinal))
        {
            mismatches.Add($"{where}: name '{node.Name}'; the probe's inline name is '{name}'.");
        }

        var children = node.Children
            .Select(child => child >= 0 && child < blockOfNode.Length ? blockOfNode[child] : -1).ToList();
        var expectedChildren = new List<int>();
        if (probe["children"] is JsonArray stored)
        {
            expectedChildren.AddRange(Ints(stored).Where(static child => child >= 0));
        }

        if (!children.SequenceEqual(expectedChildren))
        {
            mismatches.Add(string.Create(CultureInfo.InvariantCulture,
                $"{where}: children are blocks [{string.Join(", ", children)}]; " +
                $"the probe stores [{string.Join(", ", expectedChildren)}]."));
        }

        if (row["node"] is not JsonObject facts)
        {
            mismatches.Add($"{where}: the block row carries no node facts.");
            return;
        }

        if (Long(facts["flags"]) != Long(probe["flags"]))
        {
            mismatches.Add($"{where}: flags {facts["flags"]?.ToJsonString()}; the probe's are {probe["flags"]?.ToJsonString()}.");
        }

        var transform = facts["transform"]!.AsObject();
        var translation = probe["translation"]!.AsArray();
        var rotation = probe["rotation"]!.AsArray();
        CompareBits(where, "translation", transform["translation"]!.AsArray(), translation, mismatches);
        CompareBits(where, "rotation", transform["rotationRowMajor"]!.AsArray(), rotation, mismatches);
        var scale = Float(probe["scale"]);
        if (!TryFloat(transform["scale"], out var storedScale) || !SameBits(scale, storedScale))
        {
            mismatches.Add(
                $"{where}: scale {transform["scale"]?.ToJsonString()}; the probe's is {probe["scale"]?.ToJsonString()}.");
        }

        CompareTypedTransform(where, node.LocalTransform, translation, rotation, scale, mismatches);
    }

    private static void CompareBits(string where, string field, JsonArray reader, JsonArray probe,
        List<string> mismatches)
    {
        if (reader.Count != probe.Count)
        {
            mismatches.Add(string.Create(CultureInfo.InvariantCulture,
                $"{where}: {field} has {reader.Count} value(s); the probe's has {probe.Count}."));
            return;
        }

        for (var i = 0; i < reader.Count; i++)
        {
            if (!TryFloat(reader[i], out var value) || !TryFloat(probe[i], out var expected) ||
                !SameBits(expected, value))
            {
                mismatches.Add(string.Create(CultureInfo.InvariantCulture,
                    $"{where}: {field}[{i}] is {reader[i]?.ToJsonString()}; the probe's is {probe[i]?.ToJsonString()}."));
            }
        }
    }

    /// <summary>
    ///     The typed local transform against the engine's NiTransform: the stored translation in the translation row
    ///     (equal as numbers, so a stored negative zero matches the composed zero) and s R^T in the linear part, because
    ///     the engine applies the row-major Matrix33 R to column vectors and the document composes row vectors
    ///     (nif.xml Matrix33; NifModelTransform's remarks).
    /// </summary>
    private static void CompareTypedTransform(string where, Matrix4x4 local, JsonArray translation, JsonArray rotation,
        float scale, List<string> mismatches)
    {
        if (!SameValue(Float(translation[0]), local.M41) || !SameValue(Float(translation[1]), local.M42) ||
            !SameValue(Float(translation[2]), local.M43))
        {
            mismatches.Add(string.Create(CultureInfo.InvariantCulture,
                $"{where}: the typed translation ({local.M41:R}, {local.M42:R}, {local.M43:R}) is not the stored one."));
        }

        float[] linear = [local.M11, local.M12, local.M13, local.M21, local.M22, local.M23, local.M31, local.M32, local.M33];
        var tolerance = LinearTolerance * Math.Max(1f, Math.Abs(scale));
        for (var row = 0; row < 3; row++)
        {
            for (var column = 0; column < 3; column++)
            {
                var expected = scale * Float(rotation[column * 3 + row]);
                var actual = linear[row * 3 + column];
                if (!(Math.Abs(actual - expected) <= tolerance))
                {
                    mismatches.Add(string.Create(CultureInfo.InvariantCulture,
                        $"{where}: typed linear element ({row}, {column}) is {actual:R}; " +
                        $"the engine's s R^T gives {expected:R}."));
                    return;
                }
            }
        }
    }

    /// <summary>True when two singles are the same number (negative zero equal to zero), compared through their bits.</summary>
    private static bool SameValue(float expected, float actual)
    {
        return SameBits(expected + 0f, actual + 0f);
    }

    private static IEnumerable<int> Ints(JsonNode? array)
    {
        return array!.AsArray().Select(static value => value!.GetValue<int>());
    }

    private static string Key(int block)
    {
        return block.ToString(CultureInfo.InvariantCulture);
    }

    private static int BlockIndex(string identity)
    {
        return int.Parse(identity.AsSpan(BlockPrefix.Length), CultureInfo.InvariantCulture);
    }
}
