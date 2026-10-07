using System.Collections;
using System.Reflection;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Item;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.Planner.Catalog;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.Planner.Catalog;

/// <summary>
///     <see cref="DmpRecordSource" /> holds one typed row per record signature, so the catalog can merge two captures
///     of one record through the record union of the row's own model type. These hold the rows to the untyped
///     extractor table they replaced (<see cref="DmpRecordSourceExtractorOracle" />, frozen): the same signatures in
///     the same order, the same list and the same partition filter per signature, the same models. The collection
///     they read gives every list distinct records, so a row that read another list, even one of the same model type
///     (the four survival-stage lists, the three leveled-list signatures, the sixteen generic-record signatures),
///     yields a different sequence.
/// </summary>
public sealed class DmpRecordSourceRowTests
{
    /// <summary>The rows of the table, measured 2026-10-06.</summary>
    private const int RowCount = 100;

    /// <summary>How many sparse records each <see cref="RecordCollection" /> list receives.</summary>
    private const int RecordsPerList = 2;

    /// <summary>A signature no row enumerates.</summary>
    private const string UnknownType = "ZZZZ";

    /// <summary>The leveled-list signatures, which partition one list by <see cref="LeveledListRecord.ListType" />.</summary>
    private static readonly string[] LeveledListTypes = ["LVLI", "LVLN", "LVLC"];

    /// <summary>
    ///     The generic-record signatures, which partition one list by <see cref="GenericEsmRecord.RecordType" />.
    /// </summary>
    private static readonly string[] GenericRecordTypes =
    [
        "FLOR", "MSTT", "ANIO", "TACT", "ASPC", "ADDN", "LSCR", "CHIP", "IDLM", "CAMS", "MSET", "EFSH", "RGDL",
        "CSNO", "IPDS", "DOBJ"
    ];

    /// <summary>
    ///     A subset in an order unlike the table's: an unknown signature, two generic partitions of one shared list
    ///     (MSTT, DOBJ), two lists of one model type (RADS, SLPD), a leveled-list partition and a plain list.
    /// </summary>
    private static readonly string[] EnabledSubset = ["SLPD", "MSTT", "LVLN", UnknownType, "GMST", "RADS", "DOBJ"];

    /// <summary>Every row's model type is the model type of the list the frozen extractor of its signature reads.</summary>
    [Fact]
    public void EveryRow_HoldsTheModelTypeOfItsList()
    {
        var collection = BuildCollection();
        var oracle = new DmpRecordSourceExtractorOracle(collection);
        var signatures = oracle.EnumerateAll()
            .GroupBy(static entry => entry.Type, StringComparer.Ordinal)
            .ToList();

        Assert.Equal(RowCount, signatures.Count);
        var mismatches = new List<string>();
        foreach (var group in signatures)
        {
            var listType = Assert.Single(group.Select(static entry => entry.Model.GetType()).Distinct());
            Assert.True(DmpRecordSource.SupportsType(group.Key), $"{group.Key} has no row.");
            var rowType = DmpRecordSource.RowFor(group.Key).ModelType;
            if (rowType != listType)
            {
                mismatches.Add($"{group.Key}: row type {rowType.FullName}, list type {listType.FullName}");
            }
        }

        Assert.Empty(mismatches);
    }

    /// <summary>
    ///     <c>EnumerateAll</c> yields the frozen table's sequence: the same (signature, FormID, model) entries, the
    ///     same model instances, in the same order.
    /// </summary>
    [Fact]
    public void EnumerateAll_MatchesTheFrozenExtractorTable()
    {
        var collection = BuildCollection();

        var expected = new DmpRecordSourceExtractorOracle(collection).EnumerateAll().ToList();
        var actual = new DmpRecordSource(collection).EnumerateAll().ToList();

        // Not vacuous: every row yields, the shared lists included.
        Assert.Equal(RowCount, expected.Select(static entry => entry.Type).Distinct(StringComparer.Ordinal).Count());
        AssertSameSequence(expected, actual);
    }

