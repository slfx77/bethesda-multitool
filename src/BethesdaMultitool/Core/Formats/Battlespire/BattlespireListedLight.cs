using System.Numerics;

namespace BethesdaMultitool.Core.Formats.Battlespire;

/// <summary>
///     One light on a placed mesh's light list (<c>sub_af582</c>, <see cref="BattlespirePointLighting.TryList" />): the
///     light and its position in the mesh's own frame, relative to the mesh's origin, in BS6 units.
/// </summary>
/// <param name="Light">The light.</param>
/// <param name="Local">Its position in the mesh's frame.</param>
internal readonly record struct BattlespireListedLight(BattlespirePointLight Light, Vector3 Local);
