using BethesdaMultitool.Core.Formats.Battlespire;

namespace BethesdaMultitool.Core.Modeling.Scene.Battlespire;

/// <summary>
///     The rows one lit level read draws (<see cref="Bs6SceneLighting" />), counted per placement and per drawn flat: with
///     the level's point lights, and without them (the ambient row alone, the near miss the lit rows are measured
///     against), and how many lights each face registers.
/// </summary>
internal sealed class Bs6SceneLightCensus
{
    private readonly int[] _facesByRegisteredLights = new int[BattlespirePointLighting.MaximumRegistered + 1];

    /// <summary>Drawn planes by the row they draw at, point lights included, over every placement.</summary>
    public SortedDictionary<int, int> PlanesByRow { get; } = new();

    /// <summary>Drawn planes by the row their ambient alone gives, over every placement.</summary>
    public SortedDictionary<int, int> PlanesByRowWithoutLights { get; } = new();

    /// <summary>Drawn flats by the row they draw at, point lights included.</summary>
    public SortedDictionary<int, int> FlatsByRow { get; } = new();

    /// <summary>Drawn flats by the row the ambient alone gives.</summary>
    public SortedDictionary<int, int> FlatsByRowWithoutLights { get; } = new();

    /// <summary>Faces whose own light is below 0x3F00, by how many point lights they register (0..5).</summary>
    public IReadOnlyList<int> FacesByRegisteredLights => _facesByRegisteredLights;

    /// <summary>Faces whose own light is 0x3F00, for which GAME.EXE registers no light.</summary>
    public int FacesAtFullLight { get; private set; }

    /// <summary>Drawn planes whose row the point lights raised.</summary>
    public int PlanesMoved { get; private set; }

    /// <summary>Drawn flats whose row the point lights raised.</summary>
    public int FlatsMoved { get; private set; }

    /// <summary>Placements counted.</summary>
    public int Placements { get; private set; }

    /// <summary>Placements whose mesh lists at least one point light.</summary>
    public int PlacementsReached { get; private set; }

    /// <summary>Drawn flats counted.</summary>
    public int Flats { get; private set; }

    /// <summary>Counts one placement and whether its mesh lists a light.</summary>
    /// <param name="listsLight">Whether the placement's mesh lists at least one light.</param>
    public void AddPlacement(bool listsLight)
    {
        Placements++;
        if (listsLight)
        {
            PlacementsReached++;
        }
    }

    /// <summary>Counts one drawn plane.</summary>
    /// <param name="row">The row it draws at.</param>
    /// <param name="baseRow">The row its ambient alone gives.</param>
    /// <param name="registered">How many lights it registered, or null when its own light is 0x3F00.</param>
    public void AddPlane(int row, int baseRow, int? registered)
    {
        PlanesByRow[row] = PlanesByRow.GetValueOrDefault(row) + 1;
        PlanesByRowWithoutLights[baseRow] = PlanesByRowWithoutLights.GetValueOrDefault(baseRow) + 1;
        if (registered is { } count)
        {
            _facesByRegisteredLights[count]++;
        }
        else
        {
            FacesAtFullLight++;
        }

        if (row != baseRow)
        {
            PlanesMoved++;
        }
    }

    /// <summary>Counts one drawn flat.</summary>
    /// <param name="row">The row it draws at.</param>
    /// <param name="baseRow">The row the ambient alone gives.</param>
    public void AddFlat(int row, int baseRow)
    {
        Flats++;
        FlatsByRow[row] = FlatsByRow.GetValueOrDefault(row) + 1;
        FlatsByRowWithoutLights[baseRow] = FlatsByRowWithoutLights.GetValueOrDefault(baseRow) + 1;
        if (row != baseRow)
        {
            FlatsMoved++;
        }
    }
}
