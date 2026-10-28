using BethesdaMultitool.Core.Modeling.Scene.BrotherhoodOfSteel;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Worlds;

namespace BethesdaMultitool.Core.Worlds.BrotherhoodOfSteel;

/// <summary>
///     What the world source keeps of one level's parts (bos-level-instances, design 3.B.4): the part documents by model
///     key, the scene's instances and the element table, never the scene reader's loaded inputs.
/// </summary>
/// <remarks>
///     <para>
///         <b>Documents</b> (<see cref="BosLevelWorldIds" /> model keys): <c>&lt;level&gt;#world</c> the world part with its
///         <c>scene.markers</c> set, <c>&lt;level&gt;#ground</c> the ground part with its <c>scene.collision</c> set (when the
///         level draws a ground record), and <c>&lt;level&gt;#object/&lt;document&gt;</c> every drawn object, actor and weapon
///         document (<see cref="BosLevelSceneParts" />). The presenter's model loads and the top view resolve their keys here,
///         so a level is read once between the 2D and the 3D view.
///     </para>
///     <para>
///         <b>Memory</b> (review D-22; measured at integration, design 4.A.8). The documents are the Preview read's
///         (decoded textures), one level at a time, a copy beside the presenter's own composition, as Package A's cached model
///         was; the scene reader's inputs (the loaded clumps, read whole on a disc image) are dropped once the documents,
///         instances and table are built, so the bare level key, which no view asks for, is composed by a fresh read
///         (<see cref="BosLevelWorldSource.LoadModelAsync" />).
///     </para>
/// </remarks>
internal sealed class BosLevelWorldParts
{
    private BosLevelWorldParts(string levelId, IReadOnlyDictionary<string, ModelDocument> documents,
        IReadOnlyList<WorldSceneInstance> instances, BosLevelWorldElementTable elements)
    {
        LevelId = levelId;
        Documents = documents;
        Instances = instances;
        Elements = elements;
    }

    /// <summary>The level's identity.</summary>
    public string LevelId { get; }

    /// <summary>The part documents by model key (see the type remarks).</summary>
    public IReadOnlyDictionary<string, ModelDocument> Documents { get; }

    /// <summary>The scene's instances (<see cref="BosLevelWorldSceneBuilder.Instances" />).</summary>
    public IReadOnlyList<WorldSceneInstance> Instances { get; }

    /// <summary>The scene's element table.</summary>
    public BosLevelWorldElementTable Elements { get; }

    /// <summary>What the world source keeps of one read's parts (see the type remarks).</summary>
    /// <param name="levelId">The level's identity.</param>
    /// <param name="parts">The scene reader's parts.</param>
    /// <param name="cancellationToken">Checked between steps.</param>
    /// <returns>The kept parts.</returns>
    public static BosLevelWorldParts From(string levelId, BosLevelSceneParts parts,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(levelId);
        ArgumentNullException.ThrowIfNull(parts);
        var documents = new Dictionary<string, ModelDocument>(StringComparer.Ordinal)
        {
            [BosLevelWorldIds.WorldModel(levelId)] = parts.WorldDocumentForView
        };
        if (parts.GroundDocumentForView is { } ground)
        {
            documents[BosLevelWorldIds.GroundModel(levelId)] = ground;
        }

        foreach (var document in parts.Objects.Documents)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (document.Document is { } model)
            {
                documents[BosLevelWorldIds.ObjectModel(levelId, model.Name)] = model;
            }
        }

        var instances = BosLevelWorldSceneBuilder.Instances(levelId, parts, cancellationToken);
        var elements = BosLevelWorldElementTable.Build(parts, cancellationToken);
        return new BosLevelWorldParts(levelId, documents, instances, elements);
    }
}
