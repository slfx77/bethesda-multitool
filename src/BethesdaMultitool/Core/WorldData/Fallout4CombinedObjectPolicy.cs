using System.Numerics;
using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Esm.Models.World;
using BethesdaMultitool.Core.Formats.Fallout4.Precombined;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Scene;

namespace BethesdaMultitool.Core.WorldData;

/// <summary>
///     Fallout 4 combined objects in the per-cell bake (FO4-PRECOMBINE rules R6, R6b and R8).
///     <para>
///         The engine's test (R6; H1, H2, H5, Read in Fallout4.exe 1.10.155): a placed reference gets no 3D of its own
///         exactly when its cell's XCRI lists its FormID, unless it is an actor or its base is an inventory item. BMT
///         applies it only where it can draw the art that replaces the reference (R6b, BMT's rule, not the engine's):
///         an art source is published, a <c>* - Geometry.csg</c> is mounted, and the key's <c>_OC.NIF</c> resolves.
///         Otherwise the references draw as they do today, counted in <see cref="CombinedArtCounters" />.
///     </para>
///     <para>
///         Only the bake calls <see cref="BeginCell" /> and <see cref="CombinedCellBake.Hides" />: both count and log, so
///         a second call for the same cell would count it twice. The interior framing reads what the bake kept
///         (<c>WorldRenderCache.CollectFramingCenters</c>).
///     </para>
/// </summary>
internal static class Fallout4CombinedObjectPolicy
{
    /// <summary>The marker the precombined renderables append to their path before hashing it into a MeshId.</summary>
    internal const string MeshIdSuffix = "#combined-art";

    /// <summary>
    ///     The base signatures whose references keep their own 3D although XCRI lists them (H2, DR1: the inventory
    ///     item forms). PROJ is not modeled (SA-10); a carryable LIGH is added from the typed light list.
    /// </summary>
    internal static readonly IReadOnlySet<string> ItemBaseSignatures = new HashSet<string>(StringComparer.Ordinal)
    {
        "SCRL", "ARMO", "BOOK", "INGR", "MISC", "WEAP", "AMMO", "KEYM", "ALCH", "NOTE", "SLGM", "LVLI", "COBJ"
    };

    /// <summary>The LIGH DATA flag "Can be Carried" (RR1, Reviewer-Read; the bit the schema names, Inferred).</summary>
    internal const uint LightCanBeCarriedFlag = 0x2;

    private static readonly Logger Log = Logger.Instance;

    /// <summary>
    ///     R6, the engine's test: true exactly when <paramref name="hiddenSet" /> lists the placement, the placement is
    ///     not an actor, and its base is not in <paramref name="itemBases" />. A null item set exempts nothing (0 of
    ///     959,238 retail references are exempt, H2). Flags 0x800 and 0x20 stay as BMT applies them elsewhere.
    /// </summary>
    /// <param name="placement">The placed reference.</param>
    /// <param name="hiddenSet">The FormIDs the cell's XCRI lists, as the caller holds them (rebased in a Load Order).</param>
    /// <param name="itemBases">The item-base set (<see cref="BuildItemBaseIndex" />), or null.</param>
    /// <returns>Whether the engine gives the reference no 3D of its own.</returns>
    internal static bool IsHiddenByCombinedArt(
        PlacedReference placement, IReadOnlySet<uint> hiddenSet, IReadOnlySet<uint>? itemBases)
    {
        ArgumentNullException.ThrowIfNull(placement);
        ArgumentNullException.ThrowIfNull(hiddenSet);
        return placement.RecordType is not ("ACHR" or "ACRE") &&
               hiddenSet.Contains(placement.FormId) &&
               itemBases?.Contains(placement.BaseFormId) != true;
    }

