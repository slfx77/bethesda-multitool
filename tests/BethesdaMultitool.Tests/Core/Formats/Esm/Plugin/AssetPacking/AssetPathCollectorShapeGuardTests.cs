using System.Collections;
using System.Reflection;
using BethesdaMultitool.Core.Formats.Esm;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.Runtime.Readers.Generic;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.Plugin.AssetPacking;

/// <summary>
///     The asset-path collector reads ESM models through <see cref="IReflectedEsmModel" />, walks every other shape it
///     knows by type, and throws on a shape it has no arm for. These fail at test time, before a real parse can, when
///     the declared record graph or the runtime container reader starts producing a shape the collector would refuse.
/// </summary>
public sealed class AssetPathCollectorShapeGuardTests
{
    /// <summary>The private static <c>Read*</c> methods of the runtime container reader, counted on 2026-10-06.</summary>
    private const int RuntimeContainerReaderCount = 13;

    private static readonly Type[] ValueTupleDefinitions =
    [
        typeof(ValueTuple<>), typeof(ValueTuple<,>), typeof(ValueTuple<,,>), typeof(ValueTuple<,,,>),
        typeof(ValueTuple<,,,,>), typeof(ValueTuple<,,,,,>), typeof(ValueTuple<,,,,,,>),
        typeof(ValueTuple<,,,,,,,>)
    ];

    /// <summary>The control root's two lists, which the guard must report and nothing else.</summary>
    private static readonly string[] ExpectedControlProblems = ["Links[]", "Pairs[]"];

    /// <summary>
    ///     Element and pair sites of the record graph the guard must see, so a census that stopped reaching them would
    ///     not pass vacuously.
    /// </summary>
    private static readonly string[] RequiredReachPaths =
    [
        "Creatures[].SoundDefinitionsRaw[]",
        "Creatures[].DestructionDataRaw[]",
        "Races[].SkillBoosts[]",
        "RuntimeScripts[].ReferencedObjects[]",
        "Messages[].ButtonConditions[]",
        "GenericRecords[].Fields[]",
        "DestructionByFormId[]"
    ];

    /// <summary>
    ///     Every type the runtime container reader's <c>Read*</c> methods return, read from their signatures on
    ///     2026-10-06; its results are stored in open object slots of the record model.
    /// </summary>
    private static readonly Type[] ExpectedRuntimeReaderShapes =
    [
        typeof(DestructionData), typeof(List<AlternateTextureEntry>), typeof(List<DestructionStage>),
        typeof(List<LoadScreenLocationEntry>), typeof(List<string>), typeof(List<uint>),
        typeof(RuntimeTextureHashList), typeof(string)
    ];

    /// <summary>
    ///     Every shape the record graph declares is one the collector walks: each reachable model type implements the
    ///     marker, each element type has an arm, and the only key/value pair held by a list rather than a dictionary is
    ///     the creature's raw <c>KeyValuePair&lt;string, byte[]&gt;</c>. Control: the same rule over a root that holds a
    ///     list of string pairs, a list of URIs, a list of strings and a list of primitives reports exactly the first
    ///     two lists; the collector's row walk passes over the other two
    ///     (<c>AssetPathCollectorParityTests.RowStringAndPrimitiveElements_YieldNothingLikeTheReflectionWalker</c>).
    /// </summary>
    [Fact]
    public void DeclaredReach_HoldsOnlyWalkableShapes()
    {
        var census = EsmModelReachCensus.ForRecordCollection();

        var problems = UnwalkableShapes(census);

        Assert.True(problems.Count == 0,
            $"{problems.Count} declared shape(s) the asset-path collector would refuse:{Environment.NewLine}  "
            + string.Join($"{Environment.NewLine}  ",
                problems.Select(static problem => $"{problem.Key}: {problem.Value}")));
        var reached = census.ElementShapes.Concat(census.KeyValuePairs)
            .Select(static shape => shape.Path)
            .ToHashSet(StringComparer.Ordinal);
        Assert.All(RequiredReachPaths, path => Assert.Contains(path, reached));
        Assert.Contains(census.KeyValuePairs, static shape => shape.Kind == EsmModelReachCensus.ReachContainer.List
                                                              && shape.ElementType
                                                              == typeof(KeyValuePair<string, byte[]>));

        var control = UnwalkableShapes(EsmModelReachCensus.Walk(typeof(ShapeControlRoot)));

        Assert.Equal(ExpectedControlProblems, control.Keys);
    }

