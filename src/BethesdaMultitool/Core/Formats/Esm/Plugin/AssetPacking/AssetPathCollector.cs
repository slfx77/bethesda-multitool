using System.Collections;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.Reporting;

namespace BethesdaMultitool.Core.Formats.Esm.Plugin.AssetPacking;

/// <summary>
///     Walks a <see cref="RecordCollection" /> and a raw DMP file to gather
///     explicit paths, observed strings, and derived candidates for asset packing.
///     A collected path alone does not establish a runtime requirement.
///     Output paths are normalized to lowercase + backslash separators, with no
///     leading separator and no "Data\" prefix. This matches BSA-internal convention.
/// </summary>
internal static class AssetPathCollector
{
    /// <summary>The namespace prefix of the ESM record model; a value of a type under it is descended into.</summary>
    private const string ModelsNamespace = "BethesdaMultitool.Core.Formats.Esm.Models";

    /// <summary>The deepest level the record walk reads; anything deeper is never looked at.</summary>
    private const int MaxRecordDepth = 3;

    private static readonly string[] MorphSiblingExtensions = [".egm", ".egt", ".tri"];

    /// <summary>
    ///     The value-tuple generic definitions, one per arity. A value tuple exposes fields, not properties, so the
    ///     record walk has nothing to read on one.
    /// </summary>
    private static readonly Type[] ValueTupleDefinitions =
    [
        typeof(ValueTuple<>), typeof(ValueTuple<,>), typeof(ValueTuple<,,>), typeof(ValueTuple<,,,>),
        typeof(ValueTuple<,,,,>), typeof(ValueTuple<,,,,,>), typeof(ValueTuple<,,,,,,>),
        typeof(ValueTuple<,,,,,,,>)
    ];

    /// <summary>
    ///     Collect every asset path referenced by the converted plugin's record collection
    ///     and (optionally) the raw bytes of the source DMP.
    /// </summary>
    public static HashSet<string> Collect(
        RecordCollection records,
        string? dmpFilePath,
        IConversionProgressSink sink,
        AssetRequestCatalog? requests = null,
        string? recordSourcePath = null)
    {
        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        var beforeRecords = paths.Count;
        ScanRecords(records, paths, null, requests, recordSourcePath);
        sink.Info("AssetCollect", $"ESP records contributed {paths.Count - beforeRecords} unique asset paths");

        if (dmpFilePath is not null && File.Exists(dmpFilePath))
        {
            var beforeDmp = paths.Count;
            var observed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            ScanDmpFile(dmpFilePath, observed);
            foreach (var path in observed)
            {
                paths.Add(path);
                requests?.Add(path, new AssetRequestEvidence("dump-string", SourcePath: dmpFilePath));
            }
            sink.Info("AssetCollect",
                $"DMP string scan contributed {paths.Count - beforeDmp} additional asset paths");
        }

        var beforeSiblings = paths.Count;
        DeriveNifSiblings(paths, requests);
        sink.Info("AssetCollect",
            $"NIF sibling derivation added {paths.Count - beforeSiblings} EGM/EGT/TRI paths");

        return paths;
    }

    /// <summary>
    ///     Record-only collection that also returns the source-object + property for each
    ///     path discovered. Used by <see cref="AssetPathRewriter" /> to mutate the original
    ///     field when fuzzy resolution decides to remap to a differently-named asset.
    ///     DMP raw-byte scanning is skipped here because DMP-derived paths have no
    ///     record/property anchor — they can't be rewritten.
    /// </summary>
    internal static IReadOnlyList<AssetPathReference> CollectRecordSources(RecordCollection records)
    {
        var sources = new List<AssetPathReference>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        ScanRecords(records, seen, sources);
        return sources;
    }

    // ====================================================================================
    // Record scanning (ESM models through IReflectedEsmModel; every other shape by type)
    // ====================================================================================

