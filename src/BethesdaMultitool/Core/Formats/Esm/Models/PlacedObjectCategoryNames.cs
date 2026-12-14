namespace BethesdaMultitool.Core.Formats.Esm.Models;

/// <summary>
///     The names a placed-object category is shown by: the world map's legend and a placed reference's Category row and
///     title in the Records panel.
/// </summary>
internal static class PlacedObjectCategoryNames
{
    /// <summary>The category's name, its enum name where no other is given.</summary>
    /// <param name="category">The category.</param>
    /// <returns>The name shown.</returns>
    internal static string DisplayName(PlacedObjectCategory category) => category switch
    {
        PlacedObjectCategory.Npc => "NPC",
        PlacedObjectCategory.MapMarker => "Map Marker",
        PlacedObjectCategory.Landscape => "Landscape",
        PlacedObjectCategory.Plants => "Plants",
        PlacedObjectCategory.Effects => "Effects",
        PlacedObjectCategory.Vehicles => "Vehicles",
        PlacedObjectCategory.Traps => "Traps",
        PlacedObjectCategory.Sky => "Sky",
        PlacedObjectCategory.Tree => "Trees",
        _ => category.ToString()
    };
}
