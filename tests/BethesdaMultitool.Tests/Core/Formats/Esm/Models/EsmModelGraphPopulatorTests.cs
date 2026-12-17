using System.Collections;
using System.Reflection;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Esm.Plugin.AssetPacking;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Decoding;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.Models;

/// <summary>
///     The reflection-parity tests of the trimming work (the record union, the record-list table, the FormID rebaser
///     and the asset-path collector) compare new code with a frozen copy of the reflective code over graphs built by
///     <see cref="EsmModelGraphPopulator" /> and compared by <see cref="ModelGraphEquivalence" />. A parity test is
///     only as strong as the graph it walks, so these pin the populator against the declared reach of the collector
///     (<see cref="EsmModelReachCensus" />) and show that the comparer reports what it must.
/// </summary>
public sealed class EsmModelGraphPopulatorTests
{
    /// <summary>
    ///     Model types the collector can reach from a record collection, measured on 2026-10-06 from the compiled tree;
    ///     an independent review census of the same build also gives 229.
    /// </summary>
    private const int MeasuredCollectorReach = 229;

    /// <summary>
    ///     Distinct non-model element types (two value tuples and the list of button conditions) plus distinct
    ///     key/value pair types (one from a list, nine from dictionaries), measured on 2026-10-06.
    /// </summary>
    private const int MeasuredDistinctShapes = 13;

    private const int MaxWalkDepth = 32;

    /// <summary>
    ///     The model members declared as <see cref="object" /> or holding values so declared, sorted ordinally.
    /// </summary>
    private static readonly string[] ExpectedOpenSlotMembers =
    [
        "CellRecord.LightingData",
        "CombatStyleRecord.AdvancedData",
        "CombatStyleRecord.SimpleData",
        "CombatStyleRecord.StyleData",
        "DecodedNode.RawValue",
        "GenericEsmRecord.Fields",
        "LightingTemplateRecord.LightingData",
        "LoadScreenTypeRecord.LayoutData",
        "OblivionWaterMaterial.VisualProperties",
        "WaterRecord.RelatedWater",
        "WaterRecord.VisualProperties"
    ];

    /// <summary>
    ///     The sites the parity tests depend on most: both creature key/value pair lists, both value-tuple lists, both
    ///     nested condition lists and all six dictionary rows of the record collection.
    /// </summary>
    private static readonly string[] RequiredShapePaths =
    [
        "Creatures[].SoundDefinitionsRaw[]",
        "Creatures[].DestructionDataRaw[]",
        "Races[].SkillBoosts[]",
        "RuntimeScripts[].ReferencedObjects[]",
        "Messages[].ButtonConditions[]",
        "Messages[].RuntimeButtons.ButtonConditions[]",
        "AlternateTexturesByFormId[]",
        "DestructionByFormId[]",
        "TextureHashesByFormId[]",
        "BaseMaterialSwapFormIds[]",
        "BaseColorRemapIndices[]",
        "PackInCellFormIds[]",
        "DecodedTreesByFormId[]"
    ];

    /// <summary>
    ///     The value shapes the producers store in open slots; each slot member must hold every one of them.
    /// </summary>
    private static readonly ProducerShape[] ProducerShapes =
    [
        new("byte", static value => value is byte),
        new("sbyte", static value => value is sbyte),
        new("short", static value => value is short),
        new("ushort", static value => value is ushort),
        new("int", static value => value is int),
        new("uint", static value => value is uint),
        new("long", static value => value is long),
        new("ulong", static value => value is ulong),
        new("float", static value => value is float),
        new("double", static value => value is double),
        new("plain string",
            static value => value is string text && AssetPathRules.TryNormalizeRequestPath(text) is null),
        new("path-like string",
            static value => value is string text && AssetPathRules.TryNormalizeRequestPath(text) is not null),
        new("byte[]", static value => value is byte[]),
        new("three floats", static value => value is ValueTuple<float, float, float>),
        new("four floats", static value => value is ValueTuple<float, float, float, float>),
        new("six floats", static value => value is ValueTuple<float, float, float, float, float, float>),
        new("four bytes", static value => value is ValueTuple<byte, byte, byte, byte>),
        new("List<uint>", static value => value is List<uint>),
        new("List<string>", static value => value is List<string>),
        new("List<AlternateTextureEntry>", static value => value is List<AlternateTextureEntry>),
        new("List<LoadScreenLocationEntry>", static value => value is List<LoadScreenLocationEntry>),
        new("DestructionData with replacement-model paths", static value => value is DestructionData destruction
            && destruction.Stages.Any(static stage =>
                AssetPathRules.TryNormalizeRequestPath(stage.ReplacementModel) is not null)),
        new("RuntimeTextureHashList", static value => value is RuntimeTextureHashList),
        new("two-level Dictionary<string, object?>", static value => value is Dictionary<string, object> dictionary
            && dictionary.Values.Any(static item => item is Dictionary<string, object>))
    ];

