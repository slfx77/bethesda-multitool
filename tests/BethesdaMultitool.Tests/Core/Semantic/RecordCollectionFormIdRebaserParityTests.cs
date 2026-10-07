using System.Collections;
using System.Reflection;
using BethesdaMultitool.Core.Formats.Esm;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.Models.World;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Decoding;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Semantic;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Semantic;

/// <summary>
///     Holds <see cref="RecordCollectionFormIdRebaser" /> to the reflection rebaser it replaced
///     (<see cref="RecordCollectionFormIdRebaserReflectionOracle" />, a frozen copy). The rewrite takes a model's
///     <see cref="Type" /> from <c>GetType()</c> on an <see cref="IReflectedEsmModel" /> parameter so the trimmer can
///     see what the clone reflects over; what it builds, maps and shares must stay exactly what the reflective walk
///     built, mapped and shared.
///     <para>
///         The graphs come from <see cref="EsmModelGraphPopulator" /> (every member populated, every uint a distinct
///         non-zero value) and are compared by <see cref="ModelGraphEquivalence" /> with the input supplied, so a node
///         one rebaser copies and the other shares is a difference. The FormID mapper records every value it is
///         handed, so both rebasers must also hand it the same values in the same order.
///     </para>
/// </summary>
public sealed class RecordCollectionFormIdRebaserParityTests
{
    /// <summary>
    ///     Model types the rebaser can reach from a record collection through writable properties, list items and
    ///     dictionary values, measured on 2026-10-06 from the compiled tree; the independent review census of the
    ///     same build also gives 235.
    /// </summary>
    private const int MeasuredRebaserReach = 235;

    /// <summary>What the test mapper adds to every non-zero FormID, as a load-order index of 1 would.</summary>
    private const uint LoadOrderOffset = 0x01000000;

    /// <summary>How many differences a failure message lists.</summary>
    private const int MaxReportedDifferences = 40;

    /// <summary>
    ///     The game the collections carry. The populator draws every enum from its defined values, the game included,
    ///     but the condition rebasers only know the plugin-era games, so the parity runs pin one that has a condition
    ///     table: the game of the master the retail parity test reads.
    /// </summary>
    private const BethesdaGame TestGame = BethesdaGame.FalloutNewVegas;

    /// <summary>
    ///     A fully populated record collection rebases to the same graph, with the same nodes copied and shared and
    ///     the same values handed to the mapper, as under the reflection rebaser; and the input holds every model type
    ///     the rebaser can reach, so every one of them took part in a comparison (the dialogue tree, which the
    ///     collection rebase drops, through <c>RebaseModel</c> on the tree itself).
    /// </summary>
    [Fact]
    public void Rebase_MatchesTheFrozenReflectionRebaser_OnEveryModelType()
    {
        var input = EsmModelGraphPopulator.PopulateCollection(3) with { Game = TestGame };
        var expectedCalls = new List<uint>();
        var actualCalls = new List<uint>();

        var expected = RecordCollectionFormIdRebaserReflectionOracle.Rebase(input, RecordingMapper(expectedCalls));
        var actual = RecordCollectionFormIdRebaser.Rebase(input, RecordingMapper(actualCalls));

        AssertNoDifferences(ModelGraphEquivalence.Compare(expected, actual, input));
        Assert.Equal(expectedCalls, actualCalls);

        // Controls: the walk mapped real FormIDs and dropped the dialogue tree, so the comparison above is not
        // between two untouched copies of the input.
        Assert.NotEmpty(actualCalls);
        Assert.Equal(input.Npcs[0].FormId + LoadOrderOffset, actual.Npcs[0].FormId);
        Assert.NotNull(input.DialogueTree);
        Assert.Null(actual.DialogueTree);

        // The collection rebase drops the dialogue tree, so the model types only the tree holds are compared by
        // rebasing the (acyclic, populated) tree on its own.
        var expectedTreeCalls = new List<uint>();
        var actualTreeCalls = new List<uint>();
        var expectedTree = RecordCollectionFormIdRebaserReflectionOracle.RebaseModel(input.DialogueTree,
            RecordingMapper(expectedTreeCalls), TestGame);
        var actualTree = RecordCollectionFormIdRebaser.RebaseModel(input.DialogueTree,
            RecordingMapper(actualTreeCalls), TestGame);
        AssertNoDifferences(ModelGraphEquivalence.Compare(expectedTree, actualTree, input.DialogueTree));
        Assert.Equal(expectedTreeCalls, actualTreeCalls);
        Assert.NotSame(input.DialogueTree, actualTree);

        var reach = RebaserReach();
        var present = PresentModelTypes(input);
        var missing = reach
            .Where(type => !present.Contains(type))
            .Select(static type => type.FullName ?? type.Name)
            .Order(StringComparer.Ordinal)
            .ToList();
        Assert.True(reach.Count >= MeasuredRebaserReach,
            $"The census reaches only {reach.Count} model types; it no longer mirrors the rebaser's walk.");
        Assert.True(missing.Count == 0,
            $"{missing.Count} reachable model type(s) are not in the populated input:{Environment.NewLine}  "
            + string.Join($"{Environment.NewLine}  ", missing));
    }

