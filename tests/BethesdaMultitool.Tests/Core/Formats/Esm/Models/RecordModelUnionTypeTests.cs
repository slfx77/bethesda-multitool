using System.Reflection;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.Models.Reflection;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.Models;

/// <summary>
///     The record union is generic so the trimmer can see which model type it reflects over. These hold the generic
///     union to the object-typed union it replaced (<see cref="RecordModelUnionReflectionOracle" />, frozen) on every
///     model type a <see cref="RecordCollection" /> list holds, and pin what the generic form must refuse: an
///     instance of a type derived from its type argument, which it would otherwise score, fill and copy as the base
///     type.
/// </summary>
public sealed class RecordModelUnionTypeTests
{
    /// <summary>The distinct model types the <see cref="RecordCollection" /> lists hold, measured 2026-10-06.</summary>
    private const int ListElementTypeCount = 97;

    /// <summary>The capture offset the populated capture carries, so a filled offset is recognizable.</summary>
    private const long PopulatedOffset = 0x2000;

    /// <summary>The populator seed; any fixed value gives a reproducible graph.</summary>
    private const int Seed = 11;

    /// <summary>
    ///     No type derives from a model type a <see cref="RecordCollection" /> list holds, in the application or in this
    ///     test assembly, so no union instance can be of a derived type and the exact-type guard never fires in practice.
    /// </summary>
    [Fact]
    public void EveryUnionModelType_HasNoDerivedType()
    {
        var population = ListElementTypes();
        Assembly[] assemblies = [typeof(RecordCollection).Assembly, typeof(RecordModelUnionTypeTests).Assembly];

        // Control: the predicate finds the derived records of the one abstract union in the model namespace.
        Assert.Contains(typeof(BethesdaReflectionStringValue), DerivedTypes(typeof(BethesdaReflectionValue), assemblies));

        Assert.Equal(ListElementTypeCount, population.Count);
        var offenders = population
            .SelectMany(type => DerivedTypes(type, assemblies)
                .Select(derived => $"{derived.FullName} derives from {type.FullName}"))
            .ToList();
        if (offenders.Count > 0)
        {
            Assert.Fail($"{offenders.Count} type(s) derive from a union model type; the generic union refuses their "
                        + $"instances:{Environment.NewLine}  {string.Join($"{Environment.NewLine}  ", offenders)}");
        }
    }

    /// <summary>
    ///     For every model type a <see cref="RecordCollection" /> list holds, the generic union scores and fills exactly
    ///     as the frozen object-typed union: a sparse capture filled from a populated one (offset 0x2000, big-endian)
    ///     and the reverse give the same result graph, the same copied-or-returned signal, the same nodes shared with
    ///     each input and the same scores.
    /// </summary>
    [Fact]
    public void GenericFill_MatchesTheFrozenObjectUnion()
    {
        var population = ListElementTypes();
        Assert.Equal(ListElementTypeCount, population.Count);

        var failures = new List<string>();
        foreach (var type in population)
        {
            var sparse = EsmModelGraphPopulator.CreateSparse(type);
            var populated = Populated(type);
            CompareUnions(type, "sparse primary, populated secondary", sparse, populated, failures);
            CompareUnions(type, "populated primary, sparse secondary", populated, sparse, failures);
        }

        if (failures.Count > 0)
        {
            Assert.Fail($"The generic union differs from the frozen object union in {failures.Count} place(s):"
                        + $"{Environment.NewLine}  {string.Join($"{Environment.NewLine}  ", failures)}");
        }

        // Control: the comparison sees a difference when the generic union fills the other way round.
        var sparseGlobal = (GlobalRecord)EsmModelGraphPopulator.CreateSparse(typeof(GlobalRecord));
        var populatedGlobal = (GlobalRecord)Populated(typeof(GlobalRecord));
        Assert.NotEmpty(ModelGraphEquivalence.Compare(
            RecordModelUnionReflectionOracle.Fill(sparseGlobal, populatedGlobal),
            RecordModelUnion.Fill(populatedGlobal, sparseGlobal)));
    }

    /// <summary>
    ///     The generic union refuses an instance whose runtime type is derived from its type argument instead of
    ///     scoring it, or filling and copying it, as the base type; two captures of different runtime types still
    ///     return the primary unchanged, before the guard is reached.
    /// </summary>
    [Fact]
    public void GenericUnion_RefusesAnInstanceOfADerivedType()
    {
        var first = new BethesdaReflectionStringValue("first");
        var second = new BethesdaReflectionStringValue("second");

        var scoreError = Assert.Throws<InvalidOperationException>(
            () => RecordModelUnion.Score<BethesdaReflectionValue>(first));
        var fillError = Assert.Throws<InvalidOperationException>(
            () => RecordModelUnion.Fill<BethesdaReflectionValue>(first, second));

        Assert.Contains(nameof(BethesdaReflectionStringValue), scoreError.Message, StringComparison.Ordinal);
        Assert.Contains(nameof(BethesdaReflectionValue), fillError.Message, StringComparison.Ordinal);
        Assert.Same(first,
            RecordModelUnion.Fill<BethesdaReflectionValue>(first, new BethesdaReflectionSignedValue(1)));
    }