    /// <summary>A populated collection holds an instance of every model type the collector can reach.</summary>
    [Fact]
    public void Populator_InstantiatesEveryReachableModelType()
    {
        var census = EsmModelReachCensus.ForRecordCollection();
        var instantiated = InstanceTypes(EsmModelGraphPopulator.PopulateCollection(1));

        var missing = census.ModelTypes
            .Where(type => !instantiated.Contains(type))
            .Select(static type => type.FullName ?? type.Name)
            .Order(StringComparer.Ordinal)
            .ToList();

        Assert.True(census.ModelTypes.Count >= MeasuredCollectorReach,
            $"The census reaches only {census.ModelTypes.Count} model types; it no longer mirrors the collector.");
        Assert.Contains(typeof(DecodedNode), census.ModelTypes);
        Assert.True(missing.Count == 0,
            $"{missing.Count} reachable model type(s) were never instantiated:{Environment.NewLine}  "
            + string.Join($"{Environment.NewLine}  ", missing));
    }

    /// <summary>
    ///     Every declared element shape, key/value pair and open slot is filled, and every open slot member holds
    ///     every producer shape.
    /// </summary>
    [Fact]
    public void Populator_FillsEveryDeclaredNonModelShape()
    {
        var census = EsmModelReachCensus.ForRecordCollection();
        var collection = EsmModelGraphPopulator.PopulateCollection(2);
        var shapes = census.ElementShapes.Concat(census.KeyValuePairs).ToList();
        var problems = new List<string>();

        var declaredPaths = shapes.Select(static shape => shape.Path).ToHashSet(StringComparer.Ordinal);
        problems.AddRange(RequiredShapePaths
            .Where(path => !declaredPaths.Contains(path))
            .Select(static path => $"{path}: not in the census"));
        problems.AddRange(shapes
            .Where(shape => !EsmModelReachCensus.ResolvePath(collection, shape.Path)
                .Any(shape.ElementType.IsInstanceOfType))
            .Select(static shape => $"{shape.Path}: no {shape.ElementType} was populated"));

        var slotValues = OpenSlotValues(census, collection, problems);
        Assert.Equal(ExpectedOpenSlotMembers, slotValues.Keys);
        foreach (var (member, values) in slotValues)
        {
            problems.AddRange(ProducerShapes
                .Where(shape => !values.Exists(shape.Matches))
                .Select(shape => $"{member}: no {shape.Name} value"));
        }

        Assert.True(shapes.Select(static shape => shape.ElementType).Distinct().Count() >= MeasuredDistinctShapes,
            "The census lists fewer element and pair shapes than were measured; it no longer mirrors the collector.");
        Assert.True(problems.Count == 0,
            $"{problems.Count} declared shape(s) were not populated:{Environment.NewLine}  "
            + string.Join($"{Environment.NewLine}  ", problems));
    }

    /// <summary>Control: the comparer reports a changed leaf, a broken sharing and a sign-only float change.</summary>
    [Fact]
    public void ModelGraphEquivalence_ReportsAChangedLeafAndABrokenSharing()
    {
        var input = new DestructionData(100, 1, new List<DestructionStage> { Stage(1), Stage(2) });
        var expected = input with { };

        // A copy that shares every node the expected graph shares is equivalent, sharing included.
        Assert.Empty(ModelGraphEquivalence.Compare(expected, input with { }, input));

        // Control 1: one changed leaf deep in the graph is reported once, at its path.
        var changedLeaf = input with
        {
            Stages = new List<DestructionStage> { input.Stages[0], input.Stages[1] with { DebrisCount = 99 } }
        };
        var leafDifference = Assert.Single(ModelGraphEquivalence.Compare(expected, changedLeaf));
        Assert.StartsWith("$.Stages[1].DebrisCount:", leafDifference, StringComparison.Ordinal);

        // Control 2: a structurally equal copy of a node the expected graph shares with the input is equal on
        // structure alone, and reported once, at the copied node, when the input is supplied.
        var copiedStages = input with { Stages = new List<DestructionStage>(input.Stages) };
        Assert.Empty(ModelGraphEquivalence.Compare(expected, copiedStages));
        var sharingDifference = Assert.Single(ModelGraphEquivalence.Compare(expected, copiedStages, input));
        Assert.StartsWith("$.Stages:", sharingDifference, StringComparison.Ordinal);

        // Control 3: floats compare bit for bit, which the records' own equality does not.
        var positiveZero = new StarfieldFloatCurveControl(0f, 1f);
        var negativeZero =
            new StarfieldFloatCurveControl(BitConverter.Int32BitsToSingle(unchecked((int)0x80000000)), 1f);
        Assert.Equal(positiveZero, negativeZero);
        var floatDifference = Assert.Single(ModelGraphEquivalence.Compare(positiveZero, negativeZero));
        Assert.StartsWith("$.Input:", floatDifference, StringComparison.Ordinal);
    }

