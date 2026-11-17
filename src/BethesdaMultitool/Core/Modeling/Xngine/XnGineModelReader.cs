using System.Globalization;
using System.Numerics;
using System.Security.Cryptography;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Formats.Xngine;
using BethesdaMultitool.Core.Formats.Xngine.Mesh;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Modeling.Units;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Catalog;
using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Core.Modeling.Xngine;

/// <summary>
///     The XnGine <c>.3D</c> model reader, <c>bmt.xngine.3d</c> (cut-1c plan sections 3 and 6, slice 5: geometry only):
///     a v2.5, v2.6 or v2.7 static mesh from Daggerfall's ARCH3D.BSA, Battlespire's 3D.BSA, 3D.BS6 and loose files, or
///     Redguard's loose 3dart files and ROB segments, read straight into Shared's <see cref="ModelDocument" /> with an
///     independent census of every source element.
/// </summary>
/// <remarks>
///     <para>
///         Reading: the record is read once under <see cref="MaximumSourceBytes" /> and hashed (for an LZSS entry the
///         source serves the decompressed payload, which is what is hashed; the stored digest goes to the container
///         row). A 3dfx tag is refused as <see cref="NotSupportedException" /> with the probe's reason, a record
///         satisfying the <c>.3DC</c> shape test likewise (it belongs to <c>bmt.redguard.3dc</c>: its header offsets
///         are frame 1's, so a <c>.3D</c> read would return the wrong points without error), and any other tag as
///         <see cref="InvalidDataException" />. The game comes from <see cref="XnGineGameIdentity" /> (the
///         <c>bmt.game</c> option, the container facts of <c>item.Source</c>, the <c>bmt.classic-game</c> option, the
///         content), which also fixes the plane-header layout and the unit row; its diagnostics pass through. The
///         record is then parsed once with STORED UVs (<see cref="XnGineUvHandling.Stored" />) and every plane is
///         triangulated (<see cref="XnGineTriangulation" />) and given its reference-rule UVs
///         (<see cref="XnGineUvRule" />, never unfolded); a Daggerfall plane whose texture gradient FALL.EXE keeps
///         modulo 2^32 then takes the wrapped gradient's values (<see cref="DaggerfallPlaneTextureRule" />,
///         DF-PLANE-UV, 2026-11-16: the program tests no object id, so plan D2's unfold below id 905 is gone), with the
///         <see cref="XnGineModelDiagnostics.GradientWrapped" /> diagnostic.
///     </para>
///     <para>
///         The document: one scene, one Transform node at the identity holding mesh 0, one primitive per surviving
///         texture key (<see cref="XnGineModelGeometry" />) with one material each (<see cref="XnGineModelMaterials" />),
///         the images, palettes and sampler the keys resolve to (<see cref="XnGineModelTextures" />, slice 7: TEXTURE.nnn
///         records through ART_PAL.COL or the Redguard world palette, BSI images through their own HICL (the CMAP only
///         without one), solid colors as base color factors; the portable UVs divide by each primitive's resolved texel
///         size), units from the game's row with the identity evidence in front, the Y-up basis the reader normalized
///         to (<see cref="XnGineModelBasis" />), the source provenance (the entry path and the parsed payload's SHA-256),
///         the native rows
///         (<see cref="XnGineModelNativeState" /> and the texture rows) and the coverage (<see cref="XnGineModelCoverage" />).
///     </para>
///     <para>
///         Companions (TEXTURE.nnn, the palettes, WORLD.INI, the BSI entries) come through the read context's resolver, once
///         each, within the <see cref="ClassicModelCompanions.CompanionAllowanceBytes" /> allowance; BMT's shell serves them
///         from <see cref="ClassicModelCompanions" />. The per-read store charges the same allowance when raw bytes are
///         reused from BMT's bounded per-item scope by nested meshes. An inspection read decodes no pixel (plan decision D9): its images
///         are built from record headers alone, and every pixel operation goes through the <see cref="IXnGineTextureCodec" />,
///         which only a conversion read calls, so <see cref="SupportsInspectionWithoutPixelDecoding" /> holds.
///     </para>
/// </remarks>
public sealed class XnGineModelReader : IModelSourceReader, IModelSourceFormatMetadataProvider
{
    /// <summary>The largest record the reader loads (<see cref="XnGineModelFormatMetadata.MaximumSourceBytes" />).</summary>
    public const int MaximumSourceBytes = XnGineModelFormatMetadata.MaximumSourceBytes;

    private readonly IXnGineTextureCodec _codec;
    private readonly long _companionAllowanceBytes;
    private readonly DaggerfallTextureVariants? _variants;

