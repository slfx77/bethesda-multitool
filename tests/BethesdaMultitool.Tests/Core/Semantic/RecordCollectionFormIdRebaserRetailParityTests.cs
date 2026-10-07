using System.Collections;
using System.Reflection;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Semantic;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Semantic;

/// <summary>
///     Holds <see cref="RecordCollectionFormIdRebaser" /> to the frozen reflection rebaser
///     (<see cref="RecordCollectionFormIdRebaserReflectionOracle" />) on the installed FalloutNV.esm, so the parity the
///     synthetic graphs prove (<see cref="RecordCollectionFormIdRebaserParityTests" />) also holds for every record the
///     retail master carries.
///     <para>
///         The master is compared in bounded pieces rather than as one graph: every record of every record list is
///         rebased on its own, as <c>RebaseModel</c> does, and every other member of the collection through a
///         collection that holds only that member. The pieces add up to the whole rebase exactly: the rebaser carries
///         no state from one value to the next, and the member name a list hands down to its items only matters for a
///         uint, a uint array or a <c>WeatherTimeBands&lt;uint&gt;</c>, which no record list holds. Peak memory is then
///         two copies of the largest single record (a worldspace with its cells) instead of two copies of the master.
///     </para>
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class RecordCollectionFormIdRebaserRetailParityTests
{
    /// <summary>What the test mapper adds to every non-zero FormID, as a load-order index of 1 would.</summary>
    private const uint LoadOrderOffset = 0x01000000;

    /// <summary>How many differences a failure message lists.</summary>
    private const int MaxReportedDifferences = 40;

    /// <summary>
    ///     Every record and every other member of the retail collection rebases to the same graph, with the same nodes
    ///     copied and shared and the same values handed to the mapper, as under the reflection rebaser.
    /// </summary>
    [Fact]
    public async Task Rebase_MatchesTheFrozenReflectionRebaser_OnTheRetailFnvMaster()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var esm = RealAssetPaths.Masters.FalloutNv();
        Assert.SkipWhen(esm is null, RealAssetPaths.SkipMessage("FalloutNV.esm"));

        var loaded = await RealAssetEsmCache.LoadAsync(esm, TestContext.Current.CancellationToken);
        var records = loaded.Records;
        var report = new List<string>();
        var differenceCount = 0;
        var recordCount = 0;
        var memberCount = 0;
        var mappedValues = 0L;

        foreach (var property in WritableProperties(typeof(RecordCollection)))
        {
            var value = property.GetValue(records);
            if (IsRecordList(property.PropertyType) && value is IList list)
            {
                for (var index = 0; index < list.Count; index++)
                {
                    if (list[index] is not { } item)
                    {
                        continue;
                    }

                    var piece = CompareRecord(item, records.Game);
                    differenceCount += Report($"{property.Name}[{index}]", piece, report);
                    mappedValues += piece.ActualMapperCalls;
                    recordCount++;
                }

                continue;
            }

            var memberPiece = CompareMember(property, value, records.Game);
            differenceCount += Report(property.Name, memberPiece, report);
            mappedValues += memberPiece.ActualMapperCalls;
            memberCount++;
        }

        Assert.True(differenceCount == 0,
            $"{differenceCount} difference(s) from the reflection rebaser over {recordCount} record(s) and "
            + $"{memberCount} other member(s); the first {report.Count}:{Environment.NewLine}  "
            + string.Join($"{Environment.NewLine}  ", report));

        // Control: the comparison covered real records and mapped real FormIDs, not an empty or untouched master.
        Assert.True(recordCount > 0 && mappedValues > 0,
            $"Compared {recordCount} record(s) handing {mappedValues} value(s) to the mapper; the master looks empty.");
    }

    private static Piece CompareRecord(object record, BethesdaGame game)
    {
        var expectedCalls = new List<uint>();
        var actualCalls = new List<uint>();
        var expected = RecordCollectionFormIdRebaserReflectionOracle.RebaseModel(record, RecordingMapper(expectedCalls),
            game);
        var actual = RecordCollectionFormIdRebaser.RebaseModel(record, RecordingMapper(actualCalls), game);
        return new Piece(ModelGraphEquivalence.Compare(expected, actual, record),
            expectedCalls.SequenceEqual(actualCalls), expectedCalls.Count, actualCalls.Count);
    }

    private static Piece CompareMember(PropertyInfo property, object? value, BethesdaGame game)
    {
        var partial = new RecordCollection { Game = game };
        property.SetValue(partial, value);
        var expectedCalls = new List<uint>();
        var actualCalls = new List<uint>();
        var expected = RecordCollectionFormIdRebaserReflectionOracle.Rebase(partial, RecordingMapper(expectedCalls));
        var actual = RecordCollectionFormIdRebaser.Rebase(partial, RecordingMapper(actualCalls));
        return new Piece(ModelGraphEquivalence.Compare(expected, actual, partial),
            expectedCalls.SequenceEqual(actualCalls), expectedCalls.Count, actualCalls.Count);
    }

    private static int Report(string path, Piece piece, List<string> report)
    {
        foreach (var difference in piece.Differences.Take(MaxReportedDifferences - report.Count))
        {
            report.Add($"{path}: {difference}");
        }

        if (piece.SameMapperCalls)
        {
            return piece.Differences.Count;
        }

        if (report.Count < MaxReportedDifferences)
        {
            report.Add($"{path}: the mapper was handed {piece.ExpectedMapperCalls} value(s) by the reflection rebaser "
                       + $"and {piece.ActualMapperCalls} by the rewrite, or the same number in a different order");
        }

        return piece.Differences.Count + 1;
    }

    private static Func<uint, uint> RecordingMapper(List<uint> calls)
    {
        return formId =>
        {
            calls.Add(formId);
            return formId == 0 ? 0 : unchecked(formId + LoadOrderOffset);
        };
    }

    /// <summary>A record list: a <see cref="List{T}" /> whose element type is an ESM model.</summary>
    private static bool IsRecordList(Type type)
    {
        return type.IsGenericType && type.GetGenericTypeDefinition() == typeof(List<>)
                                  && EsmModelReachCensus.InModelsNamespace(type.GetGenericArguments()[0]);
    }

    /// <summary>The members the rebaser copies: readable, with a public setter or init accessor, no indexer.</summary>
    private static PropertyInfo[] WritableProperties(Type type)
    {
        return Array.FindAll(type.GetProperties(BindingFlags.Public | BindingFlags.Instance),
            static property => property.CanRead && property.SetMethod is { IsPublic: true }
                               && property.GetIndexParameters().Length == 0);
    }

    /// <summary>One compared piece of the master.</summary>
    /// <param name="Differences">The structural and sharing differences, each with its path inside the piece.</param>
    /// <param name="SameMapperCalls">Whether both rebasers handed the mapper the same values in the same order.</param>
    /// <param name="ExpectedMapperCalls">How many values the reflection rebaser handed the mapper.</param>
    /// <param name="ActualMapperCalls">How many values the rewrite handed the mapper.</param>
    private sealed record Piece(
        IReadOnlyList<string> Differences,
        bool SameMapperCalls,
        int ExpectedMapperCalls,
        int ActualMapperCalls);
}
