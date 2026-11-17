using System.Globalization;
using BethesdaMultitool.Core.Formats.RenderWare;
using BethesdaMultitool.Core.Worlds.OblivionPsp;
using Slfx77.Multitool.Core.Assets;
using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Core.Modeling.OblivionPsp;

/// <summary>
///     The source census of one Oblivion PSP member model: the direct child chunks
///     <c>{u32 type, u32 size, u32 library id}</c> of the served CLUMP chunk, walked independently from the bytes the read
///     was handed (the 0x1300 size correction of <see cref="RwChunk.TryRead" /> applied), each classified by what the
///     document makes of it.
/// </summary>
/// <remarks>
///     <para>
///         Identities <c>chunk:&lt;index&gt;@0x&lt;offset&gt;</c> (the offset of the child's header in the served bytes),
///         kinds <c>0x&lt;type&gt;</c>. The first <c>0x01</c> STRUCT (the clump's atomic, light and camera counts), the
///         <c>0x0E</c> FRAMELIST and the <c>0x1A</c> GEOMETRYLIST are Typed. The i-th <c>0x14</c> ATOMIC is atomic i in clump
///         order (the clump reader adds atomics in child order, RwClumpReader): Typed when it was placed and draws a mesh,
///         else Dropped as a particle emitter or as an atomic whose frame chain does not reach the root. A later
///         <c>0x01</c> STRUCT is the frame association of the camera or light after it (RwClumpReader), and <c>0x05</c>
///         cameras and <c>0x12</c> lights are no node of the document: Dropped. The clump's <c>0x03</c> EXTENSION is
///         Dropped, kept opaque; any other type is Dropped, not decoded.
///     </para>
///     <para>
///         A walk that does not tile the served chunk, or a census over <see cref="ModelSourceCoverage.MaximumElements" />,
///         refuses the read.
///     </para>
/// </remarks>
internal static class OblivionPspClumpCoverage
{
    /// <summary>The census evidence.</summary>
    public const string CensusEvidence =
        "the served CLUMP chunk's direct child chunks {u32 type, u32 size, u32 library id}, walked until they tile the " +
        "chunk";

    private const uint CameraChunk = 0x05;

    private const uint LightChunk = 0x12;

    private const string EmitterDropped = "a particle emitter (0xA07 index of 0 or more): no mesh is drawn";

    private const string UnplacedDropped = "its frame chain does not reach the root: not placed";

    private const string AttachmentDropped = "a camera or light attached to a frame: no node of the document";

    private const string AssociationDropped =
        "the frame association of the camera or light that follows it: no node of the document";

    private const string ExtensionDropped = "the clump's extension, kept opaque";

    private const string OtherDropped = "not decoded";

    /// <summary>The census and its classification (see the type remarks).</summary>
    /// <param name="source">The model's reference.</param>
    /// <param name="served">The served bytes, as the read was handed them.</param>
    /// <param name="read">What the read built.</param>
    /// <param name="cancellationToken">Observed per chunk.</param>
    /// <returns>The coverage.</returns>
    /// <exception cref="InvalidDataException">The bytes are not one CLUMP chunk whose children tile it.</exception>
    /// <exception cref="NotSupportedException">The chunk holds more children than the census admits.</exception>
    public static ModelSourceCoverage Build(AssetReference source, ReadOnlySpan<byte> served,
        OblivionPspMemberModelRead read, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(read);
        return ForAtomics(source, served, read.Atomics, cancellationToken);
    }

