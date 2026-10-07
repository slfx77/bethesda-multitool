using System.Runtime.CompilerServices;
using BethesdaMultitool.Core.Formats.Esm;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Character;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Item;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.Models.World;
using BethesdaMultitool.Core.Formats.Esm.Plugin.AssetPacking;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Decoding;
using BethesdaMultitool.Core.Formats.Esm.Reporting;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.Plugin.AssetPacking;

/// <summary>
///     The asset-path collector reads ESM models through <see cref="IReflectedEsmModel" /> and walks every other shape of
///     the record graph by type, so the trimmed CLI keeps what it reads. These hold it to the frozen reflection walker it
///     replaced (<see cref="AssetPathCollectorReflectionOracle" />), every run with a request catalog: the same paths in
///     the same insertion order, the same request evidence, and the same source references (owner object, declaring
///     type, property name, raw and normalized path). They also pin the two deliberate changes: an element of an
///     unknown shape and an unmarked value of the model namespace now throw, where reflection walked them.
/// </summary>
public sealed class AssetPathCollectorParityTests
{
    /// <summary>The record source path both walkers stamp on their evidence.</summary>
    private const string SourcePath = "parity-source.esp";

    /// <summary>The basis of the evidence the collector's morph-sibling pass adds after the record walk.</summary>
    private const string MorphSiblingBasis = "morph-companion-candidate";

    private static readonly string[] MorphSiblingExtensions = [".egm", ".egt", ".tri"];
    private static readonly byte[] SoundBytes = [1, 2, 3, 4];
    private static readonly byte[] OtherSoundBytes = [5, 6, 7, 8];
    private static readonly byte[] DestructionBytes = [9, 10];
    private static readonly byte[] StageBytes = [11, 12, 13];

    /// <summary>
    ///     Over a collection that holds an instance of every model type the collector can reach (the populator's
    ///     coverage is pinned by <c>EsmModelGraphPopulatorTests</c>), <c>Collect</c> returns the reflection walker's
    ///     paths in the same order and records the same evidence.
    /// </summary>
    [Fact]
    public void Collect_MatchesTheFrozenReflectionWalker_OnEveryModelType()
    {
        var run = Run(EsmModelGraphPopulator.PopulateCollection(3));

        AssertNoDifferences([.. run.PathDifferences(), .. run.EvidenceDifferences()]);

        // The populated graph names no FaceGen mesh, so the sibling pass adds nothing after the record walk.
        Assert.Equal(run.ExpectedPaths.Count, run.ActualPaths.Count);
        var evidence = run.ExpectedRequests.Snapshot().SelectMany(static request => request.Evidence).ToList();
        // A record field at depth 0, credited to its record.
        Assert.Contains(evidence, static reason => reason.Basis == "record-field"
                                                   && reason.OwnerType == nameof(WeaponRecord)
                                                   && reason.Field == nameof(WeaponRecord.ModelPath)
                                                   && reason.OwnerFormId is not null
                                                   && reason.SourcePath == SourcePath);
        // A dictionary row of the collection: a model below a key/value pair, with no owning record.
        Assert.Contains(evidence, static reason => reason.OwnerFormId is null && reason.Field is { } fieldPath
            && fieldPath.StartsWith("Value.Stages[", StringComparison.Ordinal));
        // A model in an open object slot of a record, credited to that record.
        Assert.Contains(evidence, static reason => reason.OwnerType == nameof(GenericEsmRecord)
                                                   && reason.Field is { } fieldPath
                                                   && fieldPath.StartsWith("Fields[", StringComparison.Ordinal)
                                                   && fieldPath.EndsWith("].Value.Stages[0].ReplacementModel",
                                                       StringComparison.Ordinal));
    }

    /// <summary>
    ///     Over the same kind of collection, <c>CollectRecordSources</c> returns the reflection walker's references in
    ///     the same order: the same owner object, declaring type, property name, raw path and normalized path.
    /// </summary>
    [Fact]
    public void CollectRecordSources_MatchesTheFrozenReflectionWalker()
    {
        var run = Run(EsmModelGraphPopulator.PopulateCollection(4));

        AssertNoDifferences(run.ReferenceDifferences());
        Assert.Contains(run.ExpectedSources, static reference => reference.Owner is WeaponRecord
                                                                 && reference.Property.Name
                                                                 == nameof(WeaponRecord.ModelPath));
        Assert.Contains(run.ExpectedSources, static reference => reference.Owner is DestructionStage
                                                                 && reference.Property.Name
                                                                 == nameof(DestructionStage.ReplacementModel));
    }

