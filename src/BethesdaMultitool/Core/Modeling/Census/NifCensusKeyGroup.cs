using System.Text.Json.Nodes;

namespace BethesdaMultitool.Core.Modeling.Census;

/// <summary>
///     One key group of an animation data block as the census reads it: nif.xml <c>KeyGroup</c> (Num Keys,
///     Interpolation, Keys) or the quaternion keys of NiKeyframeData (Num Rotation Keys, Rotation Type, Quaternion Keys).
///     The counts and the key type are scalars every row keeps; the keys themselves are inline only while there are 64
///     or fewer.
/// </summary>
/// <param name="NumKeys">The stored key count.</param>
/// <param name="KeyType">The stored key type (nif.xml <c>KeyType</c>), or null when the group is empty.</param>
/// <param name="Keys">The inline keys, or null when the row summarized them.</param>
/// <param name="IsQuaternion">True for the rotation group's quaternion keys (a QuatKey has no tangents).</param>
internal sealed record NifCensusKeyGroup(long NumKeys, long? KeyType, JsonArray? Keys, bool IsQuaternion);
