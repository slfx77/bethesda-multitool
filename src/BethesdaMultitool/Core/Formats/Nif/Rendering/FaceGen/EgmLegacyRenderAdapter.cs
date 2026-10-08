using System.Collections.ObjectModel;
using BethesdaMultitool.Core.Formats.FaceGen.Egm;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.FaceGen;

/// <summary>
///     Evaluates a strict <see cref="EgmDocument" /> with the renderer's long-standing coefficient policy. It is the only
///     EGM evaluator the NPC render, export and GUI paths use: <see cref="ComputeAccumulatedDeltas" /> for the pre-skin
///     base head and <see cref="ApplyInPlace" /> for attached parts.
/// </summary>
/// <remarks>
///     <para>
///         The policy is the one the retired <c>EgmParser</c> and <c>FaceGenMeshMorpher</c> evaluator applied (frozen as a
///         test-only oracle): the destination is the smaller of the requested and source vertex counts; each family uses the
///         shorter of its modes and its coefficients, symmetric before asymmetric and in source order; a coefficient whose
///         magnitude is below <c>1e-7</c> is skipped; each mode adds its packed component times (scale times coefficient),
///         one rounded addition per mode. <see cref="ComputeAccumulatedDeltas" /> sums into a zeroed buffer and returns null
///         unless some component exceeds <c>1e-9</c> in magnitude. <see cref="ApplyInPlace" /> adds the same contributions
///         directly to the part's positions, so each coordinate is rounded after every mode exactly as before; summing the
///         modes first and adding the total once would round differently.
///     </para>
///     <para>
///         This is a compatibility boundary, not a shape domain. It establishes no actor coefficient basis, TRI
///         correspondence or shape routing (see <see cref="EgmShapeDomain" />, which keeps tiny coefficients), and it is not
///         the packed-head policy of <see cref="FaceGenPackedHeadMorpher" />, which also skips small weighted scales and fans
///         deltas through a vertex map. The document keeps its source hash, basis key and reserved bytes; nothing is copied
///         into another representation.
///     </para>
///     <para>
///         Finite inputs whose sums stay finite give results bit-identical to the retired evaluator. Where that evaluator
///         would hand a non-finite coordinate to the mesh, or return no displacement at all because a NaN coefficient
///         poisoned every component, this adapter fails instead: a used coefficient that is NaN or infinite, a weighted
///         scale that overflows, or a result component that is not finite (for <see cref="ApplyInPlace" />, a coordinate
///         that was finite before and is not afterwards). A failed call publishes nothing and leaves caller positions
///         unchanged.
///     </para>
/// </remarks>
internal static class EgmLegacyRenderAdapter
{
    /// <summary>Coefficients with a smaller magnitude are skipped, as in the retired evaluator.</summary>
    private const float CoefficientCutoff = 1e-7f;

    /// <summary>A result with no component larger than this magnitude is reported as null, as in the retired evaluator.</summary>
    private const float SignificantDisplacement = 1e-9f;

    /// <summary>Components processed between cancellation checks.</summary>
    private const int CancellationInterval = 1024;

    /// <summary>Accumulates the legacy-compatible pre-skin displacement prefix of a strict EGM document.</summary>
    /// <param name="document">The strict source document; it is not modified.</param>
    /// <param name="symmetricCoefficients">
    ///     Symmetric coefficients in source mode order. An empty span (a null array converts to one) contributes nothing;
    ///     entries past the family's mode count are ignored and never inspected.
    /// </param>
    /// <param name="asymmetricCoefficients">Asymmetric coefficients, under the same rules.</param>
    /// <param name="nifVertexCount">The destination mesh's vertex count; the result covers the smaller of this and the source count.</param>
    /// <param name="cancellationToken">Cancellation, checked before allocation, per mode, every 1024 components and before returning.</param>
    /// <returns>A fresh flat XYZ array, or null when the destination is empty or no component exceeds 1e-9 in magnitude.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="document" /> is null.</exception>
    /// <exception cref="ArgumentException">A used coefficient is NaN or infinite.</exception>
    /// <exception cref="InvalidDataException">A weighted scale or an accumulated component is not finite.</exception>
    /// <exception cref="OperationCanceledException">Cancellation is requested; no partial result is returned.</exception>
    internal static float[]? ComputeAccumulatedDeltas(EgmDocument document, ReadOnlySpan<float> symmetricCoefficients,
        ReadOnlySpan<float> asymmetricCoefficients, int nifVertexCount, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(document);
        cancellationToken.ThrowIfCancellationRequested();
        var vertexCount = Math.Min(nifVertexCount, document.VertexCount);
        if (vertexCount <= 0)
        {
            return null;
        }

        var deltas = new float[checked(vertexCount * 3)];
        Accumulate(deltas, document.SymmetricModes, symmetricCoefficients, nameof(symmetricCoefficients),
            cancellationToken);
        Accumulate(deltas, document.AsymmetricModes, asymmetricCoefficients, nameof(asymmetricCoefficients),
            cancellationToken);
        var significant = false;
        for (var start = 0; start < deltas.Length; start += CancellationInterval)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var end = Math.Min(start + CancellationInterval, deltas.Length);
            for (var index = start; index < end; index++)
            {
                if (!float.IsFinite(deltas[index]))
                {
                    throw new InvalidDataException("EGM pre-skin accumulation produced a non-finite displacement.");
                }

                significant |= MathF.Abs(deltas[index]) > SignificantDisplacement;
            }
        }

