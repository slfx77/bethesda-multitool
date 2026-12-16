using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;
using BethesdaMultitool.Core.Utils;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Appearance.Scanning;

/// <summary>Collects the face shape of a Fallout 4 or 76 person: pairs of FMRI and FMRS, and FMIN.</summary>
internal sealed class Fallout4FaceShapeReader
{
    private readonly List<Fallout4FaceRegion> _regions = [];
    private uint? _region;
    private float _strength = 1f;

    /// <summary>The face shape of the fields read so far; null when they change no region.</summary>
    internal Fallout4FaceShape? Shape => _regions.Count == 0 ? null : new Fallout4FaceShape(_regions, _strength);

    /// <summary>Reads one field; others than the three are passed over.</summary>
    /// <param name="signature">The field's signature.</param>
    /// <param name="data">The field's bytes.</param>
    /// <param name="bigEndian">Whether the record is big-endian.</param>
    internal void Add(string signature, byte[] data, bool bigEndian)
    {
        switch (signature)
        {
            case "FMRI" when data.Length == 4:
                _region = BinaryUtils.ReadUInt32(data, 0, bigEndian);
                break;
            // Nine floats: the move, the turn, the size and two that the game does not read.
            case "FMRS" when data.Length >= 28 && _region is { } id:
                var values = Enumerable.Range(0, 7).Select(index => BinaryUtils.ReadFloat(data, index * 4, bigEndian)).ToArray();
                if (values.All(float.IsFinite))
                {
                    _regions.Add(new Fallout4FaceRegion(id, new Vector3(values[0], values[1], values[2]),
                        new Vector3(values[3], values[4], values[5]), values[6]));
                }
                _region = null;
                break;
            case "FMIN" when data.Length == 4 && BinaryUtils.ReadFloat(data, 0, bigEndian) is var strength &&
                             float.IsFinite(strength):
                _strength = strength;
                break;
        }
    }
}
