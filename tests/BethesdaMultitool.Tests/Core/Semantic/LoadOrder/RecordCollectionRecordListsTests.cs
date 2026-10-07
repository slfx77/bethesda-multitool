using System.Collections;
using System.Reflection;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Semantic.LoadOrder;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Semantic.LoadOrder;

/// <summary>
///     Pins the generated <see cref="RecordCollectionRecordLists" /> table to the reflection it replaced in
///     <see cref="LoadOrderSession.RemoveUnusableRecords" /> and <see cref="LoadOrderSelectionView" />: the same lists
///     in the same order, each accessor reading the property it is named for, and the same removals and FormIDs as
///     frozen copies of the former reflection loops. The parity tests fill every list with records built by
///     <see cref="EsmModelGraphPopulator.CreateSparse(Type, uint)" />.
/// </summary>
public sealed class RecordCollectionRecordListsTests
{
    /// <summary>
    ///     Record lists the reflection filter selected on 2026-10-06 (100 <c>List&lt;T&gt;</c> properties over 97
    ///     record types). A lower bound, so a filter that stopped matching cannot pass against an equally shortened
    ///     table.
    /// </summary>
    private const int MeasuredRecordListCount = 100;

    /// <summary>Records each list holds in the parity tests.</summary>
    private const int RecordsPerList = 3;

    /// <summary>The FormID of the first record in the parity tests; each further record takes the next one.</summary>
    private const uint FirstFormId = 0x00010000;

    /// <summary>The list the parity tests leave null: the first in table order.</summary>
    private const string NullListName = nameof(RecordCollection.Npcs);

    /// <summary>Positions of each list's three records that the <c>RemoveUnusableRecords</c> shape keeps.</summary>
    private static readonly int[] KeptByRemoveUnusableRecords = [0, 2];

    /// <summary>Positions of each list's three records that the <c>Append</c> shape keeps.</summary>
    private static readonly int[] KeptByAppend = [1];

    /// <summary>
    ///     Frozen copy of <c>LoadOrderSelectionView.RecordLists</c> before plan group L (LoadOrderSelectionView.cs base
    ///     468d4d5f). It pins pre-change behavior: never edit it to follow production.
    /// </summary>
    private static readonly (PropertyInfo List, PropertyInfo Id)[] FormerRecordLists = typeof(RecordCollection)
        .GetProperties()
        .Where(p => p.PropertyType.IsGenericType && p.PropertyType.GetGenericTypeDefinition() == typeof(List<>))
        .Select(p => (List: p, Id: p.PropertyType.GetGenericArguments()[0].GetProperty("FormId")))
        .Where(p => p.Id?.PropertyType == typeof(uint))
        .Select(p => (p.List, p.Id!)).ToArray();

    /// <summary>
    ///     The <see cref="RecordCollection" /> properties the former reflection selected, which the generator emits as
    ///     the table: every public <c>List&lt;T&gt;</c> property whose record type has a public <see cref="uint" />
    ///     <c>FormId</c>, in declaration order.
    ///     <para>
    ///         The order comes from <see cref="MemberInfo.MetadataToken" />, not from
    ///         <see cref="Type.GetProperties()" />: the runtime's member cache returns a property that an earlier
    ///         <c>GetProperty(name)</c> looked up ahead of the rest, and <c>RecordInventoryCoverageTests</c> looks up
    ///         <see cref="RecordCollection" /> properties by name, so the reflection order of a test process depends on
    ///         which test touched the type first.
    ///     </para>
    /// </summary>
    /// <returns>The selected properties, in a new array.</returns>
    internal static PropertyInfo[] ReflectedRecordListProperties()
    {
        return
        [
            .. FormerRecordLists.Select(static row => row.List).OrderBy(static property => property.MetadataToken)
        ];
    }

    /// <summary>
    ///     The table lists exactly the properties the reflection filter selects, in declaration order. On a mismatch
    ///     the message names the missing and extra lists and says to run the generator.
    /// </summary>
    [Fact]
    public void RecordLists_MatchTheReflectionFilterInDeclarationOrder()
    {
        string[] reflected = [.. ReflectedRecordListProperties().Select(static property => property.Name)];
        string[] table = [.. RecordCollectionRecordLists.All.Select(static recordList => recordList.Name)];
        Assert.True(reflected.Length >= MeasuredRecordListCount,
            $"The reflection filter selects {reflected.Length} lists; {MeasuredRecordListCount} were measured.");

        // Control: the comparison passes an identical sequence and reports a dropped list and a swapped pair.
        Assert.Null(DescribeDifference(reflected, reflected));
        Assert.Contains($"missing: {reflected[^1]}", DescribeDifference(reflected, reflected[..^1]),
            StringComparison.Ordinal);
        Assert.Contains("first difference at index 0",
            DescribeDifference(reflected, [reflected[1], reflected[0], .. reflected[2..]]), StringComparison.Ordinal);

        var difference = DescribeDifference(reflected, table);
        Assert.True(difference is null, difference);
    }