    /// <summary>
    ///     A placed reference rebased on its own, as the load-order view rebases the physical placements it
    ///     collects, matches the reflection rebaser, copies and shared nodes included.
    /// </summary>
    [Fact]
    public void RebaseModel_MatchesTheFrozenReflectionRebaser_ForPlacedReferences()
    {
        foreach (var seed in Enumerable.Range(5, 2))
        {
            var reference = (PlacedReference)EsmModelGraphPopulator.Create(typeof(PlacedReference), seed);
            var expectedCalls = new List<uint>();
            var actualCalls = new List<uint>();

            var expected = RecordCollectionFormIdRebaserReflectionOracle.RebaseModel(reference,
                RecordingMapper(expectedCalls), TestGame);
            var actual = RecordCollectionFormIdRebaser.RebaseModel(reference, RecordingMapper(actualCalls), TestGame);

            AssertNoDifferences(ModelGraphEquivalence.Compare(expected, actual, reference));
            Assert.Equal(expectedCalls, actualCalls);
            Assert.NotSame(reference, actual);
            Assert.Equal(reference.FormId + LoadOrderOffset, actual.FormId);
            Assert.Equal(reference.BaseFormId + LoadOrderOffset, actual.BaseFormId);
        }
    }

    /// <summary>
    ///     A decoded-tree node implements the marker but sits outside the model namespace. The namespace, not the
    ///     marker, decides what is cloned, so the node is shared as it always was, and its FormID is not mapped: a
    ///     rebaser that cloned whatever carries the marker would hand back a copy with a mapped FormID instead.
    /// </summary>
    [Fact]
    public void Rebase_LeavesDecodedTreeNodesSharedAndUnrebased()
    {
        var child = new DecodedNode
        {
            Label = "Child",
            Value = "0x00012346",
            RawValue = 0x00012346u,
            FormId = 0x00012346
        };
        var root = new DecodedNode
        {
            Label = "Reference",
            FormId = 0x00012345,
            Children = new List<DecodedNode> { child }
        };
        var tree = new List<DecodedNode> { root };
        var record = new GenericEsmRecord { FormId = 0x00002000, RecordType = "MSTT", DecodedTree = tree };
        var input = new RecordCollection
        {
            Game = TestGame,
            GenericRecords = new List<GenericEsmRecord> { record },
            DecodedTreesByFormId = new Dictionary<uint, IReadOnlyList<DecodedNode>>
            {
                [0x00003000] = new List<DecodedNode> { root }
            }
        };
        Assert.True(typeof(IReflectedEsmModel).IsAssignableFrom(typeof(DecodedNode)),
            "The control needs a node type that carries the marker.");
        Assert.False(EsmModelReachCensus.InModelsNamespace(typeof(DecodedNode)));

        var rebased = RecordCollectionFormIdRebaser.Rebase(input, Shift);

        var rebasedRecord = Assert.Single(rebased.GenericRecords);
        Assert.NotSame(record, rebasedRecord);
        Assert.Equal(0x01002000u, rebasedRecord.FormId);
        Assert.NotNull(rebasedRecord.DecodedTree);
        Assert.NotSame(tree, rebasedRecord.DecodedTree);
        Assert.Same(root, Assert.Single(rebasedRecord.DecodedTree));
        var (key, rebasedTree) = Assert.Single(rebased.DecodedTreesByFormId);
        Assert.Equal(0x01003000u, key);
        Assert.Same(root, Assert.Single(rebasedTree));
        Assert.Equal(0x00012345u, root.FormId);
        Assert.Same(child, Assert.Single(root.Children));
        Assert.Equal(0x00012346u, child.FormId);

        var expected = RecordCollectionFormIdRebaserReflectionOracle.Rebase(input, Shift);
        AssertNoDifferences(ModelGraphEquivalence.Compare(expected, rebased, input));
    }

