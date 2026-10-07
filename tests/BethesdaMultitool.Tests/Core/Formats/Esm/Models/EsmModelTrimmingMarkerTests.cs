using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Runtime.CompilerServices;
using BethesdaMultitool.Core.Formats.Esm;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Esm.Models.Reflection;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Decoding;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.Models;

/// <summary>
///     The trimmed CLI keeps the members the FormID rebaser, the asset-path collector and the record union reach
///     through reflection only because every ESM model type implements <see cref="IReflectedEsmModel" />, whose
///     <see cref="DynamicallyAccessedMembersAttribute" /> tells the trimmer to keep them. A model type that does not
///     implement it compiles, runs untrimmed and silently loses its properties in the published executable, so the
///     rule is enforced here: every non-static, non-enum, non-compiler-generated type of the model namespace (the same
///     namespace test the rebaser and the collector apply) must implement the marker, and nothing outside that
///     namespace but the decoded-tree node may.
/// </summary>
public sealed class EsmModelTrimmingMarkerTests
{
    /// <summary>
    ///     The full name of the private plan type the union caches per model type: a nested private type, which the
    ///     guard excludes because nothing hands one to a reflective walker.
    /// </summary>
    private const string UnionTypePlanName = "BethesdaMultitool.Core.Formats.Esm.Models.RecordModelUnion+TypePlan";

    /// <summary>Every guarded type of the model namespace implements the marker; the message lists each offender.</summary>
    [Fact]
    public void EveryEsmModelType_CarriesTheMarker()
    {
        var offenders = FindUnmarked(typeof(IReflectedEsmModel).Assembly.GetTypes(),
            EsmModelReachCensus.ModelsNamespace);

        Assert.True(offenders.Count == 0,
            $"{offenders.Count} ESM model type(s) do not implement {nameof(IReflectedEsmModel)}; add it to each "
            + $"declaration (a derived type inherits it from its base):{Environment.NewLine}  "
            + string.Join($"{Environment.NewLine}  ", offenders.Select(static type => type.FullName)));
    }

    /// <summary>Control: the guard predicate reports an unmarked guarded type and nothing it excludes.</summary>
    [Fact]
    public void TheGuardPredicate_ReportsAnUnmarkedType()
    {
        // Control: the same predicate over this class's own nested types, under this class's namespace, must report
        // the unmarked fixture and nothing else: not the marked fixture, and not the compiler-generated closure class
        // the lambda below produces.
        var candidates = typeof(EsmModelTrimmingMarkerTests).Assembly.GetTypes()
            .Where(static type => type.DeclaringType == typeof(EsmModelTrimmingMarkerTests))
            .ToList();
        Assert.Contains(typeof(MarkedControlModel), candidates);
        Assert.Contains(candidates, static type => type.IsDefined(typeof(CompilerGeneratedAttribute), false));

        var offenders = FindUnmarked(candidates, typeof(EsmModelTrimmingMarkerTests).Namespace ?? string.Empty);

        var offender = Assert.Single(offenders);
        Assert.Equal(typeof(UnmarkedControlModel), offender);
    }

    /// <summary>The guard population is not vacuous: it holds a named exemplar of every kind of model type.</summary>
    [Fact]
    public void TheGuardPopulation_CoversEveryKindOfModelType()
    {
        var assemblyTypes = typeof(IReflectedEsmModel).Assembly.GetTypes();
        var population = assemblyTypes.Where(static type => IsGuarded(type, EsmModelReachCensus.ModelsNamespace))
            .ToList();

        Assert.True(population.Count >= 304,
            $"The guard covers only {population.Count} model types; 304 were measured on 2026-10-06.");
        Assert.Contains(typeof(AlternateTextureEntry), population); // readonly record struct
        Assert.Contains(typeof(GameSettingSource), population); // class with a validating constructor
        Assert.Contains(typeof(WeatherTimeBands<>), population); // generic type definition
        Assert.Contains(typeof(BethesdaReflectionValue), population); // abstract base of a closed union
        Assert.Contains(typeof(BethesdaReflectionStringValue), population); // derived record, inherits the marker
        Assert.Contains(typeof(DialogueVerifier.VerificationResult), population); // public, nested in a static class
        Assert.Contains(typeof(RuntimeTerrainMesh.TerrainGridReconstruction), population); // internal nested record
        var unionTypePlan = Assert.Single(assemblyTypes, static type => type.FullName == UnionTypePlanName);
        Assert.DoesNotContain(unionTypePlan, population); // private nested
    }

