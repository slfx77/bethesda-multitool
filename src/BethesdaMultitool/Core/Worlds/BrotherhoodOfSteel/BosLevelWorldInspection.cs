using System.Globalization;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using Slfx77.Multitool.Core.Maps;
using Slfx77.Multitool.Core.Worlds;

namespace BethesdaMultitool.Core.Worlds.BrotherhoodOfSteel;

/// <summary>
///     What the world viewer's Inspection panel shows for a Brotherhood of Steel scene element, and the presentation that
///     carries it.
/// </summary>
/// <remarks>
///     A Brotherhood of Steel scene places one element, the level's composed geometry
///     (<see cref="BosLevelWorldIds.GeometryElement" />), described by its long name and directory code, its level file, the
///     console the scene reader chose from the world's content, its world and placement counts, how the ground, the walls
///     and the walk are taken and what of the engine's walk the world view cannot reproduce, what the 3D view leaves out and
///     where the scene opened; any other identity has no scene element and no description. Property names are English, as
///     the World tab's are.
/// </remarks>
internal static class BosLevelWorldInspection
{
    /// <summary>The category the composed geometry is described under.</summary>
    public const string GeometryCategory = "Level geometry";

    /// <summary>How the scene's ground is taken.</summary>
    public const string Ground =
        "the engine's radius floor search at 22.68 (SLUS_205.39 0x001A98A0, the player's ground at spawn 0x00143EE4 and " +
        "after every physics substep 0x00181FA4): the highest walkable sample (obstruction and skip bits clear) whose " +
        "corner lies within 22.68 of the column, whatever the feet's height; drawn as the collision terraces " +
        "(scene.collision), turned off by default";

    /// <summary>What blocks the walk.</summary>
    public const string Walls =
        "the engine's swept circle at 22.68 over the ground samples (0x001A9F38 from 0x00182840): every obstruction " +
        "sample, and every sample 12 or more above the floor under the feet, stops the move at its first contact, and " +
        "the rest slides along it; a move ending where the floor is more than 12 above the feet is refused " +
        "(0x00181FAC); no drawn geometry and no ceiling, as in the engine";

    /// <summary>What the 3D view does not draw.</summary>
    public const string NotDrawn =
        "the 2D map (the PS2 automap is not decoded), the actors' animation (bind pose), the environment reflection, " +
        "the water's ripple; the placement markers are non-drawing nodes (scene.markers)";

    /// <summary>The scene presentation of an entry, describing its one geometry element.</summary>
    /// <param name="entry">The entry, which offers a scene.</param>
    /// <param name="scene">The entry's scene (<see cref="BosLevelWorldSceneBuilder" />).</param>
    /// <returns>The presentation.</returns>
    public static WorldScenePresentation ScenePresentation(WorldEntry entry, BosLevelWorldSceneResult scene)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(scene);
        return new WorldScenePresentation(entry, scene.Document)
        {
            DescribeElement = element => DescribeSceneElement(entry, scene, element)
        };
    }

    /// <summary>A scene element's inspection details, or null for an identity the scene does not place.</summary>
    /// <param name="entry">The entry the scene belongs to.</param>
    /// <param name="scene">The scene.</param>
    /// <param name="elementId">The element identity.</param>
    /// <returns>The geometry's details, or null.</returns>
    public static MapInspectionDetails? DescribeSceneElement(WorldEntry entry, BosLevelWorldSceneResult scene,
        ulong elementId)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(scene);
        if (elementId != BosLevelWorldIds.GeometryElement)
        {
            return null;
        }

        var culture = CultureInfo.InvariantCulture;
        var level = scene.Level;
        var summary = level.Summary;
        var world = level.World;
        var placements = level.Placements is { } list
            ? string.Create(culture, $"{list.Entries.Count} entries, {list.Entries.Count(static p => p.IsPosition)} of them positions")
            : "none read: " + level.PlacementProblem;
        var properties = new List<KeyValuePair<string, string>>(13)
        {
            Property("Category", GeometryCategory),
            Property("Level", summary.Label),
            Property("Level file", summary.Directory.DataFilePath),
            Property("Console", level.Level.Platform == BosPlatform.Ps2 ? "PS2" : "Xbox"),
            Property("World", string.Create(culture,
                $"{world.Elements.Count} elements, {world.Ground.Records.Count} ground records")),
            Property("Placements", placements),
            Property("Ground", Ground),
            Property("Walls", Walls),
            Property("Walk", BosLevelWorldWalkMotion.Summary),
            Property("Walk not reproduced", BosLevelWorldWalkMotion.NotReproduced),
            Property("Not drawn", NotDrawn),
            Property("Opens at", scene.Start.Describe()),
            Property("Element ID", "0x" + elementId.ToString("X16", culture))
        };
        return new MapInspectionDetails(entry.Label, properties);
    }

    private static KeyValuePair<string, string> Property(string name, string value)
    {
        return new KeyValuePair<string, string>(name, value);
    }
}