    private static DestructionStage Stage(int index)
    {
        return new DestructionStage((byte)(10 * index), (byte)index, 0, index, 0x100u + (uint)index,
            0x200u + (uint)index, 3, $"populator\\stage\\s{index}.nif");
    }

    private static SortedDictionary<string, List<object>> OpenSlotValues(EsmModelReachCensus census,
        RecordCollection collection, List<string> problems)
    {
        var slotValues = new SortedDictionary<string, List<object>>(StringComparer.Ordinal);
        foreach (var slot in census.OpenSlots)
        {
            var values = EsmModelReachCensus.ResolvePath(collection, slot.Path);
            if (values.Count == 0)
            {
                problems.Add($"{slot.Path}: the open slot was never filled");
            }

            var member = $"{slot.Owner.Name}.{slot.Member}";
            if (!slotValues.TryGetValue(member, out var memberValues))
            {
                memberValues = [];
                slotValues.Add(member, memberValues);
            }

            memberValues.AddRange(values);
        }

        return slotValues;
    }

    /// <summary>
    ///     The runtime type of every non-scalar object reachable from <paramref name="root" /> through dictionary
    ///     entries, enumerable items and public readable properties (computed ones included, as the collector reads
    ///     them), each object visited once.
    /// </summary>
    private static HashSet<Type> InstanceTypes(object root)
    {
        var types = new HashSet<Type>();
        var visited = new HashSet<object>(ReferenceEqualityComparer.Instance);
        var pending = new Stack<(object Value, int Depth)>();
        pending.Push((root, 0));
        while (pending.Count > 0)
        {
            var (value, depth) = pending.Pop();
            var type = value.GetType();
            if (IsScalar(type) || depth > MaxWalkDepth || (!type.IsValueType && !visited.Add(value)))
            {
                continue;
            }

            types.Add(type);
            foreach (var child in Children(value))
            {
                pending.Push((child, depth + 1));
            }
        }

        return types;
    }

    private static bool IsScalar(Type type)
    {
        return type.IsPrimitive || type.IsEnum || type == typeof(string) || type == typeof(decimal);
    }

    private static List<object> Children(object value)
    {
        return value switch
        {
            IDictionary dictionary => DictionaryChildren(dictionary),
            IEnumerable items => ItemChildren(items),
            _ => PropertyChildren(value)
        };
    }

    private static List<object> DictionaryChildren(IDictionary dictionary)
    {
        var children = new List<object>();
        foreach (DictionaryEntry entry in dictionary)
        {
            children.Add(entry.Key);
            if (entry.Value is not null)
            {
                children.Add(entry.Value);
            }
        }

        return children;
    }

    private static List<object> ItemChildren(IEnumerable items)
    {
        var children = new List<object>();
        foreach (var item in items)
        {
            if (item is not null)
            {
                children.Add(item);
            }
        }

        return children;
    }

    private static List<object> PropertyChildren(object value)
    {
        var children = new List<object>();
        foreach (var property in value.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (property.CanRead && property.GetIndexParameters().Length == 0 && Read(property, value) is { } child)
            {
                children.Add(child);
            }
        }

        return children;
    }

    private static object? Read(PropertyInfo property, object owner)
    {
        try
        {
            return property.GetValue(owner);
        }
        catch (TargetInvocationException)
        {
            return null;
        }
    }

    /// <summary>One producer shape and the test that recognizes a value of it.</summary>
    /// <param name="Name">The shape's name, for the failure message.</param>
    /// <param name="Matches">True for a value of the shape.</param>
    private sealed record ProducerShape(string Name, Predicate<object> Matches);
}