    /// <summary>The distinct element types of the <see cref="RecordCollection" /> <c>List&lt;T&gt;</c> properties.</summary>
    private static List<Type> ListElementTypes()
    {
        return
        [
            .. typeof(RecordCollection).GetProperties(BindingFlags.Public | BindingFlags.Instance)
                .Select(static property => property.PropertyType)
                .Where(static type => type.IsGenericType && type.GetGenericTypeDefinition() == typeof(List<>))
                .Select(static type => type.GetGenericArguments()[0])
                .Distinct()
                .OrderBy(static type => type.FullName, StringComparer.Ordinal)
        ];
    }

    /// <summary>Every type in <paramref name="assemblies" /> that derives from <paramref name="baseType" />.</summary>
    private static List<Type> DerivedTypes(Type baseType, Assembly[] assemblies)
    {
        return
        [
            .. assemblies.SelectMany(LoadableTypes)
                .Where(candidate => candidate.IsSubclassOf(baseType))
        ];
    }

    /// <summary>The types of <paramref name="assembly" /> that load; a type that cannot load cannot be instantiated.</summary>
    private static Type[] LoadableTypes(Assembly assembly)
    {
        try
        {
            return assembly.GetTypes();
        }
        catch (ReflectionTypeLoadException exception)
        {
            return [.. exception.Types.OfType<Type>()];
        }
    }

    /// <summary>
    ///     A fully populated capture of <paramref name="type" /> whose <c>Offset</c> is <see cref="PopulatedOffset" /> and
    ///     whose <c>IsBigEndian</c> is true, where the type declares them as the union's capture members.
    /// </summary>
    private static object Populated(Type type)
    {
        var populated = EsmModelGraphPopulator.Create(type, Seed);
        SetCaptureMember(populated, "Offset", PopulatedOffset);
        SetCaptureMember(populated, "IsBigEndian", true);
        return populated;
    }

    private static void SetCaptureMember(object model, string name, object value)
    {
        var property = model.GetType().GetProperty(name, BindingFlags.Public | BindingFlags.Instance);
        if (property is { SetMethod.IsPublic: true } && property.PropertyType == value.GetType())
        {
            property.SetValue(model, value);
        }
    }

    /// <summary>
    ///     Fills <paramref name="primary" /> from <paramref name="secondary" /> through both unions and records every
    ///     difference: the result graph, whether the primary itself came back, the nodes shared with each input, and
    ///     the score of each input and result.
    /// </summary>
    private static void CompareUnions(Type type, string label, object primary, object secondary, List<string> failures)
    {
        var subject = $"{type.FullName} ({label})";
        var expected = RecordModelUnionReflectionOracle.Fill(primary, secondary);
        var actual = InvokeGeneric(nameof(RecordModelUnion.Fill), type, primary, secondary);

        if (ReferenceEquals(expected, primary) != ReferenceEquals(actual, primary))
        {
            failures.Add($"{subject}: the oracle {(ReferenceEquals(expected, primary) ? "returned" : "copied")} the "
                         + "primary and the generic union did not");
        }

        failures.AddRange(ModelGraphEquivalence.Compare(expected, actual, primary)
            .Select(difference => $"{subject}, against the primary: {difference}"));
        failures.AddRange(ModelGraphEquivalence.Compare(expected, actual, secondary)
            .Select(difference => $"{subject}, against the secondary: {difference}"));

        foreach (var (role, model) in new[] { ("primary", primary), ("secondary", secondary), ("result", actual) })
        {
            var oracleScore = RecordModelUnionReflectionOracle.Score(model);
            var genericScore = (int)InvokeGeneric(nameof(RecordModelUnion.Score), type, model);
            if (oracleScore != genericScore)
            {
                failures.Add($"{subject}: the {role} scores {oracleScore} in the oracle and {genericScore} in the "
                             + "generic union");
            }
        }
    }

    /// <summary>
    ///     Calls <c>RecordModelUnion.Score&lt;T&gt;</c> or <c>RecordModelUnion.Fill&lt;T&gt;</c> with
    ///     <c>T</c> = <paramref name="type" />, letting an exception the union throws surface unwrapped.
    /// </summary>
    private static object InvokeGeneric(string name, Type type, params object[] arguments)
    {
        var definition = typeof(RecordModelUnion).GetMethod(name, BindingFlags.Public | BindingFlags.Static)
                         ?? throw new InvalidOperationException($"RecordModelUnion.{name}<T> was not found.");
        return definition.MakeGenericMethod(type)
                   .Invoke(null, BindingFlags.DoNotWrapExceptions, null, arguments, null)
               ?? throw new InvalidOperationException($"RecordModelUnion.{name}<{type.Name}> returned null.");
    }
}