    /// <summary>
    ///     The item-base set of R6: every generic record whose signature is one of <see cref="ItemBaseSignatures" />
    ///     (a Fallout 4 load is schema-primary, so its bases are <c>GenericRecords</c>; N-03), the typed item lists where
    ///     a game populates them, and every LIGH whose DATA flags carry "Can be Carried".
    /// </summary>
    /// <param name="records">The loaded records.</param>
    /// <returns>The base FormIDs whose references keep their own 3D.</returns>
    internal static IReadOnlySet<uint> BuildItemBaseIndex(RecordCollection records)
    {
        ArgumentNullException.ThrowIfNull(records);
        var bases = new HashSet<uint>();
        foreach (var record in records.GenericRecords)
        {
            if (ItemBaseSignatures.Contains(record.RecordType))
            {
                bases.Add(record.FormId);
            }
        }

        foreach (var weapon in records.Weapons)
        {
            bases.Add(weapon.FormId);
        }

        foreach (var armor in records.Armor)
        {
            bases.Add(armor.FormId);
        }

        foreach (var ammo in records.Ammo)
        {
            bases.Add(ammo.FormId);
        }

        foreach (var consumable in records.Consumables)
        {
            bases.Add(consumable.FormId);
        }

        foreach (var item in records.MiscItems)
        {
            bases.Add(item.FormId);
        }

        foreach (var key in records.Keys)
        {
            bases.Add(key.FormId);
        }

        foreach (var book in records.Books)
        {
            bases.Add(book.FormId);
        }

        foreach (var note in records.Notes)
        {
            bases.Add(note.FormId);
        }

        foreach (var ingredient in records.Ingredients)
        {
            bases.Add(ingredient.FormId);
        }

        foreach (var constructible in records.ConstructibleObjects)
        {
            bases.Add(constructible.FormId);
        }

        foreach (var list in records.LeveledLists)
        {
            if (string.Equals(list.ListType, "LVLI", StringComparison.Ordinal))
            {
                bases.Add(list.FormId);
            }
        }

        foreach (var light in records.Lights)
        {
            if ((light.Flags & LightCanBeCarriedFlag) != 0)
            {
                bases.Add(light.FormId);
            }
        }

        return bases;
    }

    /// <summary>
    ///     The stored mesh key count of a cell, whatever R6b draws: the mesh cache capacity planner's input (an
    ///     over-count is the safe side there).
    /// </summary>
    /// <param name="cell">The cell.</param>
    /// <returns>The length of <see cref="CellRecord.CombinedMeshKeys" />, 0 without XCRI.</returns>
    internal static int CountMeshKeys(CellRecord cell)
    {
        ArgumentNullException.ThrowIfNull(cell);
        return cell.CombinedMeshKeys?.Length ?? 0;
    }

    /// <summary>
    ///     R6b steps 1 and 2 for one cell bake. Returns null, and the cell bakes per reference, when the cell has no
    ///     XCRI arrays, when <paramref name="art" /> is null or has no geometry files (counted in
    ///     <see cref="CombinedArtCounters.CellsWithoutArtSource" />, the cause logged once per art source), or when no
    ///     key of the cell is drawn (counted in <see cref="CombinedArtCounters.CellsWithoutDrawnKey" />). Otherwise it
    ///     asks <see cref="ICombinedArtSource.HasModel" /> once per distinct key, by R7's path, and counts each key that
    ///     does not resolve in <see cref="CombinedArtCounters.KeysWithoutModel" /> (the first of an art source logged).
    /// </summary>
    /// <param name="cell">The cell being baked.</param>
    /// <param name="itemBases">The item-base set, or null (exempts nothing).</param>
    /// <param name="art">The art source the bake read once at its start, or null.</param>
    /// <param name="counters">The cache's counters.</param>
    /// <returns>The cell's bake state, or null for a per-reference bake.</returns>
    internal static CombinedCellBake? BeginCell(
        CellRecord cell, IReadOnlySet<uint>? itemBases, ICombinedArtSource? art, CombinedArtCounters counters)
    {
        ArgumentNullException.ThrowIfNull(cell);
        ArgumentNullException.ThrowIfNull(counters);
        if (cell.CombinedMeshKeys is not { } keys ||
            cell.CombinedReferenceFormIds is not { } references ||
            cell.CombinedReferenceMeshKeys is not { } referenceKeys ||
            references.Length != referenceKeys.Length)
        {
            return null;
        }

        if (art is null || !art.HasGeometryFiles)
        {
            counters.AddCellWithoutArtSource();
            if (counters.TryClaimArtSourceLog())
            {
                var cause = art is null
                    ? "no reference pipeline"
                    : "no '* - Geometry.csg' beside the mounted mesh sources";
                Log.Info($"precombined geometry is not drawn: {cause}; Fallout 4 cells draw their references");
            }

            return null;
        }

        var listedKeys = new HashSet<uint>(keys);
        var drawnKeys = new List<(uint Key, string Path)>(keys.Length);
        var probed = new HashSet<uint>();
        foreach (var key in keys)
        {
            if (!probed.Add(key))
            {
                continue;
            }

            var path = PrecombinedMeshPath.For(cell.FormId, key, cell.CombinedObjectDefiningPlugin);
            if (art.HasModel(path))
            {
                drawnKeys.Add((key, path));
                continue;
            }

            counters.AddKeyWithoutModel();
            if (counters.TryClaimUnresolvedKeyLog())
            {
                Log.Warn($"{path} does not resolve in the mounted mesh sources; its references draw " +
                         "(first of this source; see the counters)");
            }
        }

        if (drawnKeys.Count == 0)
        {
            counters.AddCellWithoutDrawnKey();
            return null;
        }

        return new CombinedCellBake(cell, itemBases, counters, listedKeys, drawnKeys);
    }
}

