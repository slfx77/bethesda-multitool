using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Esm.Models.World;

namespace BethesdaMultitool.Core.Formats.Tes3;

/// <summary>
///     Folds the CELL records of two Morrowind (TES3) collections as a later plugin's cells fold into an earlier
///     one's. A TES3 cell has no FormID: an exterior cell is identified by its grid (DATA x, y) and an interior by its
///     NAME (compared ignoring case, as the app compares TES3 ids and as the door lookup
///     <see cref="Tes3RecordParser.ResolveTeleportDestination" /> matches a DNAM). A later file's CELL with the same
///     identity overrides the earlier one: its header fields win where it has them and the two cells' references and
///     terrain merge by <see cref="RecordCollection.MergeCellPair" />, the rule every other game's cell override
///     already takes (its references are kept as that rule keeps them: an override's reference replaces the base's
///     only under the same FormID, which two TES3 files' references never share, so both files' references stay).
///     Inferred, not read in Morrowind.exe: the GOTY Xbox master, Bethesda's own merge of the three masters, holds
///     exactly the set this rule gives (the same 1,559 grids and 1,328 names).
///     <para>
///         The load-order merge gives every plugin its own synthetic FormIDs (<c>Tes3LoadOrderNamespacer</c>),
///         so a merge by FormID alone kept each plugin's copy of a cell apart: with Morrowind.esm, Tribunal.esm and
///         Bloodmoon.esm the exterior world listed 1,595 cells where the game has 1,559 grids, and Interiors 1,340
///         where it has 1,328 names (the GOTY Xbox master, Bethesda's own merge of the three, holds 1,559 and 1,328;
///         MW-MERGED-CELLS/tools/measure_cells.out.txt).
///     </para>
///     <para>
///         Which file is later is read from the load stamp, a synthetic FormID's high byte (the load index the
///         namespacer gave it), not from which side of the merge a cell came: the Records and Dialogue tabs merge the
///         Load Order UNDER the opened file (<c>loadOrderRecords.MergeWith(primary)</c>) and Explore &gt; Maps over it,
///         so the stamp makes the three views fold every cell the same way, as the TES3 dialogue merge orders files
///         by stamp (<see cref="Tes3DialogueTreeBuilder" />). Two cells of one stamp fold in merge order, the overlay
///         winning, as <see cref="RecordCollection.MergeWith" /> states. The folded cell keeps the EARLIER cell's
///         FormID, as a TES4-family override keeps its master's: a door of the earlier file keeps leading to it, and
///         a door that led to the later file's own copy is pointed at the kept FormID.
///     </para>
///     <para>
///         Ours, not read in Morrowind.exe: the header rule (each field the later file stores wins; a field it
///         does not store stays). On the three masters the 33 cells more than one file holds have the same NAME, DATA
///         flags, region and water in every file, so the masters cannot tell the later-wins rule from the
///         earlier-wins one. Every CELL stores NAME and DATA, so the later file's name and flags win even where its
///         NAME is empty: an exterior then reads as its "[x,y]" id and leaves its town's marker (OpenMW 0.51's cell
///         store replaces both too, Store&lt;ESM::Cell&gt;::load). A cell that matches an earlier one by FormID folds
///         as before (two collections that were not namespaced), whatever its grid or name.
///     </para>
/// </summary>
internal static class Tes3CellMerge
{
    /// <summary>
    ///     The cells of <paramref name="baseList" /> then <paramref name="overlay" />, each identity once, in
    ///     first-seen order. <paramref name="carryBaseTerrain" /> is passed to
    ///     <see cref="RecordCollection.MergeCellPair" /> with the earlier cell as its base.
    /// </summary>
    internal static List<CellRecord> MergeCells(
        List<CellRecord> baseList, List<CellRecord> overlay, bool carryBaseTerrain)
    {
        var folding = new CellFolding(baseList.Count + overlay.Count, carryBaseTerrain);
        foreach (var cell in baseList)
        {
            folding.Add(cell);
        }

        foreach (var cell in overlay)
        {
            folding.Add(cell);
        }

        return folding.Finish();
    }

    /// <summary>
    ///     Gives the shared Morrowind exterior worldspace (<see cref="WorldspaceRecord.Tes3SyntheticExteriorFormId" />)
    ///     the folded exterior cells of <paramref name="cells" />, in their order, and map corners that span them, as
    ///     <see cref="RecordCollection.RelinkWorldspaceCells" /> does; the FormID-keyed worldspace merge would list
    ///     each plugin's copy of a cell. Returns a new list; other worldspaces are kept as they are.
    /// </summary>
    internal static List<WorldspaceRecord> RelinkExteriorWorldspace(
        List<WorldspaceRecord> worldspaces, List<CellRecord> cells)
    {
        var relinked = new List<WorldspaceRecord>(worldspaces.Count);
        foreach (var ws in worldspaces)
        {
            if (ws.FormId != WorldspaceRecord.Tes3SyntheticExteriorFormId)
            {
                relinked.Add(ws);
                continue;
            }

            var exterior = cells.Where(cell => cell.WorldspaceFormId == ws.FormId).ToList();
            relinked.Add((ws with { Cells = exterior }).WithMorrowindExteriorBounds(exterior));
        }

        return relinked;
    }

    /// <summary>The grid of an exterior cell; null for an interior or a cell without both coordinates.</summary>
    private static (int X, int Y)? Grid(CellRecord cell)
    {
        return !cell.IsInterior && cell.GridX is { } x && cell.GridY is { } y ? (x, y) : null;
    }