    /// <summary>Creates the reader with the production codec and the 64 MiB companion allowance.</summary>
    public XnGineModelReader()
        : this(XnGineTextureCodec.Instance, ClassicModelCompanions.CompanionAllowanceBytes)
    {
    }

    /// <summary>Creates the reader with a given codec (a spy in tests) and companion allowance.</summary>
    /// <param name="codec">Every pixel operation the reader performs.</param>
    /// <param name="companionAllowanceBytes">The most companion bytes one read loads.</param>
    internal XnGineModelReader(IXnGineTextureCodec codec, long companionAllowanceBytes)
        : this(codec, companionAllowanceBytes, null)
    {
    }

    /// <summary>
    ///     Creates the reader with a given codec, companion allowance and the context a Daggerfall mesh is placed in (a
    ///     Daggerfall scene's, B5): its textured keys draw the sets <see cref="DaggerfallTextureVariants.Archive" /> picks.
    /// </summary>
    /// <param name="codec">Every pixel operation the reader performs.</param>
    /// <param name="companionAllowanceBytes">The most companion bytes one read loads.</param>
    /// <param name="variants">The context, or null to keep every stored set (a mesh read alone).</param>
    internal XnGineModelReader(IXnGineTextureCodec codec, long companionAllowanceBytes,
        DaggerfallTextureVariants? variants)
    {
        ArgumentNullException.ThrowIfNull(codec);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(companionAllowanceBytes);
        _codec = codec;
        _companionAllowanceBytes = companionAllowanceBytes;
        _variants = variants;
    }

    /// <inheritdoc />
    public string FormatId => XnGineModelFormatMetadata.FormatId;

    /// <inheritdoc />
    /// <remarks>An inspection read builds its images from record headers alone and never calls the codec (plan decision D9).</remarks>
    public bool SupportsInspectionWithoutPixelDecoding => true;

    /// <inheritdoc />
    public ModelSourceFormatMetadata FormatMetadata => XnGineModelFormatMetadata.Description;

    /// <inheritdoc />
    public ModelProbeResult Probe(ModelSourceCandidate candidate)
    {
        return XnGineModelProbe.Probe(candidate);
    }