    /// <summary>
    ///     Walks every public list property on the RecordCollection. For each record in each
    ///     list, scans the record's path-shaped string properties for values that look like
    ///     asset paths (have a known extension). When <paramref name="sources" /> is non-null,
    ///     each path is also recorded as an <see cref="AssetPathReference" /> so a later
    ///     pass can mutate the originating record field.
    ///     <para>
    ///         The rows are listed from the statically known <see cref="RecordCollection" /> type, and each row is
    ///         walked by <see cref="ScanRow" />.
    ///     </para>
    /// </summary>
    private static void ScanRecords(
        RecordCollection records,
        HashSet<string> paths,
        List<AssetPathReference>? sources,
        AssetRequestCatalog? requests = null,
        string? recordSourcePath = null)
    {
        // 1) Explicit dictionary: FormID → model path. Cheapest collection pass.
        //    These paths can't be source-tracked (the dictionary is a projection, not the
        //    canonical owner) — for rewrite purposes the record fields are scanned below.
        foreach (var (formId, modelPath) in records.ModelPathIndex)
        {
            if (TryAddPath(modelPath, paths))
                requests?.Add(TryNormalizeRequestPath(modelPath)!, new AssetRequestEvidence(
                    "model-index-projection", formId, Field: "ModelPathIndex", SourcePath: recordSourcePath));
        }

        // 2) Every IEnumerable property on RecordCollection. Skip dictionaries and primitives.
        //    For each enumerated record, scan its path-like string properties.
        foreach (var collectionProp in typeof(RecordCollection).GetProperties(
                     BindingFlags.Public | BindingFlags.Instance))
        {
            if (!typeof(IEnumerable).IsAssignableFrom(collectionProp.PropertyType) ||
                collectionProp.PropertyType == typeof(string))
            {
                continue;
            }

            // Skip the dictionaries — already handled above (ModelPathIndex) or not relevant.
            if (collectionProp.PropertyType.IsGenericType &&
                collectionProp.PropertyType.GetGenericTypeDefinition() == typeof(Dictionary<,>))
            {
                continue;
            }

            var enumerable = collectionProp.GetValue(records) as IEnumerable;
            if (enumerable is null)
            {
                continue;
            }

            ScanRow(enumerable, paths, sources, requests, recordSourcePath);
        }
    }

    /// <summary>
    ///     Walks one row of the record collection at depth 0, with no owning record. A dictionary row (the
    ///     collection's <see cref="IReadOnlyDictionary{TKey,TValue}" /> side indexes) is walked entry by entry as a
    ///     key/value pair, which is what reading each boxed <see cref="KeyValuePair{TKey,TValue}" /> by reflection
    ///     did. Any other row hands each element to <see cref="ScanRecordObject" />, except a null, a string or a
    ///     primitive, which yields nothing, exactly as inside an enumerable field: reflection found neither a
    ///     <c>FormId</c> nor a path on one (a string's only readable properties are its integer <c>Length</c> and its
    ///     indexer, and a primitive has no public instance property).
    ///     <para>
    ///         Internal so the parity tests can hand it a row the record collection does not declare.
    ///     </para>
    /// </summary>
    /// <param name="row">The row's value: a dictionary or another enumerable.</param>
    /// <param name="paths">The normalized paths collected so far.</param>
    /// <param name="sources">The source references collected so far, or null when none are wanted.</param>
    /// <param name="requests">The request catalog the evidence goes to, or null.</param>
    /// <param name="recordSourcePath">The source path stamped on the evidence.</param>
    internal static void ScanRow(
        IEnumerable row,
        HashSet<string> paths,
        List<AssetPathReference>? sources,
        AssetRequestCatalog? requests,
        string? recordSourcePath)
    {
        if (row is IDictionary dictionary)
        {
            foreach (DictionaryEntry entry in dictionary)
            {
                ScanPair(entry.Key, entry.Value, paths, sources, 0, requests, null, null, "", recordSourcePath);
            }

            return;
        }

        foreach (var record in row)
        {
            if (record is null or string || record.GetType().IsPrimitive)
            {
                continue;
            }

            ScanRecordObject(record, paths, sources, 0, requests, null, null, "", recordSourcePath);
        }
    }