    /// <summary>
    ///     The runtime container reader, whose results land in open object slots, returns only shapes the collector
    ///     walks there: strings, models, and lists of primitives, strings or models. Control: the rule refuses a list
    ///     of URIs and a list of string pairs, which the collector refuses too.
    /// </summary>
    [Fact]
    public void RuntimeContainerReader_ReturnsOnlyWalkableShapes()
    {
        const BindingFlags PrivateStatic = BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.DeclaredOnly;
        var readers = Array.FindAll(typeof(RuntimeContainerFieldReader).GetMethods(PrivateStatic),
            static method => method.Name.StartsWith("Read", StringComparison.Ordinal));

        var shapes = readers.Select(static reader => reader.ReturnType)
            .Distinct()
            .OrderBy(static type => type.FullName, StringComparer.Ordinal)
            .ToList();

        Assert.Equal(RuntimeContainerReaderCount, readers.Length);
        Assert.Equal(ExpectedRuntimeReaderShapes.OrderBy(static type => type.FullName, StringComparer.Ordinal),
            shapes);
        Assert.All(shapes, static shape => Assert.True(IsWalkableSlotValue(shape),
            $"{shape.FullName} is not walked as an open slot value."));
        Assert.False(IsWalkableSlotValue(typeof(List<Uri>)));
        Assert.False(IsWalkableSlotValue(typeof(List<KeyValuePair<string, string>>)));
    }

    /// <summary>
    ///     Every declared shape the collector would refuse, keyed by its census path (by full name for a model type):
    ///     a model type without the marker, an element type with no arm, and a key/value pair held by a list unless it
    ///     is the creature's raw <c>KeyValuePair&lt;string, byte[]&gt;</c>.
    /// </summary>
    private static SortedDictionary<string, string> UnwalkableShapes(EsmModelReachCensus census)
    {
        var problems = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var model in census.ModelTypes)
        {
            if (!typeof(IReflectedEsmModel).IsAssignableFrom(model))
            {
                problems.TryAdd(model.FullName ?? model.Name, "a model type that does not implement the marker");
            }
        }

        foreach (var shape in census.ElementShapes)
        {
            if (!IsWalkableElement(shape.ElementType))
            {
                problems.TryAdd(shape.Path, $"{shape.ElementType.FullName} elements have no arm in the collector");
            }
        }

        foreach (var pair in census.KeyValuePairs)
        {
            if (pair.Kind == EsmModelReachCensus.ReachContainer.List
                && pair.ElementType != typeof(KeyValuePair<string, byte[]>))
            {
                problems.TryAdd(pair.Path, $"{pair.ElementType.FullName} held by a list; only the creature's raw "
                                           + "KeyValuePair<string, byte[]> is walked as a list element");
            }
        }

        return problems;
    }

    /// <summary>
    ///     The element arms of the collector: strings and primitives are passed over; a model is scanned; a creature's
    ///     raw pair, a generic dictionary and an array are walked; an enum, a value tuple and a
    ///     <see cref="List{T}" /> have nothing to walk.
    /// </summary>
    private static bool IsWalkableElement(Type type)
    {
        return type == typeof(string)
               || type.IsPrimitive
               || typeof(IReflectedEsmModel).IsAssignableFrom(type)
               || type == typeof(KeyValuePair<string, byte[]>)
               || (type.IsGenericType && typeof(IDictionary).IsAssignableFrom(type))
               || type.IsArray
               || type.IsEnum
               || (type.IsGenericType && Array.IndexOf(ValueTupleDefinitions, type.GetGenericTypeDefinition()) >= 0)
               || (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(List<>));
    }

    /// <summary>
    ///     Whether the collector walks a value of <paramref name="type" /> held in an open object slot without reading
    ///     it by reflection: a string or a primitive yields nothing, a model is scanned, and a non-dictionary
    ///     enumerable is walked item by item, so its items must be strings, primitives or models. Narrower than the
    ///     collector (it follows no dictionary and no nested list), which is enough for what the reader returns.
    /// </summary>
    private static bool IsWalkableSlotValue(Type type)
    {
        if (type == typeof(string) || type.IsPrimitive || typeof(IReflectedEsmModel).IsAssignableFrom(type))
        {
            return true;
        }

        if (typeof(IDictionary).IsAssignableFrom(type) || !typeof(IEnumerable).IsAssignableFrom(type))
        {
            return false;
        }

        var item = EsmModelReachCensus.ItemType(type);
        return item == typeof(string) || item.IsPrimitive || typeof(IReflectedEsmModel).IsAssignableFrom(item);
    }

    /// <summary>
    ///     The control of the declared-reach guard: a root holding two list shapes the collector refuses and two it
    ///     passes over (a record list of strings or of primitives yields nothing in the collector's row walk, as in
    ///     reflection's).
    /// </summary>
    /// <param name="Pairs">A list of string pairs, which no record list may hold.</param>
    /// <param name="Links">A list of URIs, which no record list may hold.</param>
    /// <param name="Names">A list of strings, which the row walk passes over.</param>
    /// <param name="Counts">A list of primitives, which the row walk passes over.</param>
    internal sealed record ShapeControlRoot(
        List<KeyValuePair<string, string>> Pairs,
        List<Uri> Links,
        List<string> Names,
        List<uint> Counts);
}