    /// <summary>
    ///     A compiler-generated iterator is a type of the model namespace that does not (and cannot) carry the marker.
    ///     The reflection rebaser shared it, finding no public parameterless constructor; the rewrite refuses it and
    ///     names the iterator's type and the member that held it, since no reflective walk of it can be trim safe.
    /// </summary>
    [Fact]
    public void Rebase_RefusesAnUnmarkedModelsNamespaceValue()
    {
        var layer = new LandTextureLayer
        {
            Kind = LandTextureLayerKind.Alpha,
            BlendGridEdge = 33,
            BlendEntries = [new LandTextureBlendEntry(0, 0, 0, 0.5f), new LandTextureBlendEntry(2, 0, 0, 0.25f)]
        };
        var projected = layer.EnumerateVtxt17Entries();
        var iteratorType = projected.GetType();
        Assert.True(EsmModelReachCensus.InModelsNamespace(iteratorType),
            $"{iteratorType.FullName} is not in the model namespace, so it cannot stand for an unmarked model value.");
        Assert.False(projected is IReflectedEsmModel);
        Assert.False(projected is IList);
        var record = new GenericEsmRecord
        {
            FormId = 0x00002000,
            RecordType = "MSTT",
            Fields = new Dictionary<string, object?> { ["ITER"] = projected }
        };
        var input = new RecordCollection { Game = TestGame, GenericRecords = new List<GenericEsmRecord> { record } };

        var exception =
            Assert.Throws<InvalidOperationException>(() => RecordCollectionFormIdRebaser.Rebase(input, Shift));

        Assert.Contains(iteratorType.FullName ?? iteratorType.Name, exception.Message, StringComparison.Ordinal);
        Assert.Contains(nameof(GenericEsmRecord.Fields), exception.Message, StringComparison.Ordinal);
        Assert.Contains(nameof(IReflectedEsmModel), exception.Message, StringComparison.Ordinal);

        var oracle = RecordCollectionFormIdRebaserReflectionOracle.Rebase(input, Shift);
        Assert.Same(projected, Assert.Single(oracle.GenericRecords).Fields["ITER"]);
    }

    private static uint Shift(uint formId)
    {
        return formId == 0 ? 0 : unchecked(formId + LoadOrderOffset);
    }

    private static Func<uint, uint> RecordingMapper(List<uint> calls)
    {
        return formId =>
        {
            calls.Add(formId);
            return Shift(formId);
        };
    }

    private static void AssertNoDifferences(IReadOnlyList<string> differences)
    {
        Assert.True(differences.Count == 0,
            $"{differences.Count} difference(s) from the reflection rebaser:{Environment.NewLine}  "
            + string.Join($"{Environment.NewLine}  ", differences.Take(MaxReportedDifferences)));
    }