    /// <inheritdoc />
    public ModelReadResult Read(ModelSourceItem item, ModelReadContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(context);
        if (item.Reference != context.Item.Reference || !ReferenceEquals(item.Source, context.Item.Source))
        {
            throw new ArgumentException("The reader and context must borrow the same source occurrence.",
                nameof(item));
        }

        cancellationToken.ThrowIfCancellationRequested();
        if (item.Length > MaximumSourceBytes)
        {
            throw new NotSupportedException(string.Create(CultureInfo.InvariantCulture,
                $"The XnGine record declares {item.Length} bytes, more than the reader's {MaximumSourceBytes}-byte budget."));
        }

        var bytes = ReadBytes(context.Input, MaximumSourceBytes, cancellationToken);
        var sha256 = Convert.ToHexStringLower(SHA256.HashData(bytes));
        var content = XnGineContentFacts.Measure(bytes);
        Admit(bytes, content);

        var container = ClassicContainerFacts.TryQuery(item.Source, item.Reference);
        var identity = XnGineGameIdentity.Resolve(context.AppOptions, container, content);
        var diagnostics = identity.Diagnostics
            .Select(static d => XnGineModelDiagnostics.Create(d.Code, d.Message))
            .ToList();
        CheckElementBudget(content.PlaneCount);

        var mesh = XnGineMesh.Parse(bytes, identity.ObjectId ?? 0, identity.Layout, uvHandling: XnGineUvHandling.Stored);
        var daggerfall = identity.Game == BethesdaGame.Daggerfall;
        var wrappedPlanes = 0;
        var planes = new XnGineTriangulatedPlane[mesh.Planes.Count];
        var rules = new XnGineUvRuleResult[mesh.Planes.Count];
        for (var k = 0; k < planes.Length; k++)
        {
            if ((k & 255) == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }

            var plane = mesh.Planes[k];
            var corners = plane.Points.Select(corner => mesh.Points[corner.PointIndex]).ToList();
            planes[k] = XnGineTriangulation.Triangulate(k, corners, plane.Normal);
            rules[k] = XnGineUvRule.Compute(XnGineTriangulation.CornerVectors(corners),
                plane.Points.Select(static corner => new XnGineCornerUv(corner.U, corner.V)).ToArray(), unfold: false);
            if (daggerfall && DaggerfallPlaneTextureRule.ForPlane(mesh, plane) is { Gradient.Wraps: true } wrapped)
            {
                rules[k] = WithWrappedValues(rules[k], wrapped);
                wrappedPlanes++;
            }
        }

        var pointDomain = XnGineModelGeometry.PointDomainId(item.Reference.SourceId, item.Reference.Path, container,
            mesh.PointListOffset);
        var (keys, _) = XnGineModelGeometry.PrimitiveKeys(mesh, planes);
        var textures = XnGineModelTextures.Resolve(new XnGineTextureRequest(item, context, identity.Game, container, keys,
            XnGineTextureMode.BindImages, _codec, _companionAllowanceBytes)
        {
            Variants = identity.Game == BethesdaGame.Daggerfall ? _variants : null
        }, cancellationToken);
        diagnostics.AddRange(textures.Diagnostics);
        var geometry = XnGineModelGeometry.Build(mesh, planes, rules, pointDomain, textures.SizeOf, cancellationToken);
        var tiling = mesh.Tiling();
        AddDiagnostics(diagnostics, content, mesh, planes, geometry, tiling);
        if (wrappedPlanes > 0)
        {
            diagnostics.Add(XnGineModelDiagnostics.Create(XnGineModelDiagnostics.GradientWrapped, string.Create(
                CultureInfo.InvariantCulture,
                $"{wrappedPlanes} of {planes.Length} planes take FALL.EXE's texture gradient kept modulo 2^32 " +
                $"(0x13FF65), so their portable UVs follow the wrapped gradient, not the plain differences; " +
                $"xngine.uv16 keeps the stored values")));
        }

        var unreferenced = geometry.UnreferencedPoints(mesh.Points.Count);

        // No reading applies the packed-UV unfold any more: Daggerfall's program tests no object id (DF-PLANE-UV), and
        // Battlespire and Redguard never took it here.
        var nativeStates = XnGineModelNativeState.Build(new XnGineModelNativeState.Inputs(item, bytes, sha256, mesh,
            identity, container, planes, rules, geometry, unreferenced, tiling, Unfold: false, context.NativeDetail,
            textures.Resolutions)
        {
            DaggerfallWrappedPlanes = daggerfall ? wrappedPlanes : null
        }, cancellationToken).Concat(textures.NativeStates).ToList();
        var name = identity.ObjectId?.ToString(CultureInfo.InvariantCulture) ??
                   Path.GetFileNameWithoutExtension(item.Reference.Path);
        var node = new SceneNode(name, Matrix4x4.Identity, meshIndex: 0) { Role = SceneNodeRole.Transform };
        var units = ClassicModelUnits.For(identity.Game);
        var document = new ModelDocument(FormatId, name, [new SceneDefinition(name, [0])], [node],
            [new SceneMesh(name, geometry.Primitives)], XnGineModelMaterials.Build(textures.Resolutions),
            images: textures.Images, samplers: textures.Samplers, sourceIdentity: item.Reference.ToString(),
            diagnostics: diagnostics,
            units: new SceneUnits(units.MetersPerUnit, units.Provenance, identity.Evidence + ": " + units.Evidence),
            sourceBasis: XnGineModelBasis.Basis, nativeStates: nativeStates, palettes: textures.Palettes)
        {
            SourceProvenance = new SceneSourceProvenance(item.Reference.Path, sha256)
        };
        var coverage = XnGineModelCoverage.Build(item.Reference, bytes, tiling, planes, unreferenced.Count,
            cancellationToken);
        return new ModelReadResult(document, coverage);
    }

    /// <summary>Copies at most the budget from the borrowed stream and leaves it open on every outcome.</summary>
    /// <exception cref="NotSupportedException">The stream holds more than <paramref name="maximumBytes" />.</exception>
    internal static byte[] ReadBytes(Stream input, int maximumBytes, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        using var output = new MemoryStream();
        var buffer = new byte[64 * 1024];
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var count = input.Read(buffer, 0, (int)Math.Min(buffer.Length, (long)maximumBytes - output.Length + 1));
            if (count == 0)
            {
                break;
            }

            if (output.Length + count > maximumBytes)
            {
                throw new NotSupportedException(string.Create(CultureInfo.InvariantCulture,
                    $"The XnGine record exceeds the reader's {maximumBytes}-byte budget."));
            }

            output.Write(buffer, 0, count);
        }

