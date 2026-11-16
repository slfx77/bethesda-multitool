namespace BethesdaMultitool.Core.Formats.Travels;

/// <summary>
///     One dungeon's display name. From Stormhold's <c>dungnamesin.dat</c> it is two lines: the game
///     prints the pair stacked ("Dungeon"/"Camp", "North"/"Slope", "Varus'"/"Victory"). From a class
///     file's string list (Dawnstar, <see cref="TravelsDungeonNameTable.ClassPath" />) it is ONE string,
///     held as the first line with an empty second line: the game wraps it by pixel width at run time.
/// </summary>
/// <param name="Id">1-based dungeon id, matching <see cref="TravelsDungeonLink.Id" />.</param>
/// <param name="FirstLine">The upper line.</param>
/// <param name="SecondLine">The lower line.</param>
internal sealed record TravelsDungeonName(int Id, string FirstLine, string SecondLine);
