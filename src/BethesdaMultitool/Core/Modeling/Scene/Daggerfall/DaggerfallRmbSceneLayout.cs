using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace BethesdaMultitool.Core.Modeling.Scene.Daggerfall;

/// <summary>One cell of a location exterior's layout: an RMB block name at FALL.EXE's grid column and row.</summary>
/// <param name="BlockName">The block's entry name in BLOCKS.BSA (for example <c>RESIAL07.RMB</c>).</param>
/// <param name="Column">
///     load_city_blocks' column: the block's origin is X0 = column &lt;&lt; 12 (0 to
///     <see cref="DaggerfallRmbSceneUnits.MaximumGridSide" /> - 1).
/// </param>
/// <param name="Row">
///     load_city_blocks' row AFTER any row flip the caller's layout applies: the block's far edge is
///     Z0 = (row + 1) &lt;&lt; 12 (0 to <see cref="DaggerfallRmbSceneUnits.MaximumGridSide" /> - 1).
/// </param>
/// <param name="GroundShifted">
///     Whether FALL.EXE's stamp writes this cell's ground and scenery one tile row south: the stamp's test on the block's
///     far edge in the location (<see cref="DaggerfallRmbSceneGround.ShiftsGround" />, the location's Z + 4,096 (row + 1);
///     on retail the northmost row of a location with 8 block rows). The layout carries no location origin, so the caller
///     decides, as it decides the row order.
/// </param>
internal sealed record DaggerfallRmbSceneCell(string BlockName, int Column, int Row, bool GroundShifted = false);

/// <summary>
///     A location exterior's layout for <see cref="DaggerfallRmbSceneModelReader.ReadLocation" /> (cut-2 SCENE-3D plan,
///     slice S4): an ordered list of (block name, grid cell). The layout carries no naming rule and no row order: which RMB
///     a MAPS.BSA location names at which cell, and how FALL.EXE orders the rows (load_city_blocks' row flip,
///     0x1ED7A..0x1ED90), are the caller's to supply, from a rule read from the executable (open at slice S4).
/// </summary>
/// <remarks>
///     Validation: a non-blank name; 1 to <see cref="MaximumCells" /> cells; every cell's block name a non-blank basename
///     ending <c>.RMB</c>; its column and row inside [0, <see cref="DaggerfallRmbSceneUnits.MaximumGridSide" />); and no two
///     cells at the same (column, row). The layout's SHA-256 (<see cref="Sha256" />) is the scene's source identity: the
///     UTF-8 of the name and every cell (index, column, row, upper-case block name, and the block's own SHA-256 once read,
///     else <c>-</c>, then <c>,ground-shifted</c> for a cell whose ground is shifted), one line each, so two reads of one
///     layout over the same BLOCKS.BSA agree and a changed block or ground shift changes it.
/// </remarks>
internal sealed class DaggerfallRmbSceneLayout
{
    /// <summary>The most cells a layout may hold (16 x 16; retail locations hold at most 64).</summary>
    public const int MaximumCells = DaggerfallRmbSceneUnits.MaximumGridSide * DaggerfallRmbSceneUnits.MaximumGridSide;

    /// <summary>What a shifted cell's line of the identity text ends with (see the type remarks).</summary>
    private const string GroundShiftedMark = ",ground-shifted";

    private static readonly char[] PathSeparators = ['/', '\\'];

    /// <summary>Creates a validated layout (see the type remarks).</summary>
    /// <param name="name">The location's display name.</param>
    /// <param name="cells">The cells, in the order the caller's layout lists them.</param>
    /// <exception cref="ArgumentException">The layout breaks a rule of the type remarks.</exception>
    public DaggerfallRmbSceneLayout(string name, IReadOnlyList<DaggerfallRmbSceneCell> cells)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(cells);
        if (cells.Count is 0 or > MaximumCells)
        {
            throw new ArgumentException(string.Create(CultureInfo.InvariantCulture,
                $"A location layout holds 1 to {MaximumCells} cells; this one holds {cells.Count}."), nameof(cells));
        }

        var taken = new HashSet<(int Column, int Row)>();
        foreach (var cell in cells)
        {
            if (cell is null)
            {
                throw new ArgumentNullException(nameof(cells), "A location layout cell is null.");
            }

            Validate(cell);
            if (!taken.Add((cell.Column, cell.Row)))
            {
                throw new ArgumentException(string.Create(CultureInfo.InvariantCulture,
                    $"Two cells of the layout sit at column {cell.Column}, row {cell.Row}."), nameof(cells));
            }
        }

        Name = name;
        Cells = cells.ToArray();
    }

    /// <summary>The location's display name.</summary>
    public string Name { get; }

    /// <summary>The cells, in the caller's order; a cell's index is its placement prefix (<c>block:&lt;index&gt;/</c>).</summary>
    public IReadOnlyList<DaggerfallRmbSceneCell> Cells { get; }

    /// <summary>The layout's identity hash once its blocks are read (see the type remarks).</summary>
    /// <param name="blockHashes">Per cell, the SHA-256 of the block it resolved to, or null when it did not resolve.</param>
    /// <returns>The lowercase SHA-256.</returns>
    public string Sha256(IReadOnlyList<string?> blockHashes)
    {
        ArgumentNullException.ThrowIfNull(blockHashes);
        if (blockHashes.Count != Cells.Count)
        {
            throw new ArgumentException("One block hash per cell is required.", nameof(blockHashes));
        }

        var text = new StringBuilder();
        text.Append(Name).Append('\n');
        for (var i = 0; i < Cells.Count; i++)
        {
            var cell = Cells[i];
            text.Append(CultureInfo.InvariantCulture, $"{i},{cell.Column},{cell.Row},")
                .Append(cell.BlockName.ToUpperInvariant()).Append(',').Append(blockHashes[i] ?? "-");
            if (cell.GroundShifted)
            {
                text.Append(GroundShiftedMark);
            }

            text.Append('\n');
        }

        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString())));
    }

    private static void Validate(DaggerfallRmbSceneCell cell)
    {
        if (string.IsNullOrWhiteSpace(cell.BlockName) || cell.BlockName.IndexOfAny(PathSeparators) >= 0 ||
            !cell.BlockName.EndsWith(".RMB", StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException(
                "A layout cell names an RMB block by its BLOCKS.BSA basename ending .RMB, not '" + cell.BlockName + "'.",
                nameof(cell));
        }

        if (cell.Column is < 0 or >= DaggerfallRmbSceneUnits.MaximumGridSide ||
            cell.Row is < 0 or >= DaggerfallRmbSceneUnits.MaximumGridSide)
        {
            throw new ArgumentException(string.Create(CultureInfo.InvariantCulture,
                $"Cell ({cell.Column}, {cell.Row}) of '{cell.BlockName}' is outside the {DaggerfallRmbSceneUnits.MaximumGridSide} x " +
                $"{DaggerfallRmbSceneUnits.MaximumGridSide} grid."), nameof(cell));
        }
    }
}