    /// <summary>
    ///     Each accessor returns the very list instance held by the property it is named for, on a collection whose
    ///     lists are all distinct instances. Control: an accessor whose selector reads another list of the same record
    ///     type is reported.
    /// </summary>
    [Fact]
    public void EachAccessor_ReadsThePropertyItIsNamedFor()
    {
        var properties = ReflectedRecordListProperties();
        var collection = new RecordCollection();
        foreach (var property in properties)
        {
            property.SetValue(collection, Activator.CreateInstance(property.PropertyType));
        }

        object?[] lists = [.. properties.Select(listProperty => listProperty.GetValue(collection))];
        Assert.True(Array.TrueForAll(lists, static list => list is not null), "A record list holds no instance.");
        Assert.Equal(lists.Length, lists.Distinct(ReferenceEqualityComparer.Instance).Count());

        Assert.Empty(FindMisreadAccessors(RecordCollectionRecordLists.All, collection));

        var swapped = RecordListAccessor.Create(nameof(RecordCollection.RadiationStages),
            static records => records.HungerStages, static item => item.FormId);
        Assert.Equal(nameof(RecordCollection.RadiationStages),
            Assert.Single(FindMisreadAccessors([swapped], collection)));
    }

    /// <summary>
    ///     Filtering every list through the table removes what the two former reflection loops removed and keeps the
    ///     same survivors in the same order: the <c>RemoveUnusableRecords</c> loop dropping the excluded middle record
    ///     of each list, and the <c>Append</c> loop keeping only the winning middle record. Every list holds three
    ///     records with distinct FormIDs and one list is null; both sides share the record instances, so survivors
    ///     compare by reference.
    /// </summary>
    [Fact]
    public void RemoveWhere_MatchesTheFormerReflectionLoop()
    {
        var records = SparseRecordsByList();
        var middle = records.Values.Select(static items => items[1].FormId).ToHashSet();

        var former = CollectionHolding(records);
        var current = CollectionHolding(records);
        FormerRemoveUnusableRecordsLoop(former, middle);
        var removed = 0;
        foreach (var recordList in RecordCollectionRecordLists.All)
        {
            removed += recordList.RemoveWhere(current, middle.Contains);
        }

        AssertSameLists(former, current);
        Assert.Equal(FormerRecordLists.Length - 1, removed);
        AssertSurvivors(current, records, KeptByRemoveUnusableRecords);

        var formerSelection = CollectionHolding(records);
        var currentSelection = CollectionHolding(records);
        FormerAppendLoop(formerSelection, middle.Contains);
        removed = 0;
        foreach (var recordList in RecordCollectionRecordLists.All)
        {
            removed += recordList.RemoveWhere(currentSelection, recordFormId => !middle.Contains(recordFormId));
        }

        AssertSameLists(formerSelection, currentSelection);
        Assert.Equal(2 * (FormerRecordLists.Length - 1), removed);
        AssertSurvivors(currentSelection, records, KeptByAppend);
    }

    /// <summary>
    ///     <see cref="RecordListAccessor.ForEachFormId" /> visits every record of every list, lists in declaration
    ///     order and records in list order, skips the null list, and yields the FormID set the former
    ///     <c>Complete</c> loop collected.
    /// </summary>
    [Fact]
    public void ForEachFormId_VisitsEveryRecordInListOrder()
    {
        var records = SparseRecordsByList();
        var collection = CollectionHolding(records);
        uint[] expected =
        [
            .. ReflectedRecordListProperties().Where(static property => property.Name != NullListName)
                .SelectMany(property => records[property.Name].Select(static record => record.FormId))
        ];

        var visited = new List<uint>();
        foreach (var recordList in RecordCollectionRecordLists.All)
        {
            recordList.ForEachFormId(collection, visited.Add);
        }

        Assert.Equal(RecordsPerList * (FormerRecordLists.Length - 1), expected.Length);
        Assert.Equal(expected, visited);
        Assert.True(FormerCompleteLoop(collection).SetEquals(visited),
            "The visited FormIDs differ from the set the former Complete loop collected.");
    }