        cancellationToken.ThrowIfCancellationRequested();
        return output.ToArray();
    }

    /// <summary>
    ///     The read's admission, the probe's rules restated over the whole record: a 3dfx tag and a <c>.3DC</c> are
    ///     declined, another tag is not an XnGine mesh.
    /// </summary>
    /// <exception cref="NotSupportedException">A 3dfx mesh, or a record the <c>.3DC</c> reader owns.</exception>
    /// <exception cref="InvalidDataException">The tag is not a mesh tag.</exception>
    private static void Admit(byte[] bytes, XnGineContentFacts content)
    {
        if (XnGineModelProbe.FxartTags.Contains(content.Tag, StringComparer.Ordinal))
        {
            throw new NotSupportedException(XnGineModelFormatMetadata.FxartUnsupportedReason);
        }

        if (!content.IsMeshTag)
        {
            throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                $"The record's tag '{content.Tag}' is not an XnGine mesh tag ({string.Join(", ", XnGineContentFacts.MeshTags)})."));
        }

        if (XnGineModelProbe.SatisfiesAnimatedShape(bytes))
        {
            throw new NotSupportedException(string.Create(CultureInfo.InvariantCulture,
                $"The record satisfies the Redguard .3DC shape test (header +16 = {content.HeaderPlus16} frames, frame " +
                $"block at +20 = {content.HeaderPlus20}); it is read by bmt.redguard.3dc, not as a static .3D, whose " +
                $"header offsets would be frame 1's."));
        }
    }

    /// <summary>Refuses a record whose census would exceed the coverage element budget.</summary>
    /// <exception cref="NotSupportedException">The header's plane count leaves no room for the census.</exception>
    private static void CheckElementBudget(int planeCount)
    {
        // Every declared area can leave at most one unclaimed range before it, plus one at the end.
        const int areaBound = 6;
        if ((long)planeCount + XnGineModelCoverage.FixedElements + areaBound > ModelSourceCoverage.MaximumElements)
        {
            throw new NotSupportedException(string.Create(CultureInfo.InvariantCulture,
                $"The record declares {planeCount} planes, more than the {ModelSourceCoverage.MaximumElements} census " +
                $"elements a source may have allow (the largest retail mesh has 1,740)."));
        }
    }

    /// <summary>
    ///     A plane's reference-rule result with FALL.EXE's wrapped values in place (Daggerfall only, DF-PLANE-UV):
    ///     every corner's u when the u gradient wraps, its v when the v gradient wraps, exactly the values
    ///     <see cref="XnGineMeshDecomposer" /> takes for the same plane, so the A3x comparison still holds.
    /// </summary>
    private static XnGineUvRuleResult WithWrappedValues(XnGineUvRuleResult rule, DaggerfallPlaneUv wrapped)
    {
        var values = new XnGineCornerUv[rule.Values.Count];
        for (var i = 0; i < values.Length; i++)
        {
            var (u, v) = wrapped.Corners[i];
            values[i] = new XnGineCornerUv(wrapped.Gradient.UWraps ? u : rule.Values[i].U,
                wrapped.Gradient.VWraps ? v : rule.Values[i].V);
        }

        return rule with { Values = values };
    }

    /// <summary>The document diagnostics beside the identity's (plan section 3.4).</summary>
    private static void AddDiagnostics(List<SceneDiagnostic> diagnostics, XnGineContentFacts content, XnGineMesh mesh,
        IReadOnlyList<XnGineTriangulatedPlane> planes, XnGineModelGeometryResult geometry, ByteAreaTiling tiling)
    {
        var culture = CultureInfo.InvariantCulture;
        if (content.HeaderPlus16 != 0)
        {
            diagnostics.Add(XnGineModelDiagnostics.Create(XnGineModelDiagnostics.StaticFrameCount, string.Create(culture,
                $"header +16 = {content.HeaderPlus16} on a mesh read as static (it fails the .3DC shape test); the value " +
                $"is kept in bmt.xngine.header and its meaning is not established (a frame count is inferred)")));
        }

        XnGineModelDiagnostics.AddGeometry(diagnostics, planes, geometry);

        if (tiling.Overlaps.Count > 0 || tiling.OutOfRange.Count > 0 ||
            (mesh.PlaneDataOffset > 0 && !tiling.Areas.Any(static area => area.Name == XnGineModelCoverage.PlaneDataElement)))
        {
            diagnostics.Add(XnGineModelDiagnostics.Create(XnGineModelDiagnostics.AreaTiling, string.Create(culture,
                $"the declared byte areas do not tile cleanly: {tiling.Overlaps.Count} overlap(s), " +
                $"{tiling.OutOfRange.Count} area(s) out of range, plane data at {mesh.PlaneDataOffset} " +
                $"{(tiling.Areas.Any(static area => area.Name == XnGineModelCoverage.PlaneDataElement) ? "fits" : "absent or out of range")}")));
        }
    }
}