        cancellationToken.ThrowIfCancellationRequested();
        return significant ? deltas : null;
    }

    /// <summary>
    ///     Adds the legacy-compatible contribution of a strict EGM document to an attached part's own positions, mode by
    ///     mode, as the retired in-place evaluator did.
    /// </summary>
    /// <param name="document">The strict source document; it is not modified.</param>
    /// <param name="positions">
    ///     The part's flat XYZ positions, in the EGM's coordinate space. Only the prefix covering the smaller of
    ///     <paramref name="destinationVertexCount" /> and the source vertex count changes, and only when the call succeeds.
    /// </param>
    /// <param name="destinationVertexCount">The part's vertex count; at most <c>positions.Length / 3</c>.</param>
    /// <param name="symmetricCoefficients">
    ///     Symmetric coefficients in source mode order, under the rules of <see cref="ComputeAccumulatedDeltas" />.
    /// </param>
    /// <param name="asymmetricCoefficients">Asymmetric coefficients, under the same rules.</param>
    /// <param name="cancellationToken">Cancellation, checked before copying, per mode, every 1024 components and before publishing.</param>
    /// <returns>The number of vertices whose positions were updated; zero for an empty destination.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="document" /> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="destinationVertexCount" /> exceeds the positions supplied.</exception>
    /// <exception cref="ArgumentException">A used coefficient is NaN or infinite.</exception>
    /// <exception cref="InvalidDataException">A weighted scale overflows, or a finite coordinate would become non-finite.</exception>
    /// <exception cref="OperationCanceledException">Cancellation is requested; the positions are unchanged.</exception>
    internal static int ApplyInPlace(EgmDocument document, Span<float> positions, int destinationVertexCount,
        ReadOnlySpan<float> symmetricCoefficients, ReadOnlySpan<float> asymmetricCoefficients,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(destinationVertexCount, positions.Length / 3);
        cancellationToken.ThrowIfCancellationRequested();
        var vertexCount = Math.Min(destinationVertexCount, document.VertexCount);
        if (vertexCount <= 0)
        {
            return 0;
        }

        var prefix = positions[..(vertexCount * 3)];
        var updated = prefix.ToArray();
        Accumulate(updated, document.SymmetricModes, symmetricCoefficients, nameof(symmetricCoefficients),
            cancellationToken);
        Accumulate(updated, document.AsymmetricModes, asymmetricCoefficients, nameof(asymmetricCoefficients),
            cancellationToken);
        for (var start = 0; start < updated.Length; start += CancellationInterval)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var end = Math.Min(start + CancellationInterval, updated.Length);
            for (var index = start; index < end; index++)
            {
                if (float.IsFinite(prefix[index]) && !float.IsFinite(updated[index]))
                {
                    throw new InvalidDataException("EGM in-place morph produced a non-finite coordinate.");
                }
            }
        }

        cancellationToken.ThrowIfCancellationRequested();
        updated.CopyTo(prefix);
        return vertexCount;
    }

    /// <summary>Adds one family in source order, multiplying scale by coefficient before each packed component.</summary>
    /// <param name="target">The private destination prefix, updated before publication.</param>
    /// <param name="modes">One source family; every mode covers at least the destination prefix.</param>
    /// <param name="coefficients">The caller's coefficients for this family.</param>
    /// <param name="parameterName">The public parameter that supplied <paramref name="coefficients" />.</param>
    /// <param name="cancellationToken">Cancellation, checked per mode and every 1024 components.</param>
    /// <exception cref="ArgumentException">A used coefficient is NaN or infinite.</exception>
    /// <exception cref="InvalidDataException">A weighted scale is not finite.</exception>
    /// <exception cref="OperationCanceledException">Cancellation is requested.</exception>
    private static void Accumulate(Span<float> target, ReadOnlyCollection<EgmBasisMode> modes,
        ReadOnlySpan<float> coefficients, string parameterName, CancellationToken cancellationToken)
    {
        var count = Math.Min(modes.Count, coefficients.Length);
        for (var modeIndex = 0; modeIndex < count; modeIndex++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var coefficient = coefficients[modeIndex];
            if (!float.IsFinite(coefficient))
            {
                throw new ArgumentException("Used EGM render coefficients must be finite.", parameterName);
            }

            if (MathF.Abs(coefficient) < CoefficientCutoff)
            {
                continue;
            }

            var weightedScale = modes[modeIndex].Scale * coefficient;
            if (!float.IsFinite(weightedScale))
            {
                throw new InvalidDataException("EGM render coefficient and scale overflow finite arithmetic.");
            }

            var packed = modes[modeIndex].PackedDeltas.Span;
            for (var start = 0; start < target.Length; start += CancellationInterval)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var end = Math.Min(start + CancellationInterval, target.Length);
                for (var index = start; index < end; index++)
                {
                    target[index] += packed[index] * weightedScale;
                }
            }
        }
    }
}