    /// <summary>
    ///     The NAME of an interior cell (the parser keeps it as the full name); null for an exterior or no name.
    /// </summary>
    private static string? InteriorName(CellRecord cell)
    {
        return cell.IsInterior && !string.IsNullOrEmpty(cell.FullName) ? cell.FullName : null;
    }

    /// <summary>The load stamp of a synthetic TES3 FormID: its high byte, the load index (Tes3FormIdScheme).</summary>
    private static uint Stamp(CellRecord cell)
    {
        return cell.FormId >> 24;
    }

    /// <summary>One merge's state: the folded cells and where each FormID, grid and interior name sits.</summary>
    private sealed class CellFolding
    {
        private readonly bool _carryBaseTerrain;
        private readonly List<CellRecord> _cells;

        /// <summary>The FormID of each later cell folded away, to the FormID its fold kept.</summary>
        private readonly Dictionary<uint, uint> _retired = [];

        private readonly Dictionary<uint, int> _slotByFormId;
        private readonly Dictionary<(int X, int Y), int> _slotByGrid;
        private readonly Dictionary<string, int> _slotByName = new(StringComparer.OrdinalIgnoreCase);

        internal CellFolding(int capacity, bool carryBaseTerrain)
        {
            _carryBaseTerrain = carryBaseTerrain;
            _cells = new List<CellRecord>(capacity);
            _slotByFormId = new Dictionary<uint, int>(capacity);
            _slotByGrid = new Dictionary<(int X, int Y), int>(capacity);
        }

        internal void Add(CellRecord cell)
        {
            var slot = FindSlot(cell);
            if (slot < 0)
            {
                _cells.Add(cell);
                Register(cell, _cells.Count - 1);
                return;
            }

            var existing = _cells[slot];
            var (earlier, later) = Stamp(cell) < Stamp(existing) ? (cell, existing) : (existing, cell);
            var folded = RecordCollection.MergeCellPair(earlier, later, _carryBaseTerrain) with
            {
                FormId = earlier.FormId,
                Tes3WeatherRegion = later.Tes3WeatherRegion ?? earlier.Tes3WeatherRegion
            };

            Unregister(existing, slot);
            _cells[slot] = folded;
            Register(folded, slot);
            if (later.FormId != 0 && later.FormId != earlier.FormId)
            {
                _retired[later.FormId] = earlier.FormId;
                _slotByFormId[later.FormId] = slot;
            }
        }

        /// <summary>
        ///     The folded cells, every door that led to a folded-away cell pointed at the cell its fold kept.
        /// </summary>
        internal List<CellRecord> Finish()
        {
            if (_retired.Count == 0)
            {
                return _cells;
            }

            for (var i = 0; i < _cells.Count; i++)
            {
                var cell = _cells[i];
                List<PlacedReference>? redirected = null;
                for (var j = 0; j < cell.PlacedObjects.Count; j++)
                {
                    var reference = cell.PlacedObjects[j];
                    if (reference.DestinationCellFormId is not { } destination || !_retired.ContainsKey(destination))
                    {
                        continue;
                    }

                    redirected ??= new List<PlacedReference>(cell.PlacedObjects);
                    redirected[j] = reference with { DestinationCellFormId = Kept(destination) };
                }

                if (redirected is not null)
                {
                    _cells[i] = cell with { PlacedObjects = redirected };
                }
            }

            return _cells;
        }

        /// <summary>
        ///     The FormID a folded-away FormID now lives under. A chain forms when a kept cell is itself folded into a
        ///     cell of a lower stamp (the Load Order merged first, then the opened file under it); the walk is bounded
        ///     by the map's size.
        /// </summary>
        private uint Kept(uint formId)
        {
            for (var step = 0; step < _retired.Count && _retired.TryGetValue(formId, out var next); step++)
            {
                formId = next;
            }

            return formId;
        }

        private int FindSlot(CellRecord cell)
        {
            if (cell.FormId != 0 && _slotByFormId.TryGetValue(cell.FormId, out var byFormId))
            {
                return byFormId;
            }

            if (Grid(cell) is { } grid && _slotByGrid.TryGetValue(grid, out var byGrid))
            {
                return byGrid;
            }

            return InteriorName(cell) is { } name && _slotByName.TryGetValue(name, out var byName) ? byName : -1;
        }

        private void Register(CellRecord cell, int slot)
        {
            if (cell.FormId != 0)
            {
                _slotByFormId[cell.FormId] = slot;
            }

            if (Grid(cell) is { } grid)
            {
                _slotByGrid.TryAdd(grid, slot);
            }
            else if (InteriorName(cell) is { } name)
            {
                _slotByName.TryAdd(name, slot);
            }
        }

        /// <summary>
        ///     Drops the grid or name key of the cell a slot held, so a fold that changed it (a FormID match across
        ///     identities) cannot keep pointing a later cell of the old identity at this slot. The FormID keys stay.
        /// </summary>
        private void Unregister(CellRecord cell, int slot)
        {
            if (Grid(cell) is { } grid)
            {
                if (_slotByGrid.TryGetValue(grid, out var gridSlot) && gridSlot == slot)
                {
                    _slotByGrid.Remove(grid);
                }
            }
            else if (InteriorName(cell) is { } name && _slotByName.TryGetValue(name, out var nameSlot) &&
                     nameSlot == slot)
            {
                _slotByName.Remove(name);
            }
        }
    }
}
