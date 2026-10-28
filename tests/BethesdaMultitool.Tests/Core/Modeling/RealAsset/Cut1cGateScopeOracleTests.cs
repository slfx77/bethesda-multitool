using System.Buffers.Binary;
using System.Globalization;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Formats.Archives;
using BethesdaMultitool.Core.Formats.Xngine.Bsa;
using BethesdaMultitool.Core.Modeling;
using BethesdaMultitool.Core.Modeling.Census;
using BethesdaMultitool.Core.Modeling.Redguard;
using BethesdaMultitool.Core.Modeling.Xngine;
using BethesdaMultitool.Tests.Core.Modeling.Xngine;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Assets;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Export;
using Slfx77.Multitool.Core.Models.Inspection;
using Slfx77.Multitool.Core.Models.Sources;
using Slfx77.Multitool.Media.Models;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.RealAsset;

/// <summary>
///     Gate 1c inside the test project for cut-1c slices 9 and 11 (plan section 8, row 11: the SA3 gate scope and the SA6
///     source point domains): the Dropped rows both Shared writers report for every static <c>.3D</c> cover row and the
///     six <c>.3DC</c> cover rows, judged against the enumerated scope <c>tools/scripts/gate1c/g2_scope.json</c> (the
///     table <c>run_gate1c.py</c>'s hop G2 reads; neither side hard-codes it); <c>mesh info</c>'s vertex count through the
///     workflow the command calls; and the point-domain identity of every record of ARCH3D's repeated id 5090.
/// </summary>
/// <remarks>
///     <para>
///         A Dropped row passes only when the document's source format is one the table covers, its reason is one the
///         table enumerates, its feature id and target kind are that reason's, and the reason's scope rule holds on this
///         document (the target primitive carries Faces or PointIndices; the attribute the feature id names is
///         <c>xngine.uv16</c> or <c>xngine.plane</c> and not the primary color; the document carries native rows; the
///         palette index is in range). Nothing is exempted wholesale: every loss the document implies must still be
///         reported (the GLB writer's Faces, point-domain and per-attribute rows on every primitive, its opaque-payload
///         row and one palette row per palette), so a row cannot pass on an empty report. The Blender writer reports no
///         Dropped row: its version 1 source carrier retains every palette, which it reports as one carrier Metadata row
///         per palette (Shared, since 2026-10-08), and that row set is pinned the same way.
///     </para>
///     <para>
///         The reader evidence each allowed reason names (A6 or A7, A3x, A2, A4x) is judged by <c>run_gate1c.py</c> on
///         the production receipts, sample by sample; here the table is only held to name hops gate 1c runs. The GLB
///         rows are the writer's resolved report (the rows <c>mesh fidelity --format glb</c> prints); the Blender rows
///         are its admission plan, planned without Blender.
///     </para>
///     <para>
///         Controls: a Dropped row with a reason outside the enumeration, the same rows judged as an item of another
///         source format (<c>bmt.nif</c>), and rows whose target or feature lies outside their reason's scope are each
///         refused; the pre-SA6 vertex count (the per-primitive sum, 240 for 44005's 48 points) differs from the count
///         <c>mesh info</c> prints on every multi-primitive row; and point domains derived from the point count or from
///         the point bytes collide on the byte-equal 5090 pair (indices 5007 and 8903), where the reader's do not.
///     </para>
/// </remarks>
[Trait("Category", TestCategories.BucketB)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class Cut1cGateScopeOracleTests : IAsyncDisposable
{
    private const string ScopeFileName = "g2_scope.json";
    private const string ScopeSchema = "gate1c-g2-scope/1";
    private const string AnchorRow = "Daggerfall 44005";
    private const string RepeatedId = "5090";

    private const string FacesReason = "geometry.source-polygon-topology-omitted";
    private const string PointsReason = "geometry.source-point-domain-omitted";
    private const string AttributeReason = "geometry.source-attribute-storage-omitted";
    private const string OpaqueReason = "source.opaque-payloads-omitted";
    private const string PaletteReason = "source.palette-provenance-omitted";
    private const string PaletteCarrierReason = "palette-source-carrier-v1";
    private const string ForeignReason = "geometry.source-purpose-omitted";

    /// <summary>Byte offset of the header's point count (the same 64-byte header in a <c>.3D</c> and a <c>.3DC</c>).</summary>
    private const int PointCountField = 4;

    /// <summary>Byte offset of the header's point-list offset in a static <c>.3D</c> record.</summary>
    private const int PointListOffsetField = 48;

    /// <summary>Bytes per stored point (three int32 coordinates).</summary>
    private const int PointLength = 12;

    /// <summary>The five reasons plan section 8, row 11 enumerates, and no other.</summary>
    private static readonly string[] PlanReasons = [FacesReason, PointsReason, AttributeReason, OpaqueReason, PaletteReason];

    /// <summary>The reader-evidence hops gate 1c runs.</summary>
    private static readonly string[] GateHops = ["A2", "A3x", "A4x", "A6", "A7"];

    /// <summary>
    ///     The pre-SA6 vertex counts (the per-primitive sum: points times texture-key primitives) the plan quotes for the
    ///     three design rows (section 0.2 and the SA6 row): 48 x 5, 934 x 11 and 178 x 14.
    /// </summary>
    private static readonly IReadOnlyDictionary<string, long> PreSa6Sums = new Dictionary<string, long>(StringComparer.Ordinal)
    {
        [AnchorRow] = 240,
        ["Daggerfall 451"] = 10_274,
        ["Daggerfall 41509"] = 2_492
    };

    private readonly List<IAsyncDisposable> _owned = [];

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        foreach (var owned in _owned)
        {
            await owned.DisposeAsync();
        }
    }

    /// <summary>The mesh rows of the cover manifest: every static <c>.3D</c> row and every <c>.3DC</c> row, as (row name, payload SHA-256).</summary>
    public static TheoryData<string, string> MeshRows()
    {
        var rows = new TheoryData<string, string>();
        foreach (var file in Cut1cCoverManifest.Files.Where(static f => Cut1cXnGineCover.IsStaticMesh(f) || IsFrameStack(f)))
        {
            rows.Add(file.Name, file.Sha256);
        }

        return rows;
    }

    /// <summary>
    ///     The table is the plan's enumeration: it covers exactly the two XnGine reader formats, allows exactly the five
    ///     reasons of row 11, gives each rule one feature id or prefix (attribute names only for the attribute rule), and
    ///     names for every format reader evidence drawn from the hops gate 1c runs, A4x for the palette reason.
    /// </summary>
    [Fact]
    public void G2Scope_TheTableIsThePlansEnumeration()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var scope = G2Scope.Load();

        Assert.Equal(new[] { Redguard3DcModelFormatMetadata.FormatId, XnGineModelFormatMetadata.FormatId },
            scope.SourceFormats.Order(StringComparer.Ordinal).ToArray());
        Assert.Equal(PlanReasons.Order(StringComparer.Ordinal).ToArray(),
            scope.Rules.Select(static rule => rule.ReasonCode).Order(StringComparer.Ordinal).ToArray());
        foreach (var rule in scope.Rules)
        {
            Assert.True((rule.FeatureId is null) != (rule.FeatureIdPrefix is null),
                $"{rule.ReasonCode}: exactly one of featureId and featureIdPrefix");
            Assert.Equal(rule.Scope == "primitive-attribute-named", rule.AttributeNames.Count > 0);
            Assert.Equal(scope.SourceFormats.Order(StringComparer.Ordinal).ToArray(),
                rule.Evidence.Keys.Order(StringComparer.Ordinal).ToArray());
            Assert.All(rule.Evidence.Values, hops =>
            {
                Assert.NotEmpty(hops);
                Assert.All(hops, hop => Assert.Contains(hop, GateHops));
            });
        }

        var palette = Assert.Single(scope.Rules, static rule => rule.ReasonCode == PaletteReason);
        Assert.All(palette.Evidence.Values, static hops => Assert.Contains("A4x", hops));
    }

    /// <summary>
    ///     Hop G2 on one mesh row, read the way the shell reads it (the production archive session or the loose folder,
    ///     with the classic companions over the row's data roots, so palettes and images are declared): every Dropped row
    ///     both writers report is allowed by the table, and the Dropped rows are exactly the losses the document implies.
    /// </summary>
    [Theory]
    [MemberData(nameof(MeshRows))]
    public async Task G2_EveryDroppedRowIsEnumeratedInScope_AndEveryLossIsReported(string name, string sha256)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var file = Cut1cCoverManifest.Require(name);
        Assert.Equal(sha256, file.Sha256);
        var scope = G2Scope.Load();
        var document = await ReadMeshAsync(file);
        Assert.Equal(IsFrameStack(file) ? Redguard3DcModelFormatMetadata.FormatId : XnGineModelFormatMetadata.FormatId,
            document.SourceFormat);

        var glb = await GlbRowsAsync(document);
        var blend = XnGineModelTestSupport.BlenderRows(document);
        var refused = Refusals(glb, document, document.SourceFormat, scope).Select(static r => "GLB " + r)
            .Concat(Refusals(blend, document, document.SourceFormat, scope).Select(static r => "Blender " + r))
            .ToList();

        Assert.True(refused.Count == 0,
            $"{file}: {refused.Count} Dropped row(s) outside the G2 scope: {string.Join("; ", refused.Take(20))}");
        Assert.Equal(ExpectedGlbDropped(document), DroppedKeys(glb));
        Assert.Empty(DroppedKeys(blend));
        Assert.Equal(PaletteKeys(document, PaletteCarrierReason), PaletteMetadataKeys(blend));
    }

    /// <summary>
    ///     The G2 controls on Daggerfall 44005 (five textured keys, one palette): its GLB rows pass as read; an injected
    ///     Dropped row with a reason outside the enumeration is refused, and only that row; every Dropped row, the
    ///     Faces-Dropped rows included, is refused when the same rows are judged as an item of another source format
    ///     (<c>bmt.nif</c>); and a Faces-Dropped row on a primitive the document lacks, an attribute row naming an
    ///     attribute past the primitive's last, a palette row past the last palette and the palette reason on the document
    ///     target are each refused, so every scope rule a pass relies on can fail.
    /// </summary>
    [Fact]
    public async Task G2Controls_AForeignReasonANifItemAndOutOfScopeRowsAreRefused()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var scope = G2Scope.Load();
        var document = await ReadMeshAsync(Cut1cCoverManifest.Require(AnchorRow));
        var glb = await GlbRowsAsync(document);
        var dropped = glb.Count(static row => row.Outcome == ModelFidelityOutcome.Dropped);
        Assert.Empty(Refusals(glb, document, document.SourceFormat, scope));
        Assert.True(dropped > 0, "the anchor's GLB report has no Dropped row to judge");

        var foreign = new ModelFidelityRow(new SceneElementRef(SceneElementKind.Primitive, 0, 0), "geometry/source-purpose",
            ModelFidelityOutcome.Dropped, ForeignReason, "Injected by the G2 control.");
        var refusedForeign = Assert.Single(Refusals(glb.Append(foreign), document, document.SourceFormat, scope));
        Assert.Contains(ForeignReason, refusedForeign, StringComparison.Ordinal);

        var asNif = Refusals(glb, document, MeshCensusVocabulary.NifFormatId, scope);
        Assert.Equal(dropped, asNif.Count);
        Assert.Contains(asNif, static refusal => refusal.Contains("geometry/source-faces", StringComparison.Ordinal));

        var primitives = document.Meshes[0].Primitives;
        var outOfScope = new[]
        {
            new ModelFidelityRow(new SceneElementRef(SceneElementKind.Primitive, 0, primitives.Count),
                "geometry/source-faces", ModelFidelityOutcome.Dropped, FacesReason, "Injected by the G2 control."),
            new ModelFidelityRow(new SceneElementRef(SceneElementKind.Primitive, 0, 0),
                string.Create(CultureInfo.InvariantCulture, $"geometry/source-attributes/{primitives[0].Attributes.Count}"),
                ModelFidelityOutcome.Dropped, AttributeReason, "Injected by the G2 control."),
            new ModelFidelityRow(new SceneElementRef(SceneElementKind.Palette, document.Palettes.Count), "source/palette",
                ModelFidelityOutcome.Dropped, PaletteReason, "Injected by the G2 control."),
            new ModelFidelityRow(new SceneElementRef(SceneElementKind.Document), "source/palette",
                ModelFidelityOutcome.Dropped, PaletteReason, "Injected by the G2 control.")
        };
        foreach (var row in outOfScope)
        {
            Assert.Single(Refusals([row], document, document.SourceFormat, scope));
        }
    }

    /// <summary>
    ///     SA6 on one mesh row: <c>mesh info</c> (the workflow the command calls, entry named as the shell lists it)
    ///     completes, names the reader's format, and prints the header's point count as its vertices; every primitive of
    ///     the read document carries that point count and one shared point domain. Control: the pre-SA6 rule, the sum of
    ///     every primitive's point count, is the point count times the primitives, which is not what <c>mesh info</c>
    ///     prints whenever the mesh has more than one primitive (pinned for the three design rows the plan quotes).
    /// </summary>
    [Theory]
    [MemberData(nameof(MeshRows))]
    public async Task Sa6_MeshInfoVerticesAreTheHeaderPointCount(string name, string sha256)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var token = TestContext.Current.CancellationToken;
        var file = Cut1cCoverManifest.Require(name);
        Assert.Equal(sha256, file.Sha256);
        var bytes = RequireContainerBytes(file);
        var location = Cut1cXnGineCover.Location(file);
        Assert.True(location is not null, $"{file}: the source {file.Source} resolved bytes but no path.");
        var points = BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(PointCountField));

        var info = await BethesdaModelWorkflow.InfoAsync(location, ListedEntry(file, location), null, null,
            memory: AmpleMemory(), cancellationToken: token);
        Assert.True(info.Status == ModelInfoStatus.Completed, $"{file}: mesh info {info.Status}: {info.Reason}");
        var summary = info.Document!;
        Assert.Equal(IsFrameStack(file) ? Redguard3DcModelFormatMetadata.FormatId : XnGineModelFormatMetadata.FormatId,
            summary.Format);
        Assert.Equal((long)points, summary.Vertices);

        var document = await ReadMeshAsync(file);
        var all = document.Meshes.SelectMany(static mesh => mesh.Primitives).ToList();
        Assert.NotEmpty(all);
        Assert.All(all, primitive => Assert.Equal(points, primitive.PointIndices!.PointCount));
        Assert.Single(all.Select(static primitive => primitive.PointIndices!.SourceDomainId).Distinct(StringComparer.Ordinal));

        var perPrimitive = all.Sum(static primitive => (long)primitive.PointIndices!.PointCount);
        Assert.Equal((long)points * all.Count, perPrimitive);
        if (PreSa6Sums.TryGetValue(file.Name, out var pinned))
        {
            Assert.Equal(pinned, perPrimitive);
        }

        if (all.Count > 1)
        {
            Assert.NotEqual(perPrimitive, summary.Vertices);
        }
    }

    /// <summary>
    ///     SA6 on ARCH3D's repeated id 5090 (six records, D6 names <c>5090</c> and <c>5090~1</c> to <c>5090~5</c>): each
    ///     record, read through the production archive source by its listed name, gives every primitive one point domain,
    ///     <c>xngine.points:NumberedXnGineBsa:ARCH3D.BSA#&lt;index&gt;:5090@&lt;point list offset&gt;</c> built here from the
    ///     directory and the record's own header; the six are distinct although records 5007 and 8903 are byte-equal, and
    ///     44005's (another point list) differs from all of them. Controls: domains derived from the point count, or from
    ///     the point bytes, collide on the byte-equal pair, so the distinctness check can fail.
    /// </summary>
    [Fact]
    public async Task Sa6_EveryRecordOfTheRepeatedIdHasItsOwnPointDomain_TheByteEqualPairIncluded()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var group = Cut1cCoverManifest.Files
            .Where(static f => f.Container == Cut1cCoverFile.Arch3dContainer && f.Entry == RepeatedId)
            .OrderBy(static f => f.Index)
            .ToList();
        Assert.Equal(6, group.Count);
        var anchor = Cut1cCoverManifest.Require(AnchorRow);
        var members = group.Select(static f => (Row: f, Bytes: RequireContainerBytes(f))).ToList();
        var anchorBytes = RequireContainerBytes(anchor);
        var location = Cut1cXnGineCover.Location(anchor);
        Assert.True(location is not null, $"{anchor}: the source {anchor.Source} resolved bytes but no path.");
        Assert.All(group, row => Assert.Equal(location, Cut1cXnGineCover.Location(row)));
        var directory = XnGineBsaParser.Parse(location);
        await using var source = BethesdaModelWorkflow.OpenArchive(location);

        var domains = new List<string>();
        foreach (var (row, bytes) in members)
        {
            domains.Add(await DomainAsync(source, directory, location, row, bytes));
        }

        var anchorDomain = await DomainAsync(source, directory, location, anchor, anchorBytes);

        Assert.Equal(domains.Count, domains.Distinct(StringComparer.Ordinal).Count());
        Assert.DoesNotContain(anchorDomain, domains);
        var pair = members.Where(static m => m.Row.Index is 5007 or 8903).ToList();
        Assert.Equal(2, pair.Count);
        Assert.Equal(pair[0].Bytes, pair[1].Bytes);

        var sizeDerived = members.Select(static m => "xngine.points:" +
            BinaryPrimitives.ReadInt32LittleEndian(m.Bytes.AsSpan(PointCountField)).ToString(CultureInfo.InvariantCulture)).ToList();
        Assert.True(sizeDerived.Distinct(StringComparer.Ordinal).Count() < sizeDerived.Count,
            "control: point-count-derived domains should collide on the byte-equal pair");
        var contentDerived = members.Select(static m => "xngine.points:" + PointListHex(m.Bytes)).ToList();
        Assert.True(contentDerived.Distinct(StringComparer.Ordinal).Count() < contentDerived.Count,
            "control: point-bytes-derived domains should collide on the byte-equal pair");
    }

    /// <summary>True for a manifest row the <c>.3DC</c> reader reads: a <c>.3DC</c> entry with a mesh tag, not a decline control.</summary>
    private static bool IsFrameStack(Cut1cCoverFile file)
    {
        return !file.IsDeclinedControl && file.Tag is "v2.6" or "v2.7" &&
               file.Entry.EndsWith(".3DC", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>A memory gate that always admits (64 GiB available).</summary>
    private static ModelMemoryGate AmpleMemory()
    {
        return new ModelMemoryGate(() => new ModelMemorySample(64L * 1024 * 1024 * 1024));
    }

    /// <summary>The row's verified payload from its primary container; skips when the container is not on this machine.</summary>
    private static byte[] RequireContainerBytes(Cut1cCoverFile file)
    {
        var fixture = Cut1cFixtureResolver.TryResolveContainer(file, out var reason);
        Assert.SkipWhen(fixture is null && reason.StartsWith(Cut1cFixtureResolver.AbsentPrefix, StringComparison.Ordinal),
            $"{file}: {reason}. " + RealAssetPaths.SkipMessage("the cut-1c cover corpus"));
        Assert.True(fixture is not null, $"{file}: {reason}");
        return fixture.Bytes;
    }

    /// <summary>The name a numbered archive lists a record under (plan decision D6): the k-th later record of an id is <c>&lt;id&gt;~&lt;k&gt;</c>.</summary>
    private static string ListedName(XnGineBsaArchive directory, Cut1cCoverFile file)
    {
        var index = file.Index!.Value;
        Assert.Equal(file.Entry, directory.Entries[index].Name);
        var occurrence = directory.Entries.Take(index)
            .Count(entry => string.Equals(entry.Name, file.Entry, StringComparison.Ordinal));
        return XnGineBsaBackend.DuplicateName(file.Entry, occurrence);
    }

    /// <summary>The entry a <c>mesh</c> command names for the row: none for a loose file, the segment's <c>.3D</c> name in a ROB, the D6 name in ARCH3D.</summary>
    private static string? ListedEntry(Cut1cCoverFile file, string location)
    {
        return file.Container switch
        {
            Cut1cCoverFile.LooseContainer => null,
            Cut1cCoverFile.RobContainer => file.Entry + ".3D",
            Cut1cCoverFile.Arch3dContainer => ListedName(XnGineBsaParser.Parse(location), file),
            _ => file.Entry
        };
    }

    /// <summary>The stored point list of a static record, as hexadecimal.</summary>
    private static string PointListHex(byte[] bytes)
    {
        var count = BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(PointCountField));
        var offset = BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(PointListOffsetField));
        return Convert.ToHexString(bytes.AsSpan(offset, count * PointLength));
    }

    /// <summary>
    ///     Reads one ARCH3D record through the archive source by its D6 name and returns the one point domain its
    ///     primitives share, after checking it is the identity built from the directory index and the record's header.
    /// </summary>
    private static async Task<string> DomainAsync(IAssetSource source, XnGineBsaArchive directory, string location,
        Cut1cCoverFile row, byte[] bytes)
    {
        var listed = ListedName(directory, row);
        var facts = ClassicContainerFacts.TryQuery(source, new AssetReference(source.Id, listed));
        Assert.NotNull(facts);
        Assert.Equal(row.Index!.Value, facts.EntryIndex);
        var read = await XnGineModelTestSupport.ReadEntryAsync(source, listed);
        var domain = Assert.Single(read.Document.Meshes.SelectMany(static mesh => mesh.Primitives)
            .Select(static primitive => primitive.PointIndices?.SourceDomainId).Distinct(StringComparer.Ordinal));
        var offset = BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(PointListOffsetField));
        var expected = string.Create(CultureInfo.InvariantCulture,
            $"xngine.points:NumberedXnGineBsa:{Path.GetFileName(location)}#{row.Index}:{row.Entry}@{offset}");
        Assert.Equal(expected, domain);
        return expected;
    }

    /// <summary>The GLB writer's resolved fidelity rows for a document (the rows <c>mesh fidelity --format glb</c> reports).</summary>
    private static async Task<IReadOnlyList<ModelFidelityRow>> GlbRowsAsync(ModelDocument document)
    {
        var token = TestContext.Current.CancellationToken;
        var writer = new ModelGlbWriter();
        var environment = await writer.PreflightAsync(new Dictionary<string, string>(StringComparer.Ordinal), token);
        var plan = writer.Plan(document, environment, new ModelConvertOptions("glb"), token);
        return writer.ResolveFidelity(plan, token).Rows;
    }

    /// <summary>Every Dropped row the table does not allow on this document, described with the reason it was refused.</summary>
    private static List<string> Refusals(IEnumerable<ModelFidelityRow> rows, ModelDocument document, string sourceFormat,
        G2Scope scope)
    {
        var refusals = new List<string>();
        foreach (var row in rows.Where(static row => row.Outcome == ModelFidelityOutcome.Dropped))
        {
            var why = Judge(row, document, sourceFormat, scope);
            if (why is not null)
            {
                refusals.Add(Key(row.Target, row.FeatureId, row.ReasonCode) + ": " + why);
            }
        }

        return refusals;
    }

    /// <summary>Null when the table allows the Dropped row on this document, else why it does not.</summary>
    private static string? Judge(ModelFidelityRow row, ModelDocument document, string sourceFormat, G2Scope scope)
    {
        if (!scope.SourceFormats.Contains(sourceFormat, StringComparer.Ordinal))
        {
            return $"source format {sourceFormat} is not an XnGine format; the scope exempts nothing there";
        }

        var rule = scope.Rules.FirstOrDefault(r => string.Equals(r.ReasonCode, row.ReasonCode, StringComparison.Ordinal));
        if (rule is null)
        {
            return $"reason {row.ReasonCode} is not in the enumeration";
        }

        var featureMatches = rule.FeatureId is not null
            ? string.Equals(row.FeatureId, rule.FeatureId, StringComparison.Ordinal)
            : row.FeatureId.StartsWith(rule.FeatureIdPrefix!, StringComparison.Ordinal);
        if (!featureMatches || row.Target.Kind != rule.TargetKind)
        {
            return $"feature {row.FeatureId} on a {row.Target.Kind} target is not the scope of {rule.ReasonCode}";
        }

        return rule.Scope switch
        {
            "primitive-has-faces" or "primitive-has-point-indices" or "primitive-attribute-named" =>
                PrimitiveScopeFailure(rule, row, document),
            "document-has-native-states" => document.NativeStates.Count == 0 ? "the document carries no native row" : null,
            "palette-index-in-range" => row.Target.Index is { } index && index < document.Palettes.Count
                ? null
                : "the target names no palette of the document",
            _ => "unknown scope rule " + rule.Scope
        };
    }

    /// <summary>The primitive scope rules: the target primitive exists and carries what the reason says it loses.</summary>
    private static string? PrimitiveScopeFailure(G2Rule rule, ModelFidelityRow row, ModelDocument document)
    {
        var target = row.Target;
        if (target.Index is not { } mesh || target.PrimitiveIndex is not { } index || mesh >= document.Meshes.Count ||
            index >= document.Meshes[mesh].Primitives.Count)
        {
            return "the target names no primitive of the document";
        }

        var primitive = document.Meshes[mesh].Primitives[index];
        if (rule.Scope == "primitive-has-faces")
        {
            return primitive.Faces is null ? "the primitive carries no Faces" : null;
        }

        if (rule.Scope == "primitive-has-point-indices")
        {
            return primitive.PointIndices is null ? "the primitive carries no PointIndices" : null;
        }

        var suffix = row.FeatureId[rule.FeatureIdPrefix!.Length..];
        if (!int.TryParse(suffix, NumberStyles.None, CultureInfo.InvariantCulture, out var ordinal) ||
            ordinal >= primitive.Attributes.Count)
        {
            return "the feature id names no attribute of the primitive";
        }

        var attribute = primitive.Attributes[ordinal].Name;
        if (!rule.AttributeNames.Contains(attribute, StringComparer.Ordinal))
        {
            return $"attribute {ordinal} is {attribute}, not one the table allows";
        }

        return primitive.PrimaryColorAttributeIndex == ordinal ? $"attribute {ordinal} is the primary color" : null;
    }

    /// <summary>
    ///     The Dropped rows the GLB writer must report for a document whose losses are all enumerated: per primitive its
    ///     Faces, its point domain and every attribute that is not the primary color; the document's opaque native rows;
    ///     one row per palette.
    /// </summary>
    private static List<string> ExpectedGlbDropped(ModelDocument document)
    {
        var expected = new List<string>();
        for (var mesh = 0; mesh < document.Meshes.Count; mesh++)
        {
            var primitives = document.Meshes[mesh].Primitives;
            for (var index = 0; index < primitives.Count; index++)
            {
                var target = new SceneElementRef(SceneElementKind.Primitive, mesh, index);
                var primitive = primitives[index];
                if (primitive.Faces is not null)
                {
                    expected.Add(Key(target, "geometry/source-faces", FacesReason));
                }

                if (primitive.PointIndices is not null)
                {
                    expected.Add(Key(target, "geometry/source-points", PointsReason));
                }

                for (var ordinal = 0; ordinal < primitive.Attributes.Count; ordinal++)
                {
                    if (primitive.PrimaryColorAttributeIndex != ordinal)
                    {
                        expected.Add(Key(target,
                            string.Create(CultureInfo.InvariantCulture, $"geometry/source-attributes/{ordinal}"),
                            AttributeReason));
                    }
                }
            }
        }

        expected.Add(Key(new SceneElementRef(SceneElementKind.Document), "source/opaque-metadata", OpaqueReason));
        expected.AddRange(PaletteKeys(document, PaletteReason));
        expected.Sort(StringComparer.Ordinal);
        return expected;
    }

    /// <summary>
    ///     The palette rows a writer reports with <paramref name="reasonCode" />: one per declared palette, in key order
    ///     (the GLB writer's omission reason, or the Blender writer's carrier reason).
    /// </summary>
    private static List<string> PaletteKeys(ModelDocument document, string reasonCode)
    {
        return Enumerable.Range(0, document.Palettes.Count)
            .Select(index => Key(new SceneElementRef(SceneElementKind.Palette, index), "source/palette", reasonCode))
            .Order(StringComparer.Ordinal)
            .ToList();
    }

    /// <summary>The Dropped rows of a report as sorted keys.</summary>
    private static List<string> DroppedKeys(IEnumerable<ModelFidelityRow> rows)
    {
        return rows.Where(static row => row.Outcome == ModelFidelityOutcome.Dropped)
            .Select(static row => Key(row.Target, row.FeatureId, row.ReasonCode))
            .Order(StringComparer.Ordinal)
            .ToList();
    }

    /// <summary>The Metadata rows a report carries on palette targets, as sorted keys.</summary>
    private static List<string> PaletteMetadataKeys(IEnumerable<ModelFidelityRow> rows)
    {
        return rows.Where(static row => row.Outcome == ModelFidelityOutcome.Metadata &&
                                        row.Target.Kind == SceneElementKind.Palette)
            .Select(static row => Key(row.Target, row.FeatureId, row.ReasonCode))
            .Order(StringComparer.Ordinal)
            .ToList();
    }

    /// <summary>A row's identity: target (kind and indices), feature id and reason.</summary>
    private static string Key(SceneElementRef target, string featureId, string reasonCode)
    {
        return string.Create(CultureInfo.InvariantCulture,
            $"{target.Kind} {target.Index}/{target.PrimitiveIndex}/{target.MorphTargetIndex} {featureId} {reasonCode}");
    }

    /// <summary>
    ///     Reads a mesh row as the shell does, with the classic companions over the row's data roots (conversion
    ///     purpose): a static row through <see cref="Cut1cXnGineCover.ReadAsync" />, a <c>.3DC</c> row from its folder
    ///     through the <c>.3DC</c> reader. Skips when the row's container is not on this machine.
    /// </summary>
    private async Task<ModelDocument> ReadMeshAsync(Cut1cCoverFile file)
    {
        RequireContainerBytes(file);
        var location = Cut1cXnGineCover.Location(file);
        Assert.True(location is not null, $"{file}: the source {file.Source} resolved bytes but no path.");
        var companions = ClassicModelCompanions.OpenDataRoots(ClassicModelCompanions.ChooseDataRoots(location, null));
        _owned.Add(companions);
        if (!IsFrameStack(file))
        {
            var read = await Cut1cXnGineCover.ReadAsync(file, ModelNativeDetail.Metadata, _owned, companions);
            return read.Result.Document;
        }

        var token = TestContext.Current.CancellationToken;
        var source = new FolderAssetSource(Path.GetDirectoryName(location)!);
        _owned.Add(source);
        var entry = await ClassicContainerFixture.FindEntryAsync(source, Path.GetFileName(location));
        var item = new ModelSourceItem(source, entry);
        ModelReadResult result;
        await using (var input = await item.OpenReadAsync(token))
        {
            await using var cache = BethesdaModelRegistration.CreateCache();
            var context = new ModelReadContext(item, input, cache,
                ModelNativeDetail.Metadata, new Dictionary<string, string>(StringComparer.Ordinal),
                new ModelCompanionResolver(companions.ResolveAsync), ModelReadPurpose.Conversion);
            result = new Redguard3DcModelReader().Read(item, context, token);
        }

        SceneValidation.ValidateStructure(result.Document, token);
        Assert.Equal(file.Sha256, result.Document.SourceProvenance!.Sha256);
        return result.Document;
    }

    /// <summary>The parsed <c>g2_scope.json</c>.</summary>
    /// <param name="SourceFormats">The reader formats the table covers.</param>
    /// <param name="Rules">One rule per allowed reason.</param>
    private sealed record G2Scope(IReadOnlyList<string> SourceFormats, IReadOnlyList<G2Rule> Rules)
    {
        /// <summary>Reads the table from this checkout (<c>tools/scripts/gate1c/g2_scope.json</c>).</summary>
        public static G2Scope Load()
        {
            var path = Cut1cOracleProcess.ScriptPath(ScopeFileName);
            Assert.True(File.Exists(path), $"the G2 scope table is missing: {path}");
            var root = JsonNode.Parse(File.ReadAllText(path))!.AsObject();
            Assert.Equal(ScopeSchema, root["schema"]!.GetValue<string>());
            var formats = root["sourceFormats"]!.AsArray().Select(static node => node!.GetValue<string>()).ToArray();
            var rules = root["allowed"]!.AsArray().Select(static node => G2Rule.Parse(node!.AsObject())).ToArray();
            return new G2Scope(formats, rules);
        }
    }

    /// <summary>One allowed reason of the table.</summary>
    /// <param name="ReasonCode">The writer reason code the rule allows.</param>
    /// <param name="FeatureId">The exact feature id, or null when the rule names a prefix.</param>
    /// <param name="FeatureIdPrefix">The feature id prefix (the attribute rule), or null.</param>
    /// <param name="TargetKind">The element kind the row must target.</param>
    /// <param name="Scope">The scope rule that must hold on the document.</param>
    /// <param name="AttributeNames">The attribute names the attribute rule allows (empty elsewhere).</param>
    /// <param name="Evidence">Per source format, the reader-evidence hops the reason rests on.</param>
    private sealed record G2Rule(
        string ReasonCode,
        string? FeatureId,
        string? FeatureIdPrefix,
        SceneElementKind TargetKind,
        string Scope,
        IReadOnlyList<string> AttributeNames,
        IReadOnlyDictionary<string, IReadOnlyList<string>> Evidence)
    {
        /// <summary>Parses one entry of the table's <c>allowed</c> list.</summary>
        public static G2Rule Parse(JsonObject rule)
        {
            var evidence = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);
            foreach (var (format, hops) in rule["evidence"]!.AsObject())
            {
                evidence[format] = hops!.AsArray().Select(static hop => hop!.GetValue<string>()).ToArray();
            }

            return new G2Rule(
                rule["reasonCode"]!.GetValue<string>(),
                rule["featureId"]?.GetValue<string>(),
                rule["featureIdPrefix"]?.GetValue<string>(),
                Enum.Parse<SceneElementKind>(rule["targetKind"]!.GetValue<string>()),
                rule["scope"]!.GetValue<string>(),
                rule["attributeNames"]?.AsArray().Select(static name => name!.GetValue<string>()).ToArray() ?? [],
                evidence);
        }
    }
}
