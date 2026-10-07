using System.Collections;
using System.Reflection;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.Plugin.AssetPacking;

namespace BethesdaMultitool.Tests.Helpers;

/// <summary>
///     A frozen copy of the reflective record walk the asset-path collector used before the trimming work (base
///     <c>AssetPathCollector.cs</c> d2e2145f, 2026-10-06): <c>ScanRecords</c>, <c>ScanRecordObject</c>,
///     <c>FieldRootHint</c>, <c>BuildReference</c>, <c>TryAddPath</c> and the per-type accessor cache, verbatim except
///     that the leaf calls go straight to <see cref="AssetPathRules" />, where the collector's own one-line forwarders
///     did, and that the body of <c>ScanRecords</c>' row loop is a method of its own, <see cref="ScanRow" />, which a
///     test can hand a row the record collection does not declare. The parity tests hold the typed walk to it.
///     <para>
///         Frozen: do not edit it to follow a change in the collector. A deliberate change of behavior belongs in the
///         parity tests as a stated exception, never in the oracle.
///     </para>
/// </summary>
internal static class AssetPathCollectorReflectionOracle
{
    /// <summary>
    ///     The record part of the collector's <c>Collect</c>: every path the walk finds, in insertion order, with its
    ///     evidence added to <paramref name="requests" />. There is no DMP scan and no morph-sibling derivation.
    /// </summary>
    /// <param name="records">The collection to walk.</param>
    /// <param name="requests">The catalog the walk adds its evidence to, or null.</param>
    /// <param name="recordSourcePath">The source path stamped on the evidence.</param>
    /// <returns>The collected paths.</returns>
    internal static HashSet<string> Collect(RecordCollection records, AssetRequestCatalog? requests,
        string? recordSourcePath)
    {
        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        ScanRecords(records, paths, null, requests, recordSourcePath);
        return paths;
    }

    /// <summary>The collector's <c>CollectRecordSources</c>, by reflection.</summary>
    /// <param name="records">The collection to walk.</param>
    /// <returns>One reference per path found on a record field, in walk order.</returns>
    internal static List<AssetPathReference> CollectRecordSources(RecordCollection records)
    {
        var sources = new List<AssetPathReference>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        ScanRecords(records, seen, sources);
        return sources;
    }

    private static void ScanRecords(
        RecordCollection records,
        HashSet<string> paths,
        List<AssetPathReference>? sources,
        AssetRequestCatalog? requests = null,
        string? recordSourcePath = null)
    {
        // 1) Explicit dictionary: FormID -> model path. Cheapest collection pass.
        //    These paths can't be source-tracked (the dictionary is a projection, not the
        //    canonical owner); for rewrite purposes the record fields are scanned below.
        foreach (var (formId, modelPath) in records.ModelPathIndex)
        {
            if (TryAddPath(modelPath, paths))
                requests?.Add(AssetPathRules.TryNormalizeRequestPath(modelPath)!, new AssetRequestEvidence(
                    "model-index-projection", formId, Field: "ModelPathIndex", SourcePath: recordSourcePath));
        }

        // 2) Reflection over every IEnumerable property on RecordCollection. Skip dictionaries
        //    and primitives. For each enumerated record, scan its path-like string properties.
        foreach (var collectionProp in typeof(RecordCollection).GetProperties(
                     BindingFlags.Public | BindingFlags.Instance))
        {
            if (!typeof(IEnumerable).IsAssignableFrom(collectionProp.PropertyType) ||
                collectionProp.PropertyType == typeof(string))
            {
                continue;
            }

            // Skip the dictionaries: already handled above (ModelPathIndex) or not relevant.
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
    ///     The body of <c>ScanRecords</c>' row loop, moved into a method of its own and otherwise unchanged, so a
    ///     parity test can hand the reflection walk a row the record collection does not declare.
    /// </summary>
    /// <param name="row">The row's value.</param>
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
        foreach (var record in row)
        {
            if (record is null)
            {
                continue;
            }

            ScanRecordObject(record, paths, sources, 0, requests, null, null, "", recordSourcePath);
        }
    }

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
        if (depth > 3)
        {
            return;
        }

        var type = record.GetType();
        if (requests is not null && depth == 0 && type.GetProperty("FormId")?.GetValue(record) is uint formId)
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
                value = prop.GetValue(record);
            }
            catch
            {
                continue;
            }

            if (value is null)
            {
                continue;
            }

            switch (value)
            {
                case string s when isPathLike:
                    if (TryAddPath(s, paths, FieldRootHint(record)))
                    {
                        sources?.Add(BuildReference(record, prop, s));
                        requests?.Add(AssetPathRules.TryNormalizeRequestPath(s, FieldRootHint(record))!,
                            new AssetRequestEvidence(
                                "record-field", ownerFormId, ownerType, fieldPrefix + prop.Name,
                                SourcePath: recordSourcePath));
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
                            if (TryAddPath(itemStr, paths, FieldRootHint(record)))
                                requests?.Add(AssetPathRules.TryNormalizeRequestPath(itemStr, FieldRootHint(record))!,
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
                    if (!value.GetType().IsPrimitive &&
                        value.GetType().Namespace?.StartsWith(
                            "BethesdaMultitool.Core.Formats.Esm.Models",
                            StringComparison.Ordinal) == true)
                    {
                        ScanRecordObject(value, paths, sources, depth + 1, requests, ownerFormId, ownerType,
                            fieldPrefix + prop.Name + ".", recordSourcePath);
                    }

                    break;
            }
        }
    }

    private static string? FieldRootHint(object owner)
    {
        return owner is MusicTypeRecord ? "music\\" : null;
    }

    private static AssetPathReference BuildReference(
        object owner,
        PropertyInfo property,
        string rawPath)
    {
        var normalized = AssetPathRules.TryNormalizeRequestPath(rawPath, FieldRootHint(owner)) ?? rawPath;
        return new AssetPathReference
        {
            Owner = owner,
            Property = property,
            OriginalRawPath = rawPath,
            NormalizedPath = normalized
        };
    }

    private static bool TryAddPath(string? raw, HashSet<string> paths, string? rootHint = null)
    {
        var normalized = AssetPathRules.TryNormalizeRequestPath(raw, rootHint);
        if (normalized is null
            || AssetPathRules.IsEngineGlobalCharacterAsset(normalized)
            || AssetPathRules.IsTerrainBoundLodAsset(normalized))
        {
            return false;
        }

        paths.Add(normalized);
        return true;
    }

    private static class TypePathAccessorCache
    {
        private static readonly Dictionary<Type, (PropertyInfo Prop, bool IsPathLike)[]> Cache = new();

        /// <summary>Returns the cached path-like property accessors for a type, computing them once on first use.</summary>
        /// <param name="type">The runtime type of the object being walked.</param>
        /// <returns>Each public readable property with whether its name carries a path token.</returns>
        public static (PropertyInfo Prop, bool IsPathLike)[] GetOrAdd(Type type)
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
