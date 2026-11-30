namespace BethesdaMultitool.Core.Actors.Preview;

/// <summary>
///     One direction a sprite actor can be shown facing, in the order its adapter lists them. An adapter lists its
///     directions clockwise as seen from above where the game's order is known (Fallout's six, clockwise from
///     north-east); where it is not read, the list is the stored order and the catalog's notes say so.
/// </summary>
/// <param name="Key">A stable key for tests and file names: <c>ne</c>, <c>se</c>, <c>view1</c>.</param>
/// <param name="Label">What the direction control shows: "South-east", "View 1".</param>
internal sealed record ActorSpriteDirection(string Key, string Label);