/// <summary>
///     One cell's combined-object bake (R6b step 3 and R8), built by <see cref="Fallout4CombinedObjectPolicy.BeginCell" />
///     for a cell with at least one drawn key. Used by one bake on one thread; not thread-safe.
/// </summary>
internal sealed class CombinedCellBake
{
    private readonly CellRecord _cell;
    private readonly CombinedArtCounters _counters;
    private readonly IReadOnlyList<(uint Key, string Path)> _drawnKeys;
    private readonly HashSet<uint> _drawnKeySet;
    private readonly IReadOnlySet<uint>? _itemBases;
    private readonly Dictionary<uint, (Vector3 Min, Vector3 Max)> _keyBoxes = [];
    private readonly HashSet<uint> _listedKeys;
    private readonly HashSet<uint> _listedReferences;
    private readonly IReadOnlyDictionary<uint, uint> _referenceKeys;
    private (Vector3 Min, Vector3 Max)? _allBox;

    internal CombinedCellBake(CellRecord cell, IReadOnlySet<uint>? itemBases, CombinedArtCounters counters,
        HashSet<uint> listedKeys, IReadOnlyList<(uint Key, string Path)> drawnKeys)
    {
        _cell = cell;
        _itemBases = itemBases;
        _counters = counters;
        _listedKeys = listedKeys;
        _drawnKeys = drawnKeys;
        _drawnKeySet = [.. drawnKeys.Select(static d => d.Key)];
        _referenceKeys = CombinedReferenceIndex.BuildLookup(cell);
        _listedReferences = [.. _referenceKeys.Keys];
    }

    /// <summary>The model paths of the drawn keys, in stored key order (R7).</summary>
    internal IReadOnlyList<string> DrawnModelPaths => [.. _drawnKeys.Select(static d => d.Path)];

    /// <summary>
    ///     R6 and R6b step 3. A reference that passes R6 is hidden exactly when its pair's key is drawn, or its pair's key
    ///     is not in the cell's key list (the cell draws a key, so 3(b) applies; counted in
    ///     <see cref="CombinedArtCounters.ReferencesHiddenWithoutArt" />). A reference whose key is listed and not drawn
    ///     stays a reference (counted in <see cref="CombinedArtCounters.ReferencesKeptPerReference" />).
    /// </summary>
    /// <param name="placement">The placed reference.</param>
    /// <returns>Whether the bake leaves the reference out of the list.</returns>
    internal bool Hides(PlacedReference placement)
    {
        if (!Fallout4CombinedObjectPolicy.IsHiddenByCombinedArt(placement, _listedReferences, _itemBases) ||
            !_referenceKeys.TryGetValue(placement.FormId, out var key))
        {
            return false;
        }

        if (_drawnKeySet.Contains(key))
        {
            return true;
        }

        if (!_listedKeys.Contains(key))
        {
            _counters.AddReferenceHiddenWithoutArt();
            return true;
        }

        _counters.AddReferenceKeptPerReference();
        return false;
    }