    /// <summary>
    ///     The open object slots: a record whose fields hold every producer shape and a list holding a dictionary, an
    ///     array, a null and a model, and whose decoded-tree nodes hold every producer shape as their raw value, is
    ///     walked exactly as reflection walked it, down to depth 3 and not past it.
    /// </summary>
    [Fact]
    public void ObjectSlots_WalkEveryProducedShapeLikeTheReflectionWalker()
    {
        var populated = (GenericEsmRecord)EsmModelGraphPopulator.Create(typeof(GenericEsmRecord), 5);
        var fields = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var (key, value) in populated.Fields)
        {
            fields.Add(key, value);
        }

        var shapes = fields.Values.ToList();
        var destructionSlot = shapes.FindIndex(static shape => shape is DestructionData);
        var listSlot = fields.Count;
        fields.Add("LIST", new List<object?>
        {
            new Dictionary<string, object?>
            {
                ["Stage"] = Stage("slots\\dictionary\\stage.nif"),
                ["Deep"] = Destruction("slots\\deep\\dictionary.nif")
            },
            new object?[] { Stage("slots\\array\\stage.nif"), null, "slots\\array\\text.nif", 7 },
            null,
            Destruction("slots\\list\\destruction.nif")
        });
        var record = populated with
        {
            Fields = fields,
            DecodedTree =
            [
                .. shapes.Select(static (shape, index) => new DecodedNode { Label = $"Slot{index}", RawValue = shape })
            ]
        };

        var run = Run(new RecordCollection { GenericRecords = [record] });