    /// <summary>
    ///     Walks one element of a record list, of an enumerable field, or of a dictionary's keys or values.
    ///     Depth-limited to avoid pathological graphs. Every caller passes over a null, a string and a primitive
    ///     before it gets here, as reflection found nothing to walk on one.
    ///     <para>
    ///         An ESM model (<see cref="IReflectedEsmModel" />) is scanned property by property. Every other shape
    ///         the record graph holds is walked by type, exactly as reading its public properties by reflection
    ///         did: a creature's raw <c>KeyValuePair&lt;string, byte[]&gt;</c> subrecord as its <c>Key</c> then its
    ///         <c>Value</c>; a generic dictionary as the items of its <c>Keys</c> then of its <c>Values</c>; an array as
    ///         the items of <c>SyncRoot</c>, its only object-valued property; and an enum, a value tuple or a
    ///         <see cref="List{T}" /> not at all, since none exposes a property that can lead to a path. Any other
    ///         element throws, naming its type and field: skipping it could drop paths, and reading it by reflection
    ///         is what the trimmed CLI cannot do.
    ///     </para>
    /// </summary>
    private static void ScanRecordObject(
        object record,
        HashSet<string> paths,
        List<AssetPathReference>? sources,
        int depth,
        AssetRequestCatalog? requests,
        uint? ownerFormId,
        string? ownerType,
        string fieldPrefix,
        string? recordSourcePath)
    {
        if (depth > MaxRecordDepth)
        {
            return;
        }

        if (record is IReflectedEsmModel model)
        {
            ScanModel(model, paths, sources, depth, requests, ownerFormId, ownerType, fieldPrefix, recordSourcePath);
            return;
        }

        var type = record.GetType();
        if (record is KeyValuePair<string, byte[]> rawPair)
        {
            // CreatureRecord.SoundDefinitionsRaw and DestructionDataRaw: lists of raw subrecords.
            ScanPair(rawPair.Key, rawPair.Value, paths, sources, depth, requests, ownerFormId, ownerType,
                fieldPrefix, recordSourcePath);
        }
        else if (record is IDictionary dictionary && type.IsGenericType)
        {
            // A non-generic dictionary (Hashtable and the like) also exposes a public SyncRoot, which reflection
            // followed as well; none is ever stored in a record, so it falls through and is refused below.
            ScanItems(dictionary.Keys, "Keys", paths, sources, depth, requests, ownerFormId, ownerType, fieldPrefix,
                recordSourcePath);
            ScanItems(dictionary.Values, "Values", paths, sources, depth, requests, ownerFormId, ownerType,
                fieldPrefix, recordSourcePath);
        }
        else if (record is Array array)
        {
            ScanItems(array, "SyncRoot", paths, sources, depth, requests, ownerFormId, ownerType, fieldPrefix,
                recordSourcePath);
        }
        else if (!type.IsEnum && !IsValueTuple(type) && !IsGenericList(type))
        {
            throw UnwalkableValue(type, fieldPrefix);
        }
    }

    /// <summary>
    ///     Scans one ESM model through its public readable properties. The runtime type is read from this
    ///     interface-typed parameter, so both the trimmer and the trim analyzer see the public properties the
    ///     <see cref="IReflectedEsmModel" /> annotation keeps; <c>GetType()</c> on a local, cast or pattern variable
    ///     would not carry them. At depth 0 the model's own <c>FormId</c> becomes the owner every path below it is
    ///     credited to.
    /// </summary>
    private static void ScanModel(
        IReflectedEsmModel model,
        HashSet<string> paths,
        List<AssetPathReference>? sources,
        int depth,
        AssetRequestCatalog? requests,
        uint? ownerFormId,
        string? ownerType,
        string fieldPrefix,
        string? recordSourcePath)
    {
        if (depth > MaxRecordDepth)
        {
            return;
        }

        var type = model.GetType();
        if (requests is not null && depth == 0 && type.GetProperty("FormId")?.GetValue(model) is uint formId)
        {
            ownerFormId = formId;
            ownerType = type.Name;
        }
        var propertyAccessors = TypePathAccessorCache.GetOrAdd(type);

        foreach (var (prop, isPathLike) in propertyAccessors)
        {
            object? value;
            try
            {
                value = prop.GetValue(model);
            }
            catch
            {
                continue;
            }

            if (value is null)
            {
                continue;
            }

            ScanPropertyValue(model, prop, isPathLike, value, paths, sources, depth, requests, ownerFormId,
                ownerType, fieldPrefix, recordSourcePath);
        }
    }