    /// <summary>The census, classified against the placed atomics (see the type remarks).</summary>
    /// <param name="source">The model's reference.</param>
    /// <param name="served">The served bytes.</param>
    /// <param name="atomics">The atomics the read placed, each with its clump index.</param>
    /// <param name="cancellationToken">Observed per chunk.</param>
    /// <returns>The coverage.</returns>
    /// <exception cref="InvalidDataException">The bytes are not one CLUMP chunk whose children tile it.</exception>
    /// <exception cref="NotSupportedException">The chunk holds more children than the census admits.</exception>
    internal static ModelSourceCoverage ForAtomics(AssetReference source, ReadOnlySpan<byte> served,
        IReadOnlyList<OblivionPspPlacedAtomic> atomics, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(atomics);
        var children = Walk(served, cancellationToken);
        var placed = new Dictionary<int, OblivionPspPlacedAtomic>();
        foreach (var atomic in atomics)
        {
            placed.TryAdd(atomic.Index, atomic);
        }

        var elements = new List<ModelSourceElement>(children.Count);
        var classifications = new List<ModelSourceClassification>(children.Count);
        var atomicIndex = 0;
        foreach (var child in children)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var identity = string.Create(CultureInfo.InvariantCulture, $"chunk:{child.Index}@0x{child.Offset:X}");
            elements.Add(new ModelSourceElement(identity,
                string.Create(CultureInfo.InvariantCulture, $"0x{child.Type:X4}")));
            ModelSourceClassification classification;
            switch (child.Type)
            {
                case RwChunk.Struct:
                    classification = child.Index == 0
                        ? new ModelSourceClassification(identity, ModelSourceCoverageKind.Typed)
                        : Dropped(identity, AssociationDropped);
                    break;
                case RwChunk.FrameList:
                case RwChunk.GeometryList:
                    classification = new ModelSourceClassification(identity, ModelSourceCoverageKind.Typed);
                    break;
                case RwChunk.Atomic:
                    classification = Atomic(identity, placed, atomicIndex++);
                    break;
                case CameraChunk:
                case LightChunk:
                    classification = Dropped(identity, AttachmentDropped);
                    break;
                case RwChunk.Extension:
                    classification = Dropped(identity, ExtensionDropped);
                    break;
                default:
                    classification = Dropped(identity, OtherDropped);
                    break;
            }

            classifications.Add(classification);
        }

        return new ModelSourceCoverage(source, CensusEvidence, elements, classifications, cancellationToken);
    }

    /// <summary>The served CLUMP chunk's direct children (see the type remarks).</summary>
    /// <param name="served">The served bytes.</param>
    /// <param name="cancellationToken">Observed per chunk.</param>
    /// <returns>The children in stored order.</returns>
    /// <exception cref="InvalidDataException">
    ///     The bytes are not one complete CLUMP chunk, a child does not fit, or bytes are left over.
    /// </exception>
    /// <exception cref="NotSupportedException">More children than <see cref="ModelSourceCoverage.MaximumElements" />.</exception>
    internal static IReadOnlyList<OblivionPspClumpChild> Walk(ReadOnlySpan<byte> served,
        CancellationToken cancellationToken)
    {
        if (!RwChunk.TryRead(served, 0, served.Length, out var root) || root.Type != RwChunk.Clump ||
            root.End != served.Length)
        {
            throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                $"The {served.Length} served bytes are not exactly one CLUMP chunk (0x10)."));
        }

        var children = new List<OblivionPspClumpChild>();
        var position = root.PayloadOffset;
        while (position < root.End)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!RwChunk.TryRead(served, position, root.End, out var child))
            {
                throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                    $"The CLUMP's child {children.Count} at {position} does not fit the {served.Length}-byte chunk."));
            }

            if (children.Count == ModelSourceCoverage.MaximumElements)
            {
                throw new NotSupportedException(string.Create(CultureInfo.InvariantCulture,
                    $"The CLUMP holds more than {ModelSourceCoverage.MaximumElements} child chunks, the census's bound."));
            }

            children.Add(new OblivionPspClumpChild(children.Count, position, child.Type));
            position = child.End;
        }

        return children;
    }

    private static ModelSourceClassification Atomic(string identity, Dictionary<int, OblivionPspPlacedAtomic> placed,
        int index)
    {
        if (!placed.TryGetValue(index, out var atomic))
        {
            return Dropped(identity, UnplacedDropped);
        }

        return atomic.DrawClass.DrawsMesh
            ? new ModelSourceClassification(identity, ModelSourceCoverageKind.Typed)
            : Dropped(identity, EmitterDropped);
    }

    private static ModelSourceClassification Dropped(string identity, string reason)
    {
        return new ModelSourceClassification(identity, ModelSourceCoverageKind.Dropped, reason);
    }
}

/// <summary>One direct child chunk of a served CLUMP chunk.</summary>
/// <param name="Index">Its index in stored order.</param>
/// <param name="Offset">The offset of its header in the served bytes.</param>
/// <param name="Type">Its type word.</param>
internal readonly record struct OblivionPspClumpChild(int Index, int Offset, uint Type);