    /// <summary>
    ///     Adds a hidden reference's bound sphere (as <see cref="RenderableReference.TryBuild" /> gives it) to its key's
    ///     union box and to the cell's union box (R8). A FormID the cell does not list, or a non-finite sphere, adds
    ///     nothing.
    /// </summary>
    /// <param name="formId">The hidden reference's FormID.</param>
    /// <param name="center">Its bounds center.</param>
    /// <param name="radius">Its bounds radius.</param>
    internal void AddHiddenBounds(uint formId, Vector3 center, float radius)
    {
        if (!_referenceKeys.TryGetValue(formId, out var key) ||
            !float.IsFinite(center.X) || !float.IsFinite(center.Y) || !float.IsFinite(center.Z) ||
            !float.IsFinite(radius) || radius < 0f)
        {
            return;
        }

        var extent = new Vector3(radius);
        var min = center - extent;
        var max = center + extent;
        _keyBoxes[key] = _keyBoxes.TryGetValue(key, out var box)
            ? (Vector3.Min(box.Min, min), Vector3.Max(box.Max, max))
            : (min, max);
        _allBox = _allBox is { } all
            ? (Vector3.Min(all.Min, min), Vector3.Max(all.Max, max))
            : (min, max);
    }

    /// <summary>
    ///     R8: one renderable per drawn key, in stored key order. Its bounds are the union box of the bound spheres of
    ///     the hidden references whose pair names the key; a drawn key with no such reference takes the union over all
    ///     the cell's hidden references; failing that, the sphere of
    ///     <see cref="RenderableReference.NoBoundsFallbackRadiusFor" /> about the cell center (an exterior) or the cell's
    ///     first placement (an interior). The origin is the box center with each component rounded to an integer; the
    ///     world matrix is the translation by it, and the decode stores every vertex about it.
    /// </summary>
    /// <param name="cellSize">The game's exterior cell size in world units.</param>
    /// <param name="destination">The bake's list.</param>
    internal void AppendRenderables(float cellSize, List<RenderableReference> destination)
    {
        ArgumentNullException.ThrowIfNull(destination);
        foreach (var (key, path) in _drawnKeys)
        {
            Vector3 origin;
            float radius;
            (Vector3 Min, Vector3 Max)? bounds = _keyBoxes.TryGetValue(key, out var keyBox) ? keyBox : _allBox;
            if (bounds is { } box)
            {
                origin = Round((box.Min + box.Max) * 0.5f);
                radius = (box.Max - box.Min).Length() * 0.5f + 1f;
            }
            else
            {
                origin = Round(FallbackCenter(cellSize));
                radius = RenderableReference.NoBoundsFallbackRadiusFor(cellSize);
            }

            destination.Add(new RenderableReference(
                0,
                Matrix4x4.CreateTranslation(origin),
                path,
                origin,
                radius,
                RenderableReference.ComputeMeshId(path + Fallout4CombinedObjectPolicy.MeshIdSuffix),
                false,
                false,
                false,
                PlacedObjectCategory.Static,
                IsCombinedArt: true));
        }
    }

    private Vector3 FallbackCenter(float cellSize)
    {
        if (!_cell.IsInterior && _cell.GridX is { } gridX && _cell.GridY is { } gridY)
        {
            return new Vector3((gridX + 0.5f) * cellSize, (gridY + 0.5f) * cellSize, 0f);
        }

        foreach (var placement in _cell.PlacedObjects)
        {
            if (float.IsFinite(placement.X) && float.IsFinite(placement.Y) && float.IsFinite(placement.Z))
            {
                return new Vector3(placement.X, placement.Y, placement.Z);
            }
        }

        return Vector3.Zero;
    }

    private static Vector3 Round(Vector3 value)
    {
        return new Vector3(MathF.Round(value.X), MathF.Round(value.Y), MathF.Round(value.Z));
    }
}