    /// <summary>
    ///     Scans one non-null property value of a model: a path-like string is collected (and source-tracked); a
    ///     dictionary's entries are walked one level deeper as key/value pairs, which is how reflection read the boxed
    ///     pairs a dictionary enumerates; any other enumerable's path-like strings are collected and its other
    ///     non-primitive items walked one level deeper; and any other value is descended into, one level deeper,
    ///     when its type sits in the ESM model namespace.
    /// </summary>
    private static void ScanPropertyValue(
        object owner,
        PropertyInfo prop,
        bool isPathLike,
        object value,
        HashSet<string> paths,
        List<AssetPathReference>? sources,
        int depth,
        AssetRequestCatalog? requests,
        uint? ownerFormId,
        string? ownerType,
        string fieldPrefix,
        string? recordSourcePath)
    {
        switch (value)
        {
            case string s when isPathLike:
                if (TryAddPath(s, paths, FieldRootHint(owner)))
                {
                    sources?.Add(BuildReference(owner, prop, s));
                    requests?.Add(TryNormalizeRequestPath(s, FieldRootHint(owner))!, new AssetRequestEvidence(
                        "record-field", ownerFormId, ownerType, fieldPrefix + prop.Name,
                        SourcePath: recordSourcePath));
                }

                break;
            case IDictionary dictionary:
                var entryIndex = 0;
                foreach (DictionaryEntry entry in dictionary)
                {
                    ScanPair(entry.Key, entry.Value, paths, sources, depth + 1, requests, ownerFormId, ownerType,
                        $"{fieldPrefix}{prop.Name}[{entryIndex}].", recordSourcePath);
                    entryIndex++;
                }

                break;
            case IEnumerable en when prop.PropertyType != typeof(string):
                var itemIndex = -1;
                foreach (var item in en)
                {
                    itemIndex++;
                    if (item is null)
                    {
                        continue;
                    }

                    if (item is string itemStr && isPathLike)
                    {
                        // String inside an IEnumerable (e.g. List<string>): we can detect
                        // the path but can't rewrite it from the list (no settable index).
                        // Skip source-tracking but still gather it for packing.
                        if (TryAddPath(itemStr, paths, FieldRootHint(owner)))
                            requests?.Add(TryNormalizeRequestPath(itemStr, FieldRootHint(owner))!,
                                new AssetRequestEvidence("record-field", ownerFormId, ownerType,
                                    $"{fieldPrefix}{prop.Name}[{itemIndex}]", SourcePath: recordSourcePath));
                    }
                    else if (!item.GetType().IsPrimitive && item is not string)
                    {
                        ScanRecordObject(item, paths, sources, depth + 1, requests, ownerFormId, ownerType,
                            $"{fieldPrefix}{prop.Name}[{itemIndex}].", recordSourcePath);
                    }
                }

                break;
            default:
                // Non-string, non-IEnumerable: if it's a complex type owned by the same
                // record assembly, descend into it (e.g., a VatsAttackData sub-record).
                if (!value.GetType().IsPrimitive && IsInModelsNamespace(value.GetType()))
                {
                    ScanModelsNamespaceValue(value, paths, sources, depth + 1, requests, ownerFormId, ownerType,
                        fieldPrefix + prop.Name + ".", recordSourcePath);
                }

                break;
        }
    }

    /// <summary>
    ///     Descends into a non-primitive value whose type sits in the ESM model namespace: a model is scanned, and an
    ///     enum, which has no property, yields nothing. Anything else there is a type the marker does not cover (a
    ///     compiler-generated iterator or closure class, or a private helper), whose properties the trimmed CLI cannot
    ///     read, so it is refused rather than skipped.
    /// </summary>
    private static void ScanModelsNamespaceValue(
        object value,
        HashSet<string> paths,
        List<AssetPathReference>? sources,
        int depth,
        AssetRequestCatalog? requests,
        uint? ownerFormId,
        string? ownerType,
        string fieldPrefix,
        string? recordSourcePath)
    {
        if (depth > MaxRecordDepth)
        {
            return;
        }

        if (value is IReflectedEsmModel model)
        {
            ScanModel(model, paths, sources, depth, requests, ownerFormId, ownerType, fieldPrefix, recordSourcePath);
            return;
        }

        var type = value.GetType();
        if (!type.IsEnum)
        {
            throw UnwalkableValue(type, fieldPrefix);
        }
    }

    /// <summary>
    ///     Walks a key/value pair as reflection read a boxed <see cref="KeyValuePair{TKey,TValue}" />: its
    ///     <c>Key</c> then its <c>Value</c>, both at the pair's own depth. Neither name carries a path token, so a
    ///     string in a pair is never collected.
    /// </summary>
    private static void ScanPair(
        object? key,
        object? value,
        HashSet<string> paths,
        List<AssetPathReference>? sources,
        int depth,
        AssetRequestCatalog? requests,
        uint? ownerFormId,
        string? ownerType,
        string fieldPrefix,
        string? recordSourcePath)
    {
        if (depth > MaxRecordDepth)
        {
            return;
        }

        ScanMember("Key", key, paths, sources, depth, requests, ownerFormId, ownerType, fieldPrefix,
            recordSourcePath);
        ScanMember("Value", value, paths, sources, depth, requests, ownerFormId, ownerType, fieldPrefix,
            recordSourcePath);
    }

