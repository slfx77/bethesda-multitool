// SPDX-License-Identifier: 0BSD
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Utils;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Particles;

/// <summary>
///     The ribbon that each particle of a BSStripParticleSystem drags behind it: the streamers of Skyrim's word walls, wisps
///     and spells. The engine keeps one point for each sixtieth of a second and at most as long as the stored number of points
///     says (BSStripPSysData::LoadBinary, TESV.exe EB4BA0).
/// </summary>
/// <param name="MaxPoints">The stored number of points, which is also the length of the ribbon in sixtieths of a second.</param>
/// <param name="UpdateInterval">The seconds between two updates of the ribbon; every system of the game stores a thirtieth.</param>
internal sealed record ParticleRibbonDefinition(int MaxPoints, float UpdateInterval)
{
    /// <summary>The seconds that a new point waits for; until then the newest one moves with the particle.</summary>
    internal const float PointInterval = 1f / 60f;

    private const int StoredBytes = 11;

    /// <summary>How far back a ribbon reaches, in seconds.</summary>
    internal float Duration => MaxPoints * PointInterval;

    /// <summary>The length of the ring that holds the points: the engine adds three to the stored number.</summary>
    internal int RingLength => MaxPoints + 3;

    /// <summary>Reads the ribbon of a system, whose last values are the number of points, two cap sizes and a depth pass.</summary>
    /// <param name="data">The bytes of the model.</param>
    /// <param name="nif">Its blocks.</param>
    /// <param name="dataBlock">The block with the data of the system.</param>
    /// <param name="modifiers">The modifiers of the system; without the one that updates ribbons none ever grows.</param>
    /// <returns>The ribbon; null for a system of ordinary particles.</returns>
    internal static ParticleRibbonDefinition? Read(
        byte[] data, NifInfo nif, int dataBlock, IEnumerable<ParticleModifierDefinition> modifiers)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(nif);
        ArgumentNullException.ThrowIfNull(modifiers);
        if (dataBlock < 0 || dataBlock >= nif.Blocks.Count || nif.Blocks[dataBlock] is not { TypeName: "BSStripPSysData" } block ||
            block.Size < StoredBytes || block.DataOffset + block.Size > data.Length)
        {
            return null;
        }

        var points = BinaryUtils.ReadUInt16(data, block.DataOffset + block.Size - StoredBytes, nif.IsBigEndian);
        var update = modifiers.OfType<RibbonModifierDefinition>().FirstOrDefault(static modifier => modifier.Active);
        return new ParticleRibbonDefinition(points, update?.UpdateInterval ?? float.PositiveInfinity);
    }
}
