using System.Globalization;
using Slfx77.Multitool.Core.Assets;
using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Core.Modeling.Scene.Travels;

/// <summary>
///     The source census of one Stormhold or Dawnstar map (travels-export): the record's line, then every cell in the
///     engine's order (x outer, y inner), each classified by what the document makes of it.
/// </summary>
/// <remarks>
///     <para>
///         Identities <c>line</c> and <c>cell:&lt;x&gt;,&lt;y&gt;</c>; kinds <c>bmt.travels.cells/1</c>, <c>open</c>
///         (0), <c>rock</c> (1), <c>special</c> (8) and <c>person</c> (32), the only values the record admits. Every
///         element is Typed: the line decides the game, the map and the size, and every cell is in the document, as rock
///         or as floor. The special cell and a person's cell carry a reason, since the document draws them as floor and
///         the cell models nothing of what stands there (a person's card, where one stands, is a node of its own);
///         they are not Dropped, which would mean "left out of the document".
///     </para>
///     <para>
///         A dungeon gives 1,226 elements and the hub 362, far below <see cref="ModelSourceCoverage.MaximumElements" />.
///     </para>
/// </remarks>
internal static class TravelsDungeonSceneCoverage
{
    /// <summary>The census evidence.</summary>
    public const string CensusEvidence =
        "the map's generated cells as the entry serves them (the bmt.travels.cells/1 line, then size x size cell " +
        "bytes, x outer, y inner); no file of the game holds a cell. The model draws a cell with the rock bit as " +
        "solid and every other cell as floor: its mesh is a model of that space, not the game's art as polygons";

    private const string SpecialReason =
        "drawn as floor, as every cell without the rock bit; what the game does on its special cell (a warp: in " +
        "Dawnstar to the town, in Stormhold to the camp) is not modeled";

    private const string PersonReason =
        "drawn as floor, as every cell without the rock bit; the person who stands there is not part of the cell " +
        "(a card shows the person where the install holds a card picture for them)";

    /// <summary>The census and its classification (see the type remarks).</summary>
    /// <param name="source">The map's reference.</param>
    /// <param name="cells">The record, as the read parsed it.</param>
    /// <param name="cancellationToken">Observed per column.</param>
    /// <returns>The coverage.</returns>
    /// <exception cref="InvalidDataException">A cell holds a value the record does not admit.</exception>
    public static ModelSourceCoverage Build(AssetReference source, TravelsDungeonCells cells,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(cells);
        var count = 1 + cells.Size * cells.Size;
        var elements = new List<ModelSourceElement>(count) { new("line", TravelsDungeonSceneFormat.CellsMagic) };
        var classifications = new List<ModelSourceClassification>(count)
        {
            new("line", ModelSourceCoverageKind.Typed)
        };
        for (var x = 0; x < cells.Size; x++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            for (var y = 0; y < cells.Size; y++)
            {
                var identity = string.Create(CultureInfo.InvariantCulture, $"cell:{x},{y}");
                var value = cells.Cells[cells.Size * x + y];
                elements.Add(new ModelSourceElement(identity, Kind(value)));
                classifications.Add(Classify(identity, value));
            }
        }

        return new ModelSourceCoverage(source, CensusEvidence, elements, classifications, cancellationToken);
    }

    /// <summary>The kind of a cell value: 0 open, 1 rock, 8 the special cell, 32 a person's cell.</summary>
    private static string Kind(byte value)
    {
        return value switch
        {
            0 => "open",
            1 => "rock",
            8 => "special",
            32 => "person",
            _ => throw Unadmitted(value)
        };
    }

    /// <summary>A cell's classification: every cell Typed, the special and a person's cell with their reason.</summary>
    private static ModelSourceClassification Classify(string identity, byte value)
    {
        return value switch
        {
            0 or 1 => new ModelSourceClassification(identity, ModelSourceCoverageKind.Typed),
            8 => new ModelSourceClassification(identity, ModelSourceCoverageKind.Typed, SpecialReason),
            32 => new ModelSourceClassification(identity, ModelSourceCoverageKind.Typed, PersonReason),
            _ => throw Unadmitted(value)
        };
    }

    private static InvalidDataException Unadmitted(byte value)
    {
        return new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
            $"A map cell holds {value}; the cells record admits 0, 1, 8 and 32 only."));
    }
}