    /// <summary>
    ///     Walks the <c>Key</c> or the <c>Value</c> of a pair as reflection read a property that is not path-like: a
    ///     null or a string yields nothing; a dictionary's entries are pairs one level deeper; any other enumerable's
    ///     non-null, non-string, non-primitive items are walked one level deeper; a non-primitive value of the ESM
    ///     model namespace is descended into one level deeper; and anything else yields nothing.
    /// </summary>
    private static void ScanMember(
        string name,
        object? member,
        HashSet<string> paths,
        List<AssetPathReference>? sources,
        int depth,
        AssetRequestCatalog? requests,
        uint? ownerFormId,
        string? ownerType,
        string fieldPrefix,
        string? recordSourcePath)
    {
        if (member is null or string)
        {
            return;
        }

        if (member is IDictionary dictionary)
        {
            var entryIndex = 0;
            foreach (DictionaryEntry entry in dictionary)
            {
                ScanPair(entry.Key, entry.Value, paths, sources, depth + 1, requests, ownerFormId, ownerType,
                    $"{fieldPrefix}{name}[{entryIndex}].", recordSourcePath);
                entryIndex++;
            }

            return;
        }

        if (member is IEnumerable items)
        {
            ScanItems(items, name, paths, sources, depth, requests, ownerFormId, ownerType, fieldPrefix,
                recordSourcePath);
            return;
        }

        var type = member.GetType();
        if (!type.IsPrimitive && IsInModelsNamespace(type))
        {
            ScanModelsNamespaceValue(member, paths, sources, depth + 1, requests, ownerFormId, ownerType,
                fieldPrefix + name + ".", recordSourcePath);
        }
    }

    /// <summary>
    ///     Walks the items of a member named <paramref name="name" /> one level deeper, as reflection read the items
    ///     of an enumerable property that is not path-like: the index counts every item, nulls included, and a null,
    ///     string or primitive item yields nothing.
    /// </summary>
    private static void ScanItems(
        IEnumerable items,
        string name,
        HashSet<string> paths,
        List<AssetPathReference>? sources,
        int depth,
        AssetRequestCatalog? requests,
        uint? ownerFormId,
        string? ownerType,
        string fieldPrefix,
        string? recordSourcePath)
    {
        var itemIndex = -1;
        foreach (var item in items)
        {
            itemIndex++;
            if (item is null or string || item.GetType().IsPrimitive)
            {
                continue;
            }

            ScanRecordObject(item, paths, sources, depth + 1, requests, ownerFormId, ownerType,
                $"{fieldPrefix}{name}[{itemIndex}].", recordSourcePath);
        }
    }

    /// <summary>True when <paramref name="type" /> sits in the ESM model namespace (the ordinal prefix test).</summary>
    private static bool IsInModelsNamespace(Type type)
    {
        return type.Namespace?.StartsWith(ModelsNamespace, StringComparison.Ordinal) == true;
    }

    /// <summary>True for a closed value tuple of any arity, recognized by its generic definition.</summary>
    private static bool IsValueTuple(Type type)
    {
        return type.IsGenericType && Array.IndexOf(ValueTupleDefinitions, type.GetGenericTypeDefinition()) >= 0;
    }

    /// <summary>
    ///     True for a closed <see cref="List{T}" />, whose public properties are only its capacity, its count and its
    ///     indexer, none of which can lead to a path.
    /// </summary>
    private static bool IsGenericList(Type type)
    {
        return type.IsGenericType && type.GetGenericTypeDefinition() == typeof(List<>);
    }

    /// <summary>
    ///     The error for a value the record walk has no arm for, naming its type and the field it was found in.
    ///     Skipping it could drop asset paths, and reading its properties by reflection is what the trimmed CLI
    ///     cannot do, so a new shape needs its own arm here.
    /// </summary>
    private static InvalidOperationException UnwalkableValue(Type type, string fieldPrefix)
    {
        var typeName = type.FullName ?? type.Name;
        var field = fieldPrefix.Length == 0 ? "a record list element" : $"'{fieldPrefix.TrimEnd('.')}'";
        if (IsInModelsNamespace(type))
        {
            return new InvalidOperationException(
                $"Asset path collection reached a {typeName} at {field}: the type is in the ESM model namespace "
                + $"but does not implement {nameof(IReflectedEsmModel)}, so its properties cannot be read in the "
                + "trimmed CLI. Mark it (EsmModelTrimmingMarkerTests lists unmarked types); compiler-generated "
                + "iterators and closures are not model values: materialize them before storing them in a model.");
        }

        return new InvalidOperationException(
            $"Asset path collection reached a {typeName} at {field}, a shape the record walk has no arm for. It "
            + $"reads ESM models ({nameof(IReflectedEsmModel)}), KeyValuePair<string, byte[]> raw subrecords, "
            + "generic dictionaries (keys, then values) and arrays (their items), and passes over enums, value "
            + "tuples and List<T> elements, which expose no property that can hold a path. Give a new shape its "
            + "own arm in AssetPathCollector rather than reading it by reflection.");
    }

