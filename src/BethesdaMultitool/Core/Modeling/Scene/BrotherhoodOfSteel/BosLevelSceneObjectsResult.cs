namespace BethesdaMultitool.Core.Modeling.Scene.BrotherhoodOfSteel;

/// <summary>What the placed-object pass of one level read built (<see cref="BosLevelSceneObjects.Build" />).</summary>
internal sealed class BosLevelSceneObjectsResult
{
    /// <summary>A result with no drawn-class placement (no placement list, or none of class 1, 2, 3 or 13).</summary>
    public static BosLevelSceneObjectsResult Empty { get; } = new()
    {
        Outcomes = [],
        Documents = [],
        MarkerClasses = new SortedDictionary<uint, int>(),
        ResidentClumps = []
    };

    /// <summary>Every placement of a drawn-class record, in placement-list order.</summary>
    public required IReadOnlyList<BosLevelSceneObjectOutcome> Outcomes { get; init; }

    /// <summary>Every distinct (mesh tag, texture tag) pair met, drawn or not, in first-use order.</summary>
    public required IReadOnlyList<BosLevelSceneObjectDocument> Documents { get; init; }

    /// <summary>
    ///     The record placements of every other class (0 actors, 6 effects, 12 debris sets, ...), by class: markers only.
    /// </summary>
    public required IReadOnlyDictionary<uint, int> MarkerClasses { get; init; }

    /// <summary>The resident clumps searched, in load order (empty when nothing was searched).</summary>
    public required IReadOnlyList<string> ResidentClumps { get; init; }

    /// <summary>The level's vertices after the objects: the world's and every drawn object document's.</summary>
    public long Vertices { get; init; }

    /// <summary>The level's texels after the objects: the world's and every bound object texture's.</summary>
    public long Texels { get; init; }

    /// <summary>Object texture images a conversion read decoded.</summary>
    public int TexturesDecoded { get; init; }

    /// <summary>True when the level has no placement of a drawn-class record: the reader then adds no object row.</summary>
    public bool IsEmpty => Outcomes.Count == 0;

    /// <summary>The placed outcomes, in placement-list order.</summary>
    public IEnumerable<BosLevelSceneObjectOutcome> Placed => Outcomes.Where(static outcome => outcome.IsPlaced);
}