    /// <summary>Outside the model namespace only the decoded-tree node implements the marker.</summary>
    [Fact]
    public void OnlyModelTypesAndTheDecodedTreeNodeCarryTheMarker()
    {
        var implementers = typeof(IReflectedEsmModel).Assembly.GetTypes()
            .Where(static type => !type.IsInterface && type.GetInterfaces().Contains(typeof(IReflectedEsmModel)))
            .ToList();

        var outsideModels = implementers.Where(static type => !EsmModelReachCensus.InModelsNamespace(type)).ToList();

        var onlyOutsider = Assert.Single(outsideModels);
        Assert.Equal(typeof(DecodedNode), onlyOutsider);
        Assert.True(implementers.Count >= 305,
            $"Only {implementers.Count} types implement the marker; 304 model types plus the decoded-tree node were "
            + "measured on 2026-10-06.");
    }

    /// <summary>The marker keeps exactly the members the reflective walkers reach, and declares nothing else.</summary>
    [Fact]
    public void TheMarkerDeclaresExactlyTheWalkedMembers()
    {
        // The rebaser creates each model through its public parameterless constructor and copies its public
        // properties; the collector and the union read public properties. Nothing else is reached by reflection.
        var marker = typeof(IReflectedEsmModel);

        var attribute = Assert.Single(marker.GetCustomAttributes<DynamicallyAccessedMembersAttribute>(false));

        Assert.Equal(
            DynamicallyAccessedMemberTypes.PublicParameterlessConstructor
            | DynamicallyAccessedMemberTypes.PublicProperties,
            attribute.MemberTypes);
        Assert.True(marker.IsPublic, "A public generic method constrains its type parameter to the marker.");
        Assert.Empty(marker.GetMembers());
        Assert.Empty(marker.GetInterfaces());
    }

    /// <summary>
    ///     The guard predicate: a type whose namespace starts with <paramref name="namespacePrefix" /> (the ordinal
    ///     prefix test the rebaser and the collector apply to classify a model), excluding interfaces, enums, static
    ///     classes, delegates, compiler-generated types and private or protected nested types.
    /// </summary>
    private static bool IsGuarded(Type type, string namespacePrefix)
    {
        return type.Namespace?.StartsWith(namespacePrefix, StringComparison.Ordinal) == true
               && !type.IsInterface
               && !type.IsEnum
               && !(type.IsAbstract && type.IsSealed)
               && !typeof(Delegate).IsAssignableFrom(type)
               && !type.IsDefined(typeof(CompilerGeneratedAttribute), false)
               && !type.Name.Contains('<')
               && !(type.IsNestedPrivate || type.IsNestedFamily || type.IsNestedFamANDAssem || type.IsNestedFamORAssem);
    }

    private static List<Type> FindUnmarked(IEnumerable<Type> candidates, string namespacePrefix)
    {
        return
        [
            .. candidates
                .Where(type => IsGuarded(type, namespacePrefix)
                               && !type.GetInterfaces().Contains(typeof(IReflectedEsmModel)))
                .OrderBy(static type => type.FullName, StringComparer.Ordinal)
        ];
    }

    /// <summary>A guarded fixture without the marker: the control must report it.</summary>
    /// <param name="Value">An arbitrary member, so the record is not empty.</param>
    internal sealed record UnmarkedControlModel(int Value);

    /// <summary>A guarded fixture with the marker: the control must not report it.</summary>
    /// <param name="Value">An arbitrary member, so the record is not empty.</param>
    internal sealed record MarkedControlModel(int Value) : IReflectedEsmModel;
}