    /// <summary>
    ///     The Data subtree a record's asset paths are interpreted against, when the file
    ///     extension cannot say. MUSC <c>FNAM</c> is resolved by the engine relative to
    ///     <c>Data\Music\</c> and carries both <c>.mp3</c> and <c>.wav</c> — the same two
    ///     containers SOUN <c>FNAM</c> uses under <c>Data\Sound\</c> (the radio-song family,
    ///     e.g. <c>songs\radio\enclave\...</c>) — so the owning record type is the only thing
    ///     that can disambiguate. Null means "derive it from the extension", which is correct
    ///     for every other record.
    /// </summary>
    private static string? FieldRootHint(object owner)
    {
        return owner is MusicTypeRecord ? "music\\" : null;
    }

    /// <summary>
    ///     Build an <see cref="AssetPathReference" /> for a path discovered on a record
    ///     field. Captures the owner object + property + raw value + normalized value.
    /// </summary>
    private static AssetPathReference BuildReference(
        object owner,
        PropertyInfo property,
        string rawPath)
    {
        var normalized = TryNormalizeRequestPath(rawPath, FieldRootHint(owner)) ?? rawPath;
        return new AssetPathReference
        {
            Owner = owner,
            Property = property,
            OriginalRawPath = rawPath,
            NormalizedPath = normalized
        };
    }

    // ====================================================================================
    // DMP raw-string scanning
    // ====================================================================================

    /// <summary>
    ///     Scans the raw bytes of a DMP file for null-terminated ASCII/Latin1 strings
    ///     ending in a known asset extension. Memory-mapped, single pass.
    /// </summary>
    private static void ScanDmpFile(string dmpFilePath, HashSet<string> paths)
    {
        const int MaxLen = 260; // Windows MAX_PATH
        const int ChunkSize = 4 * 1024 * 1024;

        using var stream = File.OpenRead(dmpFilePath);
        var buffer = new byte[ChunkSize + MaxLen];
        var leftover = 0;
        long fileOffset = 0;

        while (true)
        {
            var read = stream.Read(buffer.AsSpan(leftover, ChunkSize));
            if (read == 0 && leftover == 0)
            {
                break;
            }

            var spanLen = leftover + read;
            ScanBufferForStrings(buffer.AsSpan(0, spanLen), paths, read == 0);
            fileOffset += read;

            if (read == 0)
            {
                break;
            }

            // Carry over the tail in case a string straddles the chunk boundary.
            var tail = Math.Min(MaxLen, spanLen);
            Buffer.BlockCopy(buffer, spanLen - tail, buffer, 0, tail);
            leftover = tail;
        }
    }

    /// <summary>
    ///     Walks a buffer and emits every null-terminated printable-ASCII string that ends
    ///     in a known asset extension. Adds matches to <paramref name="paths" />.
    /// </summary>
    private static void ScanBufferForStrings(ReadOnlySpan<byte> buffer, HashSet<string> paths, bool isLastChunk)
    {
        var start = -1;
        for (var i = 0; i < buffer.Length; i++)
        {
            var b = buffer[i];
            if (IsPrintableAsciiPathByte(b))
            {
                if (start < 0)
                {
                    start = i;
                }
            }
            else
            {
                if (start >= 0)
                {
                    var len = i - start;
                    // Only treat as a candidate at a null terminator (consistent with C-string convention)
                    // OR at the end of the buffer when it's the last chunk.
                    if ((b == 0 || (isLastChunk && i == buffer.Length - 1)) && len is >= 6 and <= 260)
                    {
                        TryRecordCandidate(buffer.Slice(start, len), paths);
                    }
                }

                start = -1;
            }
        }
    }

