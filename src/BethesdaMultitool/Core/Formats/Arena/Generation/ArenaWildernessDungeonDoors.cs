namespace BethesdaMultitool.Core.Formats.Arena.Generation;

/// <summary>Every wilderness dungeon door around one city, as <see cref="ArenaWildernessDungeonFinder.Find" /> finds them.</summary>
/// <param name="Record">The city's location record (1194:3B84), whose +0x34 dword seeds every door's dungeon.</param>
/// <param name="InfName">The wilderness .INF of the city's climate in clear weather, whose ITEM[15] is the door flat.</param>
/// <param name="DoorWord">The MAP1 word of the door, <c>0x8000 | ITEM[15]</c>.</param>
/// <param name="Doors">Every door, in grid order (row-major), then in voxel order within its chunk.</param>
internal sealed record ArenaWildernessDungeonDoors(
    ArenaLocationRecord Record,
    string InfName,
    ushort DoorWord,
    IReadOnlyList<ArenaWildernessDungeonDoor> Doors)
{
    /// <summary>The city record's +0x34 dword (<see cref="ArenaWildernessDungeonSeed.CityWord" />).</summary>
    public uint CityWord => ArenaWildernessDungeonSeed.CityWord(Record);

    /// <summary>The doors entered with a window corner of -1 (<see cref="ArenaWildernessDungeonDoor.IsEdge" />).</summary>
    public int EdgeDoors => Doors.Count(static door => door.IsEdge);
}