    /// <summary>
    ///     <c>Enumerate</c> yields the frozen table's sequence for an enabled subset: the subset's own order, nothing for
    ///     an unknown signature, and nothing at all for an empty set.
    /// </summary>
    [Fact]
    public void Enumerate_MatchesTheFrozenExtractorTableForAnEnabledSubset()
    {
        var collection = BuildCollection();
        var enabled = new SortedSet<string>(EnabledSubset, StringComparer.Ordinal);
        var none = new HashSet<string>(StringComparer.Ordinal);

        var expected = new DmpRecordSourceExtractorOracle(collection).Enumerate(enabled).ToList();
        var actual = new DmpRecordSource(collection).Enumerate(enabled).ToList();

        Assert.Equal(EnabledSubset.Length - 1,
            expected.Select(static entry => entry.Type).Distinct(StringComparer.Ordinal).Count());
        Assert.DoesNotContain(expected, static entry => entry.Type == UnknownType);
        AssertSameSequence(expected, actual);
        Assert.Empty(new DmpRecordSourceExtractorOracle(collection).Enumerate(none));
        Assert.Empty(new DmpRecordSource(collection).Enumerate(none));
    }

    /// <summary>
    ///     A row scores through the union of its own model type: a named capture outranks an anonymous one, and a
    ///     model of another type is refused rather than scored as nothing.
    /// </summary>
    [Fact]
    public void RowScore_RanksANamedCaptureAboveAnAnonymousOne()
    {
        var row = DmpRecordSource.RowFor("MSTT");
        var anonymous = new GenericEsmRecord { FormId = 7, RecordType = "MSTT" };
        var named = anonymous with { EditorId = "ProtoMovableStatic" };

        Assert.True(row.Score(named) > row.Score(anonymous));
        Assert.Equal(RecordModelUnionReflectionOracle.Score(named), row.Score(named));
        var error = Assert.Throws<ArgumentException>(() => row.Score(new GlobalRecord { FormId = 7 }));
        Assert.Equal("model", error.ParamName);
    }

    /// <summary>A signature with no row is refused by name.</summary>
    [Fact]
    public void RowFor_RefusesAnUnknownRecordType()
    {
        var error = Assert.Throws<ArgumentException>(() => DmpRecordSource.RowFor(UnknownType));

        Assert.Equal("recordType", error.ParamName);
        Assert.Contains(UnknownType, error.Message, StringComparison.Ordinal);
        Assert.False(DmpRecordSource.SupportsType(UnknownType));
    }

    /// <summary>
    ///     A collection whose every <c>List&lt;T&gt;</c> holds <see cref="RecordsPerList" /> sparse records with distinct
    ///     FormIDs, plus one leveled list per leveled signature and one generic record per generic signature, each
    ///     list with one record no row's filter matches.
    /// </summary>
    private static RecordCollection BuildCollection()
    {
        var collection = new RecordCollection();
        var formId = 0x00100000u;
        foreach (var property in typeof(RecordCollection).GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            var type = property.PropertyType;
            if (!type.IsGenericType || type.GetGenericTypeDefinition() != typeof(List<>))
            {
                continue;
            }

            var list = (IList)(property.GetValue(collection)
                               ?? throw new InvalidOperationException($"RecordCollection.{property.Name} is null."));
            for (var i = 0; i < RecordsPerList; i++)
            {
                list.Add(EsmModelGraphPopulator.CreateSparse(type.GetGenericArguments()[0], formId));
                formId++;
            }
        }

        foreach (var listType in LeveledListTypes.Append("LVLX"))
        {
            collection.LeveledLists.Add(new LeveledListRecord { FormId = formId, ListType = listType });
            formId++;
        }

        foreach (var recordType in GenericRecordTypes.Append("XXXX"))
        {
            collection.GenericRecords.Add(new GenericEsmRecord { FormId = formId, RecordType = recordType });
            formId++;
        }

        return collection;
    }

    private static void AssertSameSequence(
        List<(string Type, uint FormId, object Model)> expected,
        List<(string Type, uint FormId, object Model)> actual)
    {
        Assert.Equal(expected.Count, actual.Count);
        var differences = new List<string>();
        for (var i = 0; i < expected.Count; i++)
        {
            var (expectedType, expectedFormId, expectedModel) = expected[i];
            var (actualType, actualFormId, actualModel) = actual[i];
            var sameModel = ReferenceEquals(expectedModel, actualModel);
            if (!string.Equals(expectedType, actualType, StringComparison.Ordinal) || expectedFormId != actualFormId
                || !sameModel)
            {
                var instance = sameModel ? string.Empty : ", another model instance";
                differences.Add($"[{i}] expected {expectedType} 0x{expectedFormId:X8}, "
                                + $"actual {actualType} 0x{actualFormId:X8}{instance}");
            }
        }

        Assert.Empty(differences);
    }
}