    /// <summary>
    ///     Canonical Data\ subdirectories. A DMP-scanned candidate MUST start with one of
    ///     these (case-insensitively, after stripping <c>data\</c>) — otherwise it's almost
    ///     certainly garbage (single-letter register-save bytes preceding a real path).
    ///     Unlike record-field paths, DMP strings are NOT prefix-inferred because there's
    ///     no way to distinguish an unprefixed real path from byte noise.
    /// </summary>
    private static void TryRecordCandidate(ReadOnlySpan<byte> bytes, HashSet<string> paths)
    {
        // Quick check: must contain a '.' followed by a known extension before the end.
        // Cheaper than allocating a string for every non-path candidate.
        var dotIndex = bytes.LastIndexOf((byte)'.');
        if (dotIndex < 0 || dotIndex >= bytes.Length - 2)
        {
            return;
        }

        var extLen = bytes.Length - dotIndex;
        if (extLen > 6)
        {
            return; // longest known extension is 4 chars + dot
        }

        Span<char> extBuf = stackalloc char[extLen];
        for (var i = 0; i < extLen; i++)
        {
            extBuf[i] = (char)bytes[dotIndex + i];
        }

        if (!AssetPathRules.AssetExtensions.Contains(new string(extBuf)))
        {
            return;
        }

        // DMP-scan guard: only accept candidates that START with a known Data\ subdir.
        // This rejects garbage-prefixed paths like "%characters\..." or "zcharacters\..."
        // that come from register-save bytes living adjacent to a real path string in
        // memory. Record-field paths take a different code path that infers the prefix.
        var firstSlash = bytes.IndexOf((byte)'\\');
        if (firstSlash < 0)
        {
            // forward slash also acceptable (will be normalized later).
            firstSlash = bytes.IndexOf((byte)'/');
            if (firstSlash < 0)
            {
                return;
            }
        }

        if (firstSlash < 4 || firstSlash > 14)
        {
            // Plausible first-segment range: "data" (4) through "lodsettings" (11) plus slop.
            return;
        }

        Span<char> firstSeg = stackalloc char[firstSlash + 1];
        for (var i = 0; i <= firstSlash; i++)
        {
            firstSeg[i] = char.ToLowerInvariant((char)bytes[i]);
        }

        var firstSegStr = new string(firstSeg);
        var hasKnownPrefix = false;
        foreach (var prefix in AssetPathRules.DmpScanStrictPrefixes)
        {
            // Match against just the first segment (everything up to and including the first '\').
            // If the path's first segment matches "<prefix>" (e.g., "meshes\"), accept.
            if (firstSegStr.Equals(prefix, StringComparison.Ordinal) ||
                (prefix.StartsWith("data\\", StringComparison.Ordinal) &&
                 firstSegStr.Equals("data\\", StringComparison.Ordinal)))
            {
                hasKnownPrefix = true;
                break;
            }
        }

        if (!hasKnownPrefix)
        {
            return;
        }

        // Looks like a path. Decode and normalize.
        Span<char> pathBuf = stackalloc char[bytes.Length];
        for (var i = 0; i < bytes.Length; i++)
        {
            pathBuf[i] = (char)bytes[i];
        }

        TryAddPath(new string(pathBuf), paths);
    }

    private static bool IsPrintableAsciiPathByte(byte b)
    {
        // 0x20–0x7E except '\0'. Path chars include letters, digits, '\', '/', '.', '_', '-', ' ', etc.
        return b is >= 0x20 and <= 0x7E;
    }

    // ====================================================================================
    // NIF sibling derivation
    // ====================================================================================

    /// <summary>Directory-based candidates only; neither availability nor per-owner necessity is established.</summary>
    private static void DeriveNifSiblings(HashSet<string> paths, AssetRequestCatalog? requests)
    {
        var nifPaths = paths.Where(p => p.EndsWith(".nif", StringComparison.OrdinalIgnoreCase)
            && IsFaceGenEligibleNif(p)).ToArray();
        foreach (var nif in nifPaths)
        {
            foreach (var extension in MorphSiblingExtensions)
            {
                var path = nif[..^4] + extension;
                paths.Add(path);
                if (requests is null) continue;
                foreach (var parent in requests.Get(nif))
                    requests.Add(path, parent with
                    {
                        Basis = "morph-companion-candidate", ParentPath = nif, ParentBasis = parent.Basis
                    });
            }
        }
    }

    /// <summary>Retained request heuristic; directory membership does not prove a FaceGen consumer.</summary>
    private static bool IsFaceGenEligibleNif(string normalizedPath)
    {
        return normalizedPath.Contains("\\head\\", StringComparison.OrdinalIgnoreCase)
               || normalizedPath.Contains("\\headgear\\", StringComparison.OrdinalIgnoreCase)
               || normalizedPath.Contains("\\facegen\\", StringComparison.OrdinalIgnoreCase);
    }

    // ====================================================================================
    // Path normalization
    // ====================================================================================