    /// <summary>
    ///     Frozen copy of the list loop of <see cref="LoadOrderSession.RemoveUnusableRecords" /> before plan group L
    ///     (LoadOrderSession.cs base 2af47e8a). It pins pre-change behavior: never edit it to follow production.
    /// </summary>
    private static void FormerRemoveUnusableRecordsLoop(RecordCollection records, HashSet<uint> excluded)
    {
        foreach (var property in typeof(RecordCollection).GetProperties())
        {
            if (!property.PropertyType.IsGenericType ||
                property.PropertyType.GetGenericTypeDefinition() != typeof(List<>) ||
                property.GetValue(records) is not IList list)
            {
                continue;
            }
            var idProperty = property.PropertyType.GetGenericArguments()[0].GetProperty("FormId");
            if (idProperty?.PropertyType != typeof(uint)) { continue; }
            for (var i = list.Count - 1; i >= 0; i--)
            {
                if (idProperty.GetValue(list[i]) is uint id && excluded.Contains(id)) { list.RemoveAt(i); }
            }
        }
    }

    /// <summary>
    ///     Frozen copy of the record-list loop of <c>LoadOrderSelectionView.Append</c> before plan group L
    ///     (LoadOrderSelectionView.cs base 468d4d5f), with <c>IsWinner(id, entry.Name)</c> passed in as
    ///     <paramref name="isWinner" />. It pins pre-change behavior: never edit it to follow production.
    /// </summary>
    private static void FormerAppendLoop(RecordCollection rebased, Func<uint, bool> isWinner)
    {
        foreach (var (property, idProperty) in FormerRecordLists)
        {
            if (property.GetValue(rebased) is not IList list) { continue; }
            for (var i = list.Count - 1; i >= 0; i--)
            {
                if (idProperty.GetValue(list[i]) is not uint id || !isWinner(id))
                {
                    list.RemoveAt(i);
                }
            }
        }
    }

    /// <summary>
    ///     Frozen copy of the record-list loop of <c>LoadOrderSelectionView.Complete</c> before plan group L
    ///     (LoadOrderSelectionView.cs base 468d4d5f), collecting into a new set instead of <c>IncludedFormIds</c>. It
    ///     pins pre-change behavior: never edit it to follow production.
    /// </summary>
    private static HashSet<uint> FormerCompleteLoop(RecordCollection records)
    {
        var included = new HashSet<uint>();
        foreach (var (property, idProperty) in FormerRecordLists)
        {
            if (property.GetValue(records) is not IList list) { continue; }
            foreach (var item in list)
            {
                if (idProperty.GetValue(item) is uint id) { included.Add(id); }
            }
        }

        return included;
    }

    /// <summary>
    ///     Builds <see cref="RecordsPerList" /> sparse records for every list, with distinct FormIDs counting up from
    ///     <see cref="FirstFormId" />, and checks that each record carries the FormID it was given.
    /// </summary>
    private static Dictionary<string, (object Instance, uint FormId)[]> SparseRecordsByList()
    {
        var records = new Dictionary<string, (object Instance, uint FormId)[]>(StringComparer.Ordinal);
        var formId = FirstFormId;
        foreach (var (property, idProperty) in FormerRecordLists)
        {
            var recordType = property.PropertyType.GetGenericArguments()[0];
            var items = new (object Instance, uint FormId)[RecordsPerList];
            for (var i = 0; i < items.Length; i++)
            {
                var instance = EsmModelGraphPopulator.CreateSparse(recordType, formId);
                Assert.Equal(formId, Assert.IsType<uint>(idProperty.GetValue(instance)));
                items[i] = (instance, formId);
                formId++;
            }

            records.Add(property.Name, items);
        }

        return records;
    }

    /// <summary>
    ///     A collection whose every record list holds new list instances of the given records, except
    ///     <see cref="NullListName" />, which is null.
    /// </summary>
    private static RecordCollection CollectionHolding(Dictionary<string, (object Instance, uint FormId)[]> records)
    {
        var collection = new RecordCollection();
        foreach (var (property, _) in FormerRecordLists)
        {
            IList? list = null;
            if (property.Name != NullListName)
            {
                list = Assert.IsAssignableFrom<IList>(Activator.CreateInstance(property.PropertyType));
                foreach (var record in records[property.Name])
                {
                    list.Add(record.Instance);
                }
            }

            property.SetValue(collection, list);
        }

        return collection;
    }