        AssertNoDifferences(run.Differences());
        Assert.Equal(EsmModelGraphPopulator.OpenSlotShapeCount, shapes.Count);
        Assert.True(destructionSlot >= 0, "The populated fields hold no destruction block.");
        var walkedFields = run.ExpectedRequests.Snapshot()
            .SelectMany(static request => request.Evidence)
            .Select(static reason => reason.Field)
            .OfType<string>()
            .ToList();
        // A model in a dictionary value and in an object-typed property, each reached at depth 3.
        Assert.Contains($"Fields[{destructionSlot}].Value.Stages[0].ReplacementModel", walkedFields);
        Assert.Contains($"DecodedTree[{destructionSlot}].RawValue.Stages[0].ReplacementModel", walkedFields);
        // A dictionary, an array and a model as list items.
        Assert.Contains($"Fields[{listSlot}].Value[0].Values[0].ReplacementModel", walkedFields);
        Assert.Contains($"Fields[{listSlot}].Value[1].SyncRoot[0].ReplacementModel", walkedFields);
        Assert.Contains($"Fields[{listSlot}].Value[3].Stages[0].ReplacementModel", walkedFields);
        // The stage below the dictionary's destruction block sits at depth 4: neither walker reads it.
        var deep = AssetPathRules.TryNormalizeRequestPath("slots\\deep\\dictionary.nif");
        Assert.NotNull(deep);
        Assert.DoesNotContain(deep, run.ExpectedPaths);
        Assert.DoesNotContain(deep, run.ActualPaths);
    }

    /// <summary>
    ///     A creature's raw subrecord lists hold <c>KeyValuePair&lt;string, byte[]&gt;</c> elements, which are walked
    ///     as reflection walked them (Key, then Value, yielding nothing) rather than refused. Control: a list of any
    ///     other key/value pair in an open slot is refused, where reflection read its Key and Value and moved on.
    /// </summary>
    [Fact]
    public void ListOriginKeyValuePairs_WalkLikeTheReflectionWalker()
    {
        var creature = new CreatureRecord
        {
            FormId = 0x00A00010,
            EditorId = "ParityCreature",
            ModelPath = "creatures\\parity\\creature.nif",
            SoundDefinitionsRaw =
            [
                new KeyValuePair<string, byte[]>("CSDT", SoundBytes),
                new KeyValuePair<string, byte[]>("CSDI", OtherSoundBytes)
            ],
            DestructionDataRaw =
            [
                new KeyValuePair<string, byte[]>("DEST", DestructionBytes),
                new KeyValuePair<string, byte[]>("DSTD", StageBytes)
            ]
        };

        var run = Run(new RecordCollection { Creatures = [creature] });

        AssertNoDifferences(run.Differences());
        Assert.Equal("meshes\\creatures\\parity\\creature.nif", Assert.Single(run.ExpectedPaths));

        var refused = new RecordCollection
        {
            GenericRecords =
            [
                new GenericEsmRecord
                {
                    FormId = 0x00A00011,
                    RecordType = "MSTT",
                    Fields = new Dictionary<string, object?>
                    {
                        ["PAIR"] = new List<KeyValuePair<string, string>> { new("Key", "meshes\\parity\\pair.nif") }
                    }
                }
            ]
        };

        Assert.Empty(AssetPathCollectorReflectionOracle.CollectRecordSources(refused));
        var exception = Assert.Throws<InvalidOperationException>(() =>
            AssetPathCollector.CollectRecordSources(refused));
        Assert.Contains(typeof(KeyValuePair<string, string>).FullName!, exception.Message, StringComparison.Ordinal);
        Assert.Contains("'Fields[0].Value[0]'", exception.Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     A record-list element that is a string or a primitive yields nothing in either walker. Reflection found
    ///     neither a <c>FormId</c> nor a path on one (a string's readable properties are its integer <c>Length</c> and
    ///     its indexer, which throws without an index; a primitive has no public instance property), and the collector
    ///     passes over it, as it does inside an enumerable field. Around a creature, the same elements leave its walk,
    ///     owner and evidence unchanged. Control: a URI in the same place is still refused, where reflection collected
    ///     a path from it, so the row walk passes over nothing wider than strings and primitives.
    /// </summary>
    [Fact]
    public void RowStringAndPrimitiveElements_YieldNothingLikeTheReflectionWalker()
    {
        object?[] leaves =
        [
            "meshes\\parity\\row\\string.nif", 7, 7u, -7L, (byte)7, 'n', true, 2.5, 2.5f, (nint)7, null
        ];
        foreach (var leaf in leaves)
        {
            var single = RunRow([leaf]);

            AssertNoDifferences(single.Differences());
            Assert.Empty(single.ExpectedPaths);
            Assert.Empty(single.ActualPaths);
            Assert.Empty(single.ActualRequests.Snapshot());
            Assert.Empty(single.ActualSources);
        }

        var creature = new CreatureRecord
        {
            FormId = 0x00A00040,
            EditorId = "ParityRowCreature",
            ModelPath = "creatures\\parity\\row.nif"
        };
        var mixed = RunRow([.. leaves, creature, .. leaves]);

        AssertNoDifferences(mixed.Differences());
        Assert.Equal("meshes\\creatures\\parity\\row.nif", Assert.Single(mixed.ActualPaths));
        Assert.Contains(mixed.ActualRequests.Snapshot().SelectMany(static request => request.Evidence),
            static reason => reason.OwnerType == nameof(CreatureRecord)
                             && reason.OwnerFormId == 0x00A00040u
                             && reason.Field == nameof(CreatureRecord.ModelPath)
                             && reason.SourcePath == SourcePath);
        Assert.Contains(mixed.ActualSources, reference => ReferenceEquals(reference.Owner, creature)
                                                          && reference.Property.Name
                                                          == nameof(CreatureRecord.ModelPath));

        var uri = new UriBuilder(Uri.UriSchemeHttps, "example.invalid") { Path = "meshes/unknown/row.nif" }.Uri;
        object[] uriRow = [uri];
        var oracleSources = new List<AssetPathReference>();
        AssetPathCollectorReflectionOracle.ScanRow(uriRow, new HashSet<string>(StringComparer.OrdinalIgnoreCase),
            oracleSources, null, null);
        Assert.Contains(oracleSources, reference => ReferenceEquals(reference.Owner, uri)
                                                    && reference.Property.Name == nameof(Uri.AbsolutePath)
                                                    && reference.NormalizedPath == "meshes\\unknown\\row.nif");

        var exception = Assert.Throws<InvalidOperationException>(() => AssetPathCollector.ScanRow(uriRow,
            new HashSet<string>(StringComparer.OrdinalIgnoreCase), new List<AssetPathReference>(), null, null));
        Assert.Contains(typeof(Uri).FullName!, exception.Message, StringComparison.Ordinal);
        Assert.Contains("a record list element", exception.Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     An element of a shape the collector has no arm for throws, naming its type and field. Reflection walked it
    ///     instead and, here, collected a path from <see cref="Uri.AbsolutePath" /> that no record field holds.
    /// </summary>
    [Fact]
    public void UnknownElementShape_FailsLoudly()
    {
        var uri = new UriBuilder(Uri.UriSchemeHttps, "example.invalid") { Path = "meshes/unknown/uri.nif" }.Uri;
        var records = new RecordCollection
        {
            GenericRecords =
            [
                new GenericEsmRecord
                {
                    FormId = 0x00A00020,
                    RecordType = "MSTT",
                    Fields = new Dictionary<string, object?> { ["URIS"] = new List<object> { uri } }
                }
            ]
        };

        var oracle = AssetPathCollectorReflectionOracle.CollectRecordSources(records);
        Assert.Contains(oracle, reference => ReferenceEquals(reference.Owner, uri)
                                             && reference.Property.Name == nameof(Uri.AbsolutePath)
                                             && reference.NormalizedPath == "meshes\\unknown\\uri.nif");

        var exception = Assert.Throws<InvalidOperationException>(() =>
            AssetPathCollector.CollectRecordSources(records));
        Assert.Contains(typeof(Uri).FullName!, exception.Message, StringComparison.Ordinal);
        Assert.Contains("'Fields[0].Value[0]'", exception.Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     A value of the model namespace that does not implement the marker (here a real compiler-generated iterator
    ///     of <see cref="LandTextureLayer" />, which no model stores today) throws with the marker's name, its type and
    ///     its field. Reflection found no public property on it and walked past.
    /// </summary>
    [Fact]
    public void UnmarkedModelsNamespaceElement_FailsLoudly()
    {
        var layer = new LandTextureLayer
        {
            Kind = LandTextureLayerKind.Alpha,
            BlendGridEdge = 33,
            BlendEntries = [new LandTextureBlendEntry(0, 0, 0, 0.5f), new LandTextureBlendEntry(2, 0, 0, 0.25f)]
        };
        var iterator = layer.EnumerateVtxt17Entries();
        var iteratorType = iterator.GetType();
        Assert.Equal(typeof(LandTextureLayer).Namespace, iteratorType.Namespace);
        Assert.True(iteratorType.IsDefined(typeof(CompilerGeneratedAttribute), false),
            $"{iteratorType.FullName} is not compiler-generated.");
        Assert.False(typeof(IReflectedEsmModel).IsAssignableFrom(iteratorType));
        var records = new RecordCollection
        {
            GenericRecords =
            [
                new GenericEsmRecord
                {
                    FormId = 0x00A00030,
                    RecordType = "MSTT",
                    Fields = new Dictionary<string, object?> { ["ITER"] = new List<object?> { iterator } }
                }
            ]
        };

        Assert.Empty(AssetPathCollectorReflectionOracle.CollectRecordSources(records));
        var exception = Assert.Throws<InvalidOperationException>(() =>
            AssetPathCollector.CollectRecordSources(records));
        Assert.Contains(iteratorType.FullName!, exception.Message, StringComparison.Ordinal);
        Assert.Contains("'Fields[0].Value[0]'", exception.Message, StringComparison.Ordinal);
        Assert.Contains(nameof(IReflectedEsmModel), exception.Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Runs both walkers over <paramref name="records" />: the frozen reflection walker and the collector, each
    ///     through <c>Collect</c> (with a request catalog of its own) and through <c>CollectRecordSources</c>.
    /// </summary>
    /// <param name="records">The collection both walkers read.</param>
    /// <returns>Both walkers' outputs.</returns>
    internal static ParityRun Run(RecordCollection records)
    {
        ArgumentNullException.ThrowIfNull(records);
        var expectedRequests = new AssetRequestCatalog();
        var actualRequests = new AssetRequestCatalog();
        var expectedPaths = AssetPathCollectorReflectionOracle.Collect(records, expectedRequests, SourcePath).ToList();
        var actualPaths = AssetPathCollector
            .Collect(records, null, NullConversionProgressSink.Instance, actualRequests, SourcePath)
            .ToList();
        return new ParityRun(expectedPaths, actualPaths, expectedRequests, actualRequests,
            AssetPathCollectorReflectionOracle.CollectRecordSources(records),
            [.. AssetPathCollector.CollectRecordSources(records)]);
    }

    /// <summary>
    ///     Runs both walkers' row walk over <paramref name="row" />, read as one record list of the collection: once
    ///     with a request catalog and no source references, as <c>Collect</c> walks a row, and once collecting source
    ///     references with no catalog, as <c>CollectRecordSources</c> does.
    /// </summary>
    /// <param name="row">The row both walkers read.</param>
    /// <returns>Both walkers' outputs.</returns>
    private static ParityRun RunRow(object?[] row)
    {
        var expectedRequests = new AssetRequestCatalog();
        var actualRequests = new AssetRequestCatalog();
        var expectedPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var actualPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        AssetPathCollectorReflectionOracle.ScanRow(row, expectedPaths, null, expectedRequests, SourcePath);
        AssetPathCollector.ScanRow(row, actualPaths, null, actualRequests, SourcePath);

        var expectedSources = new List<AssetPathReference>();
        var actualSources = new List<AssetPathReference>();
        AssetPathCollectorReflectionOracle.ScanRow(row, new HashSet<string>(StringComparer.OrdinalIgnoreCase),
            expectedSources, null, null);
        AssetPathCollector.ScanRow(row, new HashSet<string>(StringComparer.OrdinalIgnoreCase), actualSources, null,
            null);
        return new ParityRun([.. expectedPaths], [.. actualPaths], expectedRequests, actualRequests, expectedSources,
            actualSources);
    }

    /// <summary>Fails with every listed difference from the frozen reflection walker.</summary>
    /// <param name="differences">The differences a <see cref="ParityRun" /> reported.</param>
    internal static void AssertNoDifferences(List<string> differences)
    {
        Assert.True(differences.Count == 0,
            $"{differences.Count} difference(s) from the frozen reflection walker:{Environment.NewLine}  "
            + string.Join($"{Environment.NewLine}  ", differences));
    }

    private static DestructionStage Stage(string replacementModel)
    {
        return new DestructionStage(50, 1, 0, 0, 0x00A00100u, 0x00A00101u, 2, replacementModel);
    }

    private static DestructionData Destruction(string replacementModel)
    {
        return new DestructionData(100, 0, [Stage(replacementModel)]);
    }

    /// <summary>The outputs of both walkers over one record collection.</summary>
    /// <param name="ExpectedPaths">The reflection walker's paths, in insertion order.</param>
    /// <param name="ActualPaths">The collector's <c>Collect</c> paths, in insertion order.</param>
    /// <param name="ExpectedRequests">The evidence the reflection walker recorded.</param>
    /// <param name="ActualRequests">The evidence the collector's <c>Collect</c> recorded.</param>
    /// <param name="ExpectedSources">The reflection walker's source references.</param>
    /// <param name="ActualSources">The collector's <c>CollectRecordSources</c> references.</param>
    internal sealed record ParityRun(
        List<string> ExpectedPaths,
        List<string> ActualPaths,
        AssetRequestCatalog ExpectedRequests,
        AssetRequestCatalog ActualRequests,
        List<AssetPathReference> ExpectedSources,
        List<AssetPathReference> ActualSources)
    {
        /// <summary>Every difference between the two walkers' outputs.</summary>
        /// <returns>One line per difference; empty when the walkers agree.</returns>
        internal List<string> Differences()
        {
            return [.. PathDifferences(), .. EvidenceDifferences(), .. ReferenceDifferences()];
        }

        /// <summary>
        ///     The collector's paths must start with the reflection walker's, in the same order; anything after them
        ///     must be a morph sibling the collector derived from a walked mesh.
        /// </summary>
        /// <returns>One line per difference.</returns>
        internal List<string> PathDifferences()
        {
            var differences = new List<string>();
            AddFirstDifference("paths", ExpectedPaths, [.. ActualPaths.Take(ExpectedPaths.Count)], differences);
            var walked = ExpectedPaths.ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var extra in ActualPaths.Skip(ExpectedPaths.Count))
            {
                if (!IsDerivedSibling(extra, walked))
                {
                    differences.Add($"paths: {extra} follows the record walk but is not a morph sibling of a "
                                    + "walked mesh");
                }
            }

            return differences;
        }

        /// <summary>The evidence must agree line for line, morph-sibling evidence aside.</summary>
        /// <returns>One line per difference.</returns>
        internal List<string> EvidenceDifferences()
        {
            var differences = new List<string>();
            AddFirstDifference("evidence", RenderEvidence(ExpectedRequests), RenderEvidence(ActualRequests),
                differences);
            return differences;
        }

        /// <summary>The references must agree one for one, in order.</summary>
        /// <returns>One line per difference.</returns>
        internal List<string> ReferenceDifferences()
        {
            var differences = new List<string>();
            var common = Math.Min(ExpectedSources.Count, ActualSources.Count);
            for (var index = 0; index < common; index++)
            {
                if (!SameReference(ExpectedSources[index], ActualSources[index]))
                {
                    differences.Add($"references[{index}]: expected {Describe(ExpectedSources[index])}, actual "
                                    + Describe(ActualSources[index]));
                    break;
                }
            }

            if (ExpectedSources.Count != ActualSources.Count)
            {
                differences.Add($"references: expected {ExpectedSources.Count}, actual {ActualSources.Count}");
            }

            return differences;
        }

        /// <summary>
        ///     Adds the first position at which two sequences differ, or their lengths when one is a prefix of the other.
        /// </summary>
        private static void AddFirstDifference(string what, List<string> expected, List<string> actual,
            List<string> differences)
        {
            var common = Math.Min(expected.Count, actual.Count);
            for (var index = 0; index < common; index++)
            {
                if (!string.Equals(expected[index], actual[index], StringComparison.Ordinal))
                {
                    differences.Add($"{what}[{index}]: expected {expected[index]}, actual {actual[index]}");
                    return;
                }
            }

            if (expected.Count != actual.Count)
            {
                differences.Add($"{what}: expected {expected.Count} entries, actual {actual.Count}");
            }
        }

        /// <summary>
        ///     One line per piece of evidence, in the catalog's own order, leaving out what the morph-sibling pass derives
        ///     after the record walk (the reflection walker has no such pass).
        /// </summary>
        private static List<string> RenderEvidence(AssetRequestCatalog catalog)
        {
            var lines = new List<string>();
            foreach (var request in catalog.Snapshot())
            {
                foreach (var reason in request.Evidence)
                {
                    if (!string.Equals(reason.Basis, MorphSiblingBasis, StringComparison.Ordinal))
                    {
                        lines.Add($"{request.Path} <- {reason}");
                    }
                }
            }

            return lines;
        }

        /// <summary>True for a morph sibling (<c>.egm</c>, <c>.egt</c>, <c>.tri</c>) of a mesh the record walk found.</summary>
        private static bool IsDerivedSibling(string path, HashSet<string> walked)
        {
            return Array.Exists(MorphSiblingExtensions,
                       extension => path.EndsWith(extension, StringComparison.OrdinalIgnoreCase))
                   && walked.Contains(path[..^4] + ".nif");
        }

        /// <summary>
        ///     Two references agree when they name the same owner (the same object; the same value for a boxed struct),
        ///     the same property (declaring type, reflected type, name) and the same raw and normalized path.
        /// </summary>
        private static bool SameReference(AssetPathReference expected, AssetPathReference actual)
        {
            var ownerType = expected.Owner.GetType();
            var sameOwner = ownerType == actual.Owner.GetType()
                            && (ownerType.IsValueType
                                ? expected.Owner.Equals(actual.Owner)
                                : ReferenceEquals(expected.Owner, actual.Owner));
            return sameOwner
                   && expected.Property.DeclaringType == actual.Property.DeclaringType
                   && expected.Property.ReflectedType == actual.Property.ReflectedType
                   && string.Equals(expected.Property.Name, actual.Property.Name, StringComparison.Ordinal)
                   && string.Equals(expected.OriginalRawPath, actual.OriginalRawPath, StringComparison.Ordinal)
                   && string.Equals(expected.NormalizedPath, actual.NormalizedPath, StringComparison.Ordinal);
        }

        private static string Describe(AssetPathReference reference)
        {
            return $"{reference.Owner.GetType().FullName}.{reference.Property.Name} = {reference.OriginalRawPath} "
                   + $"({reference.NormalizedPath})";
        }
    }
}