    /// <summary>
    ///     Add a candidate path to the set after normalization. Returns true if added,
    ///     false if filtered out (wrong extension, basename-only, no inferable prefix, …).
    /// </summary>
    /// <summary>
    ///     Adds a path to the request set and reports whether it is a packable asset path.
    ///     <para>
    ///         The return value deliberately does NOT mean "was newly added". It used to, and that
    ///         silently cost rewrites: when two records name the same asset — e.g. a MUSC holding
    ///         <c>endgame\endgame_04.mp3</c> and another holding
    ///         <c>D:\Data\Music\endgame\endgame_04.mp3</c>, which normalize identically — only the
    ///         first was source-tracked, so the second could never be repointed. Deduping is the
    ///         <see cref="HashSet{T}" />'s job; every owning field still needs its own reference.
    ///     </para>
    /// </summary>
    private static bool TryAddPath(string? raw, HashSet<string> paths, string? rootHint = null)
    {
        var normalized = TryNormalizeRequestPath(raw, rootHint);
        if (normalized is null
            || IsEngineGlobalCharacterAsset(normalized)
            || AssetPathRules.IsTerrainBoundLodAsset(normalized))
        {
            return false;
        }

        paths.Add(normalized);
        return true;
    }

    /// <summary>
    ///     Do not pack engine-global human skeleton or KF animation files from a DMP.
    ///     These paths are shared by the player and all human actors; when an output BSA
    ///     supplies Xbox/prototype bytes at the vanilla path, the PC animation graph can
    ///     fall back to a bind/A pose for every human actor.
    /// </summary>
    internal static bool IsEngineGlobalCharacterAsset(string normalizedPath)
    {
        return AssetPathRules.IsEngineGlobalCharacterAsset(normalizedPath);
    }

    /// <summary>
    ///     Normalize a raw path string captured from a record field or DMP byte scan into
    ///     a runtime-queryable BSA-internal path (full path relative to <c>Data\</c>).
    ///     The asset type is decided by the file extension (<c>.nif</c> → <c>meshes\</c>,
    ///     <c>.dds</c> → <c>textures\</c>, …). Two cases:
    ///     <list type="number">
    ///         <item>
    ///             <description>
    ///                 <b>String already contains its expected prefix</b> — common in DMP raw-byte scans, where the
    ///                 runtime cached the full path. Anything before the expected prefix is garbage (printf format bytes,
    ///                 register saves bleeding into the string) and gets trimmed.
    ///             </description>
    ///         </item>
    ///         <item>
    ///             <description>
    ///                 <b>String lacks the expected prefix</b> — common in record fields like
    ///                 <c>WeaponRecord.ModelPath</c> that store paths relative to the asset-type folder. Prepend the expected
    ///                 prefix.
    ///             </description>
    ///         </item>
    ///     </list>
    ///     Basename-only paths (no directory component) are rejected as too ambiguous.
    /// </summary>
    /// <returns>Canonical normalized path, or null if the input can't be made into a valid asset reference.</returns>
    internal static string? TryNormalizeRequestPath(string? raw, string? rootHint = null)
    {
        return AssetPathRules.TryNormalizeRequestPath(raw, rootHint);
    }

    /// <summary>
    ///     Normalize a path that we KNOW is already fully qualified (BSA-internal record
    ///     paths, loose-file paths relative to Data\). No prefix inference; just lowercase
    ///     + backslash + strip leading separators + drop optional <c>data\</c>.
    /// </summary>
    internal static string NormalizePath(string raw)
    {
        return AssetPathRules.NormalizeDataRelativePath(raw);
    }

    /// <summary>
    ///     Per-type cache of (property, isPathLike) tuples. Avoids re-running the
    ///     name-token check on every record instance.
    /// </summary>
    private static class TypePathAccessorCache
    {
        private static readonly Dictionary<Type, (PropertyInfo Prop, bool IsPathLike)[]> Cache = new();

        /// <summary>
        ///     Returns the cached path-like property accessors for a record type, computing them once on first use.
        ///     The type comes from <c>GetType()</c> on a value typed as <see cref="IReflectedEsmModel" />, whose
        ///     annotation keeps the public properties read here in a trimmed build.
        /// </summary>
        public static (PropertyInfo Prop, bool IsPathLike)[] GetOrAdd(
            [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] Type type)
        {
            lock (Cache)
            {
                if (Cache.TryGetValue(type, out var existing))
                {
                    return existing;
                }

                var properties = type
                    .GetProperties(BindingFlags.Public | BindingFlags.Instance)
                    .Where(p => p.CanRead)
                    .Select(p => (Prop: p, IsPathLike: IsPathLikeProperty(p.Name)))
                    .ToArray();

                Cache[type] = properties;
                return properties;
            }
        }

        private static bool IsPathLikeProperty(string name)
        {
            foreach (var token in AssetPathRules.PathLikePropertyTokens)
            {
                if (name.Contains(token, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }
    }
}