    /// <summary>
    ///     Every list of <paramref name="current" /> holds the same instances, in the same order, as in
    ///     <paramref name="former" />; a list the former loop left null is null in both.
    /// </summary>
    private static void AssertSameLists(RecordCollection former, RecordCollection current)
    {
        foreach (var (property, _) in FormerRecordLists)
        {
            var formerList = (IList?)property.GetValue(former);
            var currentList = (IList?)property.GetValue(current);
            if (formerList is null)
            {
                Assert.True(currentList is null, $"{property.Name}: the former loop left the list null.");
                continue;
            }

            Assert.NotNull(currentList);
            Assert.True(formerList.Count == currentList.Count,
                $"{property.Name}: {currentList.Count} records survive, the former loop kept {formerList.Count}.");
            for (var i = 0; i < formerList.Count; i++)
            {
                Assert.True(ReferenceEquals(formerList[i], currentList[i]),
                    $"{property.Name}[{i}] is not the record the former loop kept there.");
            }
        }
    }

    /// <summary>
    ///     Every non-null list of <paramref name="collection" /> holds exactly the records at <paramref name="kept" />
    ///     positions of its original three, in order; the null list stays null.
    /// </summary>
    private static void AssertSurvivors(RecordCollection collection,
        Dictionary<string, (object Instance, uint FormId)[]> records, int[] kept)
    {
        foreach (var (property, _) in FormerRecordLists)
        {
            var list = (IList?)property.GetValue(collection);
            if (property.Name == NullListName)
            {
                Assert.Null(list);
                continue;
            }

            Assert.NotNull(list);
            Assert.True(list.Count == kept.Length,
                $"{property.Name}: {list.Count} records survive, {kept.Length} expected.");
            for (var i = 0; i < kept.Length; i++)
            {
                Assert.True(ReferenceEquals(records[property.Name][kept[i]].Instance, list[i]),
                    $"{property.Name}[{i}] is not original record {kept[i]}.");
            }
        }
    }

    /// <summary>Lists the accessors whose list is not the instance held by the property they are named for.</summary>
    private static List<string> FindMisreadAccessors(IEnumerable<RecordListAccessor> accessors,
        RecordCollection collection)
    {
        var misread = new List<string>();
        foreach (var accessor in accessors)
        {
            var property = typeof(RecordCollection).GetProperty(accessor.Name);
            if (property is null || !ReferenceEquals(property.GetValue(collection), accessor.List(collection)))
            {
                misread.Add(accessor.Name);
            }
        }

        return misread;
    }

    /// <summary>
    ///     Null when <paramref name="generated" /> equals <paramref name="expected" />; otherwise the missing and extra
    ///     names, the first differing position and how to regenerate the table.
    /// </summary>
    private static string? DescribeDifference(string[] expected, string[] generated)
    {
        if (expected.SequenceEqual(generated, StringComparer.Ordinal))
        {
            return null;
        }

        var index = 0;
        while (index < expected.Length && index < generated.Length
               && string.Equals(expected[index], generated[index], StringComparison.Ordinal))
        {
            index++;
        }

        return string.Join(Environment.NewLine,
            "RecordCollectionRecordLists.All does not match the record lists of RecordCollection.",
            $"  missing: {JoinNames(expected.Except(generated, StringComparer.Ordinal))}",
            $"  extra: {JoinNames(generated.Except(expected, StringComparer.Ordinal))}",
            $"  first difference at index {index}: expected {NameAt(expected, index)}, "
            + $"generated {NameAt(generated, index)}",
            $"  Run {nameof(RecordCollectionRecordListsGeneratorTool)}, then copy "
            + $"{RecordCollectionRecordListsGeneratorTool.OutputRelativePath} over "
            + $"{RecordCollectionRecordListsGeneratorTool.TableRelativePath}.");
    }

    private static string JoinNames(IEnumerable<string> names)
    {
        var joined = string.Join(", ", names);
        return joined.Length == 0 ? "none" : joined;
    }

    private static string NameAt(string[] names, int index)
    {
        return index < names.Length ? names[index] : "(end of list)";
    }
}