/// <summary>
///     What the per-cell bake needs to know about the precombined art (R6b): whether any <c>* - Geometry.csg</c> is
///     mounted, and whether a key's <c>_OC.NIF</c> resolves in the mounted mesh sources. The real one is
///     <c>CombinedArtSource</c> (published by the reference pipeline); tests supply a fake.
/// </summary>
internal interface ICombinedArtSource
{
    /// <summary>Whether the mounted mesh sources hold at least one <c>* - Geometry.csg</c>.</summary>
    bool HasGeometryFiles { get; }

    /// <summary>Whether <paramref name="modelPath" /> (an R7 path, no <c>meshes\</c>) resolves to one entry.</summary>
    /// <param name="modelPath">The model path.</param>
    /// <returns>True when the NIF can be drawn from.</returns>
    bool HasModel(string modelPath);
}

/// <summary>
///     The bake's R6b counters (each counts once per bake of a cell; a change of the art source rebakes the cells with
///     XCRI and resets them) and the two logged-once flags. Updated with <see cref="Interlocked" />: bakes may run on
///     worker threads.
/// </summary>
internal sealed class CombinedArtCounters
{
    private int _artSourceLogged;
    private long _cellsWithoutArtSource;
    private long _cellsWithoutDrawnKey;
    private long _keysWithoutModel;
    private long _referencesHiddenWithoutArt;
    private long _referencesKeptPerReference;
    private int _unresolvedKeyLogged;

    /// <summary>Cell bakes with XCRI that drew per reference because no art source or no geometry file existed.</summary>
    internal long CellsWithoutArtSource => Interlocked.Read(ref _cellsWithoutArtSource);

    /// <summary>Cell bakes with XCRI none of whose keys resolved.</summary>
    internal long CellsWithoutDrawnKey => Interlocked.Read(ref _cellsWithoutDrawnKey);

    /// <summary>Distinct keys of a baked cell whose <c>_OC.NIF</c> did not resolve.</summary>
    internal long KeysWithoutModel => Interlocked.Read(ref _keysWithoutModel);

    /// <summary>References that pass R6 and stay drawn because their listed key is not drawn.</summary>
    internal long ReferencesKeptPerReference => Interlocked.Read(ref _referencesKeptPerReference);

    /// <summary>References hidden under R6b 3(b): their key is not in the cell's key list.</summary>
    internal long ReferencesHiddenWithoutArt => Interlocked.Read(ref _referencesHiddenWithoutArt);

    /// <summary>Sets the five counters and the two logged-once flags to 0 (a new art source).</summary>
    internal void Reset()
    {
        Interlocked.Exchange(ref _cellsWithoutArtSource, 0);
        Interlocked.Exchange(ref _cellsWithoutDrawnKey, 0);
        Interlocked.Exchange(ref _keysWithoutModel, 0);
        Interlocked.Exchange(ref _referencesKeptPerReference, 0);
        Interlocked.Exchange(ref _referencesHiddenWithoutArt, 0);
        Interlocked.Exchange(ref _artSourceLogged, 0);
        Interlocked.Exchange(ref _unresolvedKeyLogged, 0);
    }

    internal void AddCellWithoutArtSource()
    {
        Interlocked.Increment(ref _cellsWithoutArtSource);
    }

    internal void AddCellWithoutDrawnKey()
    {
        Interlocked.Increment(ref _cellsWithoutDrawnKey);
    }

    internal void AddKeyWithoutModel()
    {
        Interlocked.Increment(ref _keysWithoutModel);
    }

    internal void AddReferenceKeptPerReference()
    {
        Interlocked.Increment(ref _referencesKeptPerReference);
    }

    internal void AddReferenceHiddenWithoutArt()
    {
        Interlocked.Increment(ref _referencesHiddenWithoutArt);
    }

    /// <summary>True for the first caller after a reset: that caller logs R6b step 1's cause.</summary>
    internal bool TryClaimArtSourceLog()
    {
        return Interlocked.Exchange(ref _artSourceLogged, 1) == 0;
    }

    /// <summary>True for the first caller after a reset: that caller logs the first key that does not resolve.</summary>
    internal bool TryClaimUnresolvedKeyLog()
    {
        return Interlocked.Exchange(ref _unresolvedKeyLogged, 1) == 0;
    }
}