    /// <summary>
    ///     The model types the rebaser's walk can reach from a record collection, by declared type: writable
    ///     properties (readable, with a public setter or init accessor), list items and dictionary values, descending
    ///     into every non-enum type of the model namespace. An array ends the walk, as the rebaser hands arrays back
    ///     whole, and an open <see cref="object" /> slot is left to the populated graph.
    /// </summary>
    private static HashSet<Type> RebaserReach()
    {
        var reached = new HashSet<Type>();
        var pending = new Queue<Type>();
        pending.Enqueue(typeof(RecordCollection));
        while (pending.Count > 0)
        {
            foreach (var property in WritableProperties(pending.Dequeue()))
            {
                AddReachable(property.PropertyType, reached, pending);
            }
        }

        return reached;
    }

    private static void AddReachable(Type declared, HashSet<Type> reached, Queue<Type> pending)
    {
        var type = Nullable.GetUnderlyingType(declared) ?? declared;
        if (type.IsPrimitive || type.IsEnum || type.IsArray || type == typeof(string) || type == typeof(decimal)
            || type == typeof(object))
        {
            return;
        }

        if (EsmModelReachCensus.DictionaryArguments(type) is { } arguments)
        {
            AddReachable(arguments[1], reached, pending);
            return;
        }

        if (typeof(IEnumerable).IsAssignableFrom(type))
        {
            AddReachable(EsmModelReachCensus.ItemType(type), reached, pending);
            return;
        }

        if (!EsmModelReachCensus.InModelsNamespace(type))
        {
            return;
        }

        foreach (var concrete in ConcreteTypes(type))
        {
            if (reached.Add(concrete))
            {
                pending.Enqueue(concrete);
            }
        }
    }

    private static IEnumerable<Type> ConcreteTypes(Type type)
    {
        if (!type.IsAbstract || type.IsInterface)
        {
            return [type];
        }

        return type.Assembly.GetTypes()
            .Where(candidate => !candidate.IsAbstract && !candidate.ContainsGenericParameters
                                && type.IsAssignableFrom(candidate));
    }

    /// <summary>
    ///     The runtime model types a graph holds wherever the rebaser reads it: writable properties, list items and
    ///     dictionary values, with arrays handed back whole, descending through every model (those the dedicated
    ///     clones handle included, since the comparison covers what they build and share).
    /// </summary>
    private static HashSet<Type> PresentModelTypes(object root)
    {
        var present = new HashSet<Type>();
        var visited = new HashSet<object>(ReferenceEqualityComparer.Instance);
        var pending = new Stack<object>(WritableMemberValues(root));
        while (pending.Count > 0)
        {
            var value = pending.Pop();
            if (!value.GetType().IsValueType && !visited.Add(value))
            {
                continue;
            }

            foreach (var child in RebaserChildren(value, present))
            {
                pending.Push(child);
            }
        }

        return present;
    }

    /// <summary>
    ///     What the rebaser reads below one value, in its own order of tests; a model value is also recorded in
    ///     <paramref name="present" />.
    /// </summary>
    private static List<object> RebaserChildren(object value, HashSet<Type> present)
    {
        switch (value)
        {
            case string or Array:
                return [];
            case IDictionary dictionary:
                return [.. dictionary.Values.OfType<object>()];
            case IList list:
                return [.. list.OfType<object>()];
        }

        var type = value.GetType();
        if (type.IsEnum || !EsmModelReachCensus.InModelsNamespace(type))
        {
            return [];
        }

        present.Add(type);
        return WritableMemberValues(value);
    }

    private static List<object> WritableMemberValues(object owner)
    {
        return [.. WritableProperties(owner.GetType()).Select(property => property.GetValue(owner)).OfType<object>()];
    }

    private static PropertyInfo[] WritableProperties(Type type)
    {
        return Array.FindAll(type.GetProperties(BindingFlags.Public | BindingFlags.Instance),
            static property => property.CanRead && property.SetMethod is { IsPublic: true }
                               && property.GetIndexParameters().Length == 0);
    }
}
