using System.Numerics;

namespace BethesdaMultitool.Core.Actors.Dialogue;

/// <summary>
///     An actor's FaceGen shape for one part: a displacement for every vertex of the TRI's V+K domain, with the caller's
///     statement of where it came from.
/// </summary>
/// <remarks>
///     <para>
///         Shared docs/m5-lip-clock-binding.md:113-117 requires the statistical (blink, squint and look) records to act
///         in the actor-shaped V+K reference domain before skinning. With a shape, the rig measures statistical deltas
///         between displaced targets and displaced base vertices, and adds the first V displacements to the bound rest
///         pose, the way the renderer applies pre-skin FaceGen deltas. Without one, both use the TRI's unshaped
///         coordinates and the part report says so.
///     </para>
///     <para>
///         The rig does not evaluate EGM coefficients or prove their basis; the caller owns that claim and names it
///         in <see cref="Provenance" />.
///     </para>
/// </remarks>
public sealed class ActorSpeechShape
{
    private readonly Vector3[] _displacements;

    /// <summary>Copies the displacements.</summary>
    /// <param name="displacements">One finite displacement per V+K vertex, base vertices first.</param>
    /// <param name="provenance">Where the displacements came from, for reports; for example an EGM path and coefficient source.</param>
    /// <exception cref="ArgumentException">The provenance is blank or a displacement is not finite.</exception>
    public ActorSpeechShape(ReadOnlySpan<Vector3> displacements, string provenance)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(provenance);
        foreach (var displacement in displacements)
        {
            if (!float.IsFinite(displacement.X) || !float.IsFinite(displacement.Y) || !float.IsFinite(displacement.Z))
            {
                throw new ArgumentException("Every shape displacement must be finite.", nameof(displacements));
            }
        }

        _displacements = displacements.ToArray();
        Provenance = provenance;
    }

    /// <summary>The copied V+K displacements, base vertices first.</summary>
    public ReadOnlyMemory<Vector3> Displacements => _displacements;

    /// <summary>The caller's statement of the displacements' source.</summary>
    public string Provenance { get; }
}
