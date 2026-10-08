using System.Globalization;
using System.IO.Compression;
using System.Numerics;
using System.Text.Json;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Modeling;
using BethesdaMultitool.Core.Modeling.Nif;
using BethesdaMultitool.Tests.Core.Modeling.Nif;
using BethesdaMultitool.Tests.Helpers;
using SharpGLTF.Schema2;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Export;
using Slfx77.Multitool.Core.Models.Sources;
using Slfx77.Multitool.Core.Settings;
using Slfx77.Multitool.Media.Blender;
using Slfx77.Multitool.Media.Blender.Package;
using Slfx77.Multitool.Media.Models;
using Xunit;
using static BethesdaMultitool.Tests.Core.Modeling.RealAsset.Cut2NifLinearRestCensusExpectations;

namespace BethesdaMultitool.Tests.Core.Modeling.RealAsset;

/// <summary>
///     Bucket B acceptance of the exact-rest reader rule (B1) on the two in-scope census rows: a stored rotation that is
///     not orthonormal is read as its stored linear-slot components, bit for bit, wherever the node is read (its own
///     file, or every paired <c>.kf</c> read over it), with or without a driver. Expectations come from the measured
///     census rows (<see cref="Cut2NifLinearRestCensusExpectations" />), never from NifModelTransform. B2 (design
///     section 16) adds how both Shared model writers write and report those nodes: the driven pelvis as its written
///     components beside the shared linear-rest rows, the undriven minigun Root as its exact stored matrix with no
///     such row.
/// </summary>
/// <remarks>
///     Every B1 test fails on the reader before B1, which wrote both nodes matrix-only: no
///     <see cref="SceneNode.LocalLinearTrs" />, no clip-start diagnostic, and a slaughterfish document that Shared's
///     structure validation refuses ("Transform channels require explicit authored base components; matrix
///     decomposition is not implicit."). The B2 slaughterfish tests fail before Shared S2 and S3: the GLB writer
///     reports no linear-rest row, and the Blender writer refuses the '(controllers)' clip ("Animated native
///     components require an authored local TRS basis."). The B2 minigun test guards the unchanged undriven path and
///     passes with or without them. A writer refusal is a finding, recorded in the assertion message and never
///     skipped. Each test also carries a control that rejects a named wrong reading.
/// </remarks>
[Trait("Category", TestCategories.BucketB)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class Cut2NifLinearRestCensusTests : IDisposable
{
    private const string PelvisName = "Bip01 Pelvis";
    private const string TurnRightKf = "meshes/creatures/slaughterfish/swimturnright.kf";

    /// <summary>
    ///     Oblivion's meters per unit as the reader declares it for the 20.0.0.4 key (GameProfiles, RE-1: 128 units
    ///     are 6 feet at 10 Havok units per meter, so 69.9904 units per meter). The Blender package root scale is this
    ///     value times the option scale (1), never rounded.
    /// </summary>
    private const double OblivionMetersPerUnit = 1d / 69.9904;

    /// <summary>
    ///     The GLB writer's unit factor: the coordinate parent stores <see cref="OblivionMetersPerUnit" /> as Float32.
    /// </summary>
    private const double GlbMetersPerUnit = (float)OblivionMetersPerUnit;

    /// <summary>The pelvis node row's angle bound in degrees (census <c>angleBoundDegrees</c>).</summary>
    private const double PinnedAngleDegrees = 0.05751324886043081;

    /// <summary>
    ///     The document row's rest ratio on Shared's Float32 path (census <c>float32PathExtentRatio</c>, corrected by
    ///     TestOutput/exact-rest-extent-diagnosis-20261007).
    /// </summary>
    private const double PinnedExtentRatio = 0.00043613884738127683;

    /// <summary>
    ///     The worst node's rest displacement in source units (census <c>float32PathMaximumDisplacement</c>).
    /// </summary>
    private const double PinnedDisplacement = 0.04198924774512355;

    /// <summary>The rest extent in source units (census <c>restExtent</c>).</summary>
    private const double PinnedRestExtent = 96.2749546325465;

    /// <summary>
    ///     The node whose origin the written pelvis moves most (census <c>float32PathWorstName</c>, block 46).
    /// </summary>
    private const string WorstNodeName = "Bip01 Tail2";

    /// <summary>The writers' rotation budget in degrees (design section 10.2).</summary>
    private const double AngleBudgetDegrees = 0.1;

    /// <summary>The writers' rest-position budget, 2^-11 of the rest extent (design section 10.2).</summary>
    private const double ExtentBudget = 0.00048828125;

    /// <summary>The quantity every node row bounds (design section 10.2).</summary>
    private const string AngleDomain =
        "direction change of any local vector or normal where the written rotation stands in for the stored slot";

    /// <summary>The quantity the document row bounds (design section 10.2).</summary>
    private const string RatioDomain = "rest position displacement / rest extent";

    private const string NodeFeature = "transform/linear-rest";
    private const string DocumentFeature = "transform/linear-rest-positions";
    private const string LinearRestPrefix = "transform/linear-rest";
    private const string ReflectedScalePrefix = "animation/linear-rest-scale/";
    private const string MatrixFeature = "transform/matrix";
    private const string StaticHelperFeature = "transform/static-world-positions";
    private const string TransformFeature = "transform";

    /// <summary>The pelvis's written translation: the stored words (census <c>translationBits</c>).</summary>
    private static readonly uint[] WrittenTranslationBits = [3053716798, 1097475482, 1093892310];

    /// <summary>
    ///     The pelvis's written polar rotation, XYZW (befa4d8d 3f02bdfa befa4d8d 3f02d4b6; census
    ///     <c>linearRestMeasure.writtenRotationBits</c>).
    /// </summary>
    private static readonly uint[] WrittenRotationBits = [3204074893, 1057144314, 3204074893, 1057150134];

    /// <summary>The pelvis's written scale: the stored unit scale on every axis (census <c>scaleBits</c>).</summary>
    private static readonly uint[] UnitScaleBits = [0x3F800000, 0x3F800000, 0x3F800000];

    private string? _directory;

    /// <inheritdoc />
    public void Dispose()
    {
        if (_directory is not null)
        {
            try
            {
                Directory.Delete(_directory, true);
            }
            catch (IOException)
            {
                // A locked temporary file is left for the operating system to clean.
            }
        }
    }

    /// <summary>
    ///     The slaughterfish skeleton carries exactly one linear-slot node, the pelvis, with the stored words bit for bit
    ///     and a composite equal to the element rule. Controls: the census words read two words early (the misaligned
    ///     read the census rejects) disagree with the node; the threshold neighbour 'Bip01 Tail' (E 5.79e-6) stays TRS.
    ///     Fails before B1: the pelvis had no linear-slot components and validation refused the document.
    /// </summary>
    [Fact]
    public void Slaughterfish_CarriesExactlyOneLinearSlotNode_WithTheStoredWords()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var row = Require(SlaughterfishSha256);
        var document = ReadSkeleton().Result.Document;

        var pelvis = Assert.Single(document.Nodes, static node => node.LocalLinearTrs is not null);
        Assert.Equal(row["name"]!.GetValue<string>(), pelvis.Name);
        Assert.Equal(1, row["linearSlotNodes"]!.GetValue<int>());
        Assert.Empty(LinearProblems(pelvis, row));
        SceneValidation.ValidateStructure(document);

        var misaligned = row.DeepClone().AsObject();
        var words = row["translationBits"]!.AsArray().Skip(1).Concat(row["rotationBits"]!.AsArray().Take(7))
            .Select(static word => (JsonNode?)JsonValue.Create(word!.GetValue<uint>())).ToArray();
        misaligned["rotationBits"] = new JsonArray(words);
        Assert.NotEmpty(LinearProblems(pelvis, misaligned));

        var neighbour = row["thresholdNeighbour"]!.AsObject();
        var error = neighbour["orthonormalityError"]!.GetValue<double>();
        Assert.InRange(error, 1e-6, NifModelTransform.OrthonormalTolerance);
        var tail = Assert.Single(document.Nodes, node => node.Name == neighbour["name"]!.GetValue<string>());
        Assert.NotNull(tail.LocalTrs);
        Assert.Null(tail.LocalLinearTrs);
    }

    /// <summary>
    ///     The free-running clip drives the pelvis rotation only, as the census measured it (Keyed GamebryoSquad under the
    ///     PC Float32 policy, 14 keys; translation and scale NotDriven), so the slot is replaced on every frame and the
    ///     reader reports the clip-start departure (6.785e-4) once. Control: the departure the census measured from the
    ///     first stored key is the one the diagnostic states. Fails before B1: no diagnostic exists.
    /// </summary>
    [Fact]
    public void Slaughterfish_ControllersClip_DrivesThePelvisRotation_AndReportsTheClipStartDeparture()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var row = Require(SlaughterfishSha256);
        var drivers = row["drivers"]!.AsObject();
        var document = ReadSkeleton().Result.Document;
        var pelvis = Array.FindIndex(document.Nodes.ToArray(), static node => node.LocalLinearTrs is not null);
        Assert.True(pelvis >= 0);

        var clip = Assert.Single(document.Animations,
            static candidate => candidate.Name == NifModelAnimationReader.ControllersClipName);
        var rotation = Assert.Single(clip.TransformTracks,
            track => track.NodeIndex == pelvis && track.Property == SceneTransformProperty.Rotation);
        Assert.Equal(SceneAnimationChannelState.Keyed, rotation.State);
        Assert.Equal(SceneInterpolation.GamebryoSquad, rotation.Interpolation);
        Assert.Equal(SceneGamebryoSquadPolicy.PcFloat32, rotation.GamebryoSquadPolicy);
        Assert.Equal(drivers["rotationKeys"]!.GetValue<int>(), rotation.Times.Count);
        Assert.Equal("notDriven", drivers["translation"]!.GetValue<string>());
        Assert.Equal("notDriven", drivers["scale"]!.GetValue<string>());
        Assert.All(clip.TransformTracks.Where(track => track.NodeIndex == pelvis &&
                track.Property != SceneTransformProperty.Rotation),
            static track => Assert.Equal(SceneAnimationChannelState.NotDriven, track.State));
        Assert.DoesNotContain(clip.EulerRotationTracks, track => track.NodeIndex == pelvis);
        SceneValidation.ValidateStructure(document);

        var departure = NifModelLinearSlotDiagnostics.Departure(document.Nodes[pelvis].LocalLinearTrs!.Value, rotation);
        Assert.NotNull(departure);
        Assert.Equal(row["clipStartDeparture"]!.GetValue<double>(), departure.Value, 1e-12);
        Assert.InRange(departure.Value, 6.785e-4 - 2e-6, 6.785e-4 + 2e-6);
        var diagnostic = Assert.Single(document.Diagnostics,
            static d => d.Code == NifModelLinearSlotDiagnostics.Diagnostic);
        var text = NifModelTestSupport.DiagnosticText(diagnostic);
        var block = row["block"]!.GetValue<int>();
        Assert.Contains(string.Create(CultureInfo.InvariantCulture, $"Block {block} (NiNode) '{PelvisName}'"), text,
            StringComparison.Ordinal);
        Assert.Contains(departure.Value.ToString("R", CultureInfo.InvariantCulture), text, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Every paired <c>.kf</c> the census lists (18, all admitted by the probe's 20.0.0.4 rules) is read over the
    ///     pinned skeleton and carries the skeleton document's pelvis components bit for bit, with no clip-start
    ///     diagnostic (a binding normalizes as Shared does). Control: <c>swimturnright.kf</c> drives the pelvis with a
    ///     constant rotation whose matrix is not the stored slot, so a base derived from any clip would differ between
    ///     the files. Fails before B1: no file carried linear-slot components.
    /// </summary>
    [Fact]
    public void Slaughterfish_PairedKf_CarryTheSkeletonsLinearSlotComponents()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var row = Require(SlaughterfishSha256);
        var (skeletonFile, skeletonBytes, skeleton) = ReadSkeleton();
        var expected = Assert.Single(skeleton.Document.Nodes, static node => node.LocalLinearTrs is not null);
        var name = "pinned/" + skeletonFile.Entry;
        var options = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [BethesdaModelRegistration.SkeletonOption] = name
        };
        var paired = row["pairedKf"]!.AsArray().Select(static candidate => candidate!.AsObject()).ToArray();
        var probeAdmitted = paired.Count(static candidate => candidate["probeAdmitted"]!.GetValue<bool>());
        Assert.Equal(18, paired.Length);
        Assert.Equal(18, probeAdmitted);

        var refusals = new List<string>();
        var read = 0;
        var constantControl = false;
        foreach (var kf in paired.Where(static candidate => candidate["probeAdmitted"]!.GetValue<bool>()))
        {
            var entry = kf["entry"]!.GetValue<string>();
            var file = new Cut1aCoverFile(skeletonFile.Key, "kf", skeletonFile.Source, entry,
                kf["sha256"]!.GetValue<string>(), kf["size"]!.GetValue<long>(),
                skeletonFile.AlsoIn.Select(source => new Cut1aCoverSource(source.Source, entry)).ToArray());
            var bytes = Cut1aFixtureResolver.Require(file);
            ModelReadResult result;
            try
            {
                result = NifModelTestSupport.ReadWith(bytes, NifModelKfFixtures.OneFile(name, skeletonBytes),
                    path: file.DataRelativePath, options: options);
            }
            catch (NotSupportedException refusal)
            {
                refusals.Add(entry + ": " + refusal.Message);
                continue;
            }

            read++;
            var document = result.Document;
            var node = Assert.Single(document.Nodes, static candidate => candidate.LocalLinearTrs is not null);
            Assert.Equal(PelvisName, node.Name);
            Assert.Equal(Elements(expected.LocalLinearTrs!.Value.RotationSlot).Select(Bits),
                Elements(node.LocalLinearTrs!.Value.RotationSlot).Select(Bits));
            Assert.Empty(LinearProblems(node, row));
            Assert.Equal(Elements(expected.LocalTransform).Select(Bits), Elements(node.LocalTransform).Select(Bits));
            Assert.DoesNotContain(document.Diagnostics, static d => d.Code == NifModelLinearSlotDiagnostics.Diagnostic);
            SceneValidation.ValidateStructure(document);

            if (entry == TurnRightKf)
            {
                var pelvis = Array.FindIndex(document.Nodes.ToArray(), static n => n.LocalLinearTrs is not null);
                var rotation = Assert.Single(Assert.Single(document.Animations).TransformTracks,
                    track => track.NodeIndex == pelvis && track.Property == SceneTransformProperty.Rotation);
                Assert.Equal(SceneAnimationChannelState.Constant, rotation.State);
                var departure = NifModelLinearSlotDiagnostics.Departure(node.LocalLinearTrs.Value, rotation);
                Assert.True(departure > 1e-5, $"{entry}: the constant rotation departs by {departure}.");
                constantControl = true;
            }
        }

        // The admitted count is pinned to the probe's: a reader refusal is a finding to examine, never a skip.
        Assert.True(refusals.Count == 0, "Refused: " + string.Join("; ", refusals));
        Assert.Equal(probeAdmitted, read);
        Assert.True(constantControl, "The constant-rotation control did not run.");
    }

    /// <summary>
    ///     FO3's minigun shell casing 'Root' (rows (0, 1, 0), (-1, 0, 0), (0, 0, 0.6); E 0.64) carries the stored
    ///     components bit for bit although nothing drives it, and is not reported. Control: no clip of the document
    ///     targets the node, so the form is emitted by the stored matrix alone, not by a driver. Fails before B1: the
    ///     node was matrix-only.
    /// </summary>
    [Fact]
    public void MinigunShellCasingRoot_CarriesTheStoredComponents_WithoutADriver()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var row = Require(MinigunSha256);
        var file = Cut1aCoverManifest.Require(MinigunSha256);
        var bytes = Cut1aFixtureResolver.Require(file);
        var document = NifModelTestSupport.Read(bytes, path: file.DataRelativePath).Document;

        var root = Assert.Single(document.Nodes, static node => node.LocalLinearTrs is not null);
        Assert.Equal(row["name"]!.GetValue<string>(), root.Name);
        Assert.Empty(LinearProblems(root, row));
        Assert.Equal(1, row["linearSlotNodes"]!.GetValue<int>());
        var index = Array.FindIndex(document.Nodes.ToArray(), static node => node.LocalLinearTrs is not null);
        Assert.All(document.Animations, clip =>
        {
            Assert.DoesNotContain(clip.TransformTracks, track => track.NodeIndex == index);
            Assert.DoesNotContain(clip.EulerRotationTracks, track => track.NodeIndex == index);
        });
        Assert.Empty(SceneLinearRestFidelity.Targets(document, TestContext.Current.CancellationToken));
        Assert.DoesNotContain(document.Diagnostics, static d => d.Code == NifModelLinearSlotDiagnostics.Diagnostic);
        SceneValidation.ValidateStructure(document);
    }

    /// <summary>
    ///     Shared's writer-side measurement of the slaughterfish (the polar rotation standing in for the stored slot)
    ///     equals an independent test-side composition and the census row's Float32-path value at Bip01 Tail2, within
    ///     the 2^-11 budget; the design recheck's binary64-matrix value (4.3611e-4) agrees within the measured 3e-8 the
    ///     two rotation-matrix constructions differ by. Control: the normalized interpolator static in place of the
    ///     polar rotation gives 5.0737e-4, over the budget, so the budget discriminates the polar choice. Fails before
    ///     B1: the document had no linear-slot node, so nothing was measured.
    /// </summary>
    [Fact]
    public void Slaughterfish_LinearRestMeasurement_IsWithinTheExtentBudget()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var cancellationToken = TestContext.Current.CancellationToken;
        var row = Require(SlaughterfishSha256);
        var measured = row["linearRestMeasure"]!.AsObject();
        var document = ReadSkeleton().Result.Document;
        var pelvis = Array.FindIndex(document.Nodes.ToArray(), static node => node.LocalLinearTrs is not null);
        Assert.True(pelvis >= 0);
        var linear = document.Nodes[pelvis].LocalLinearTrs!.Value;

        var measurement = SceneLinearRestFidelity.Measure(document, cancellationToken);
        Assert.Null(measurement.Limitation);
        var target = Assert.Single(measurement.Nodes);
        Assert.Equal(pelvis, target.NodeIndex);
        var ratio = Assert.NotNull(measurement.ExtentRatio);
        Assert.Equal("Bip01 Tail2", document.Nodes[Assert.NotNull(measurement.WorstNode)].Name);
        Assert.Equal(measured["restExtent"]!.GetValue<double>(), measurement.RestExtent, 1e-9);
        Assert.Equal(measured["float32PathExtentRatio"]!.GetValue<double>(), ratio, 1e-10);
        Assert.Equal(measured["extentRatio"]!.GetValue<double>(), ratio, 1e-7);
        Assert.Equal(measured["angleBoundDegrees"]!.GetValue<double>(), target.AngleBoundDegrees, 1e-9);
        Assert.True(measurement.IsWithinLimits);

        var written = SceneLinearRestFidelity.WrittenComponents(linear);
        var expectedBits = measured["writtenRotationBits"]!.AsArray().Select(static word => word!.GetValue<uint>())
            .ToArray();
        var writtenBits = new[]
        {
            Bits(written.Rotation.X), Bits(written.Rotation.Y), Bits(written.Rotation.Z), Bits(written.Rotation.W)
        };
        Assert.Equal(expectedBits, writtenBits);
        var (testSide, worst) = RestRatio(document, pelvis, written.ToMatrix());
        Assert.Equal(ratio, testSide, 1e-12);
        Assert.Equal(measurement.WorstNode, worst);

        var drivers = row["drivers"]!.AsObject();
        var staticWords = drivers["staticRotationBits"]!.AsArray().Select(static word => word!.GetValue<uint>())
            .Select(BitConverter.UInt32BitsToSingle).ToArray();
        double w = staticWords[0], x = staticWords[1], y = staticWords[2], z = staticWords[3];
        var length = Math.Sqrt(x * x + y * y + z * z + w * w);
        var normalized = new Quaternion((float)(x / length), (float)(y / length), (float)(z / length),
            (float)(w / length));
        var (control, _) = RestRatio(document, pelvis,
            new SceneTrs(linear.Translation, normalized, linear.Scale).ToMatrix());
        Assert.Equal(measured["float32PathNormalizedStaticRatio"]!.GetValue<double>(), control, 1e-10);
        Assert.True(control > SceneLinearRestFidelity.MaximumExtentRatio,
            $"The normalized static's ratio {control} does not exceed the budget, so the budget cannot discriminate.");
    }

    /// <summary>
    ///     B2, GLB writer: the plan and the resolved report carry exactly the shared linear-rest rows of the
    ///     slaughterfish (<see cref="SceneLinearRestFidelity.CreateRows" /> over its measurement with the writer's
    ///     Float32 unit factor, (float)(1 / 69.9904)), pinned as measured: the pelvis node row Approximated
    ///     (transform.linear-rest-polar, 0.0575 degrees against 0.1) naming the '(controllers)' clip as the one that
    ///     replaces the slot, and the document row Approximated (transform.linear-rest-positions-measured, ratio
    ///     4.3614e-4 against 2^-11 at Bip01 Tail2). The pelvis gets no transform/matrix row and no static helper and,
    ///     its slot not being reflected, no derived scale-channel row. The skeleton draws nothing, so the writer skips
    ///     the file; the written components are read back from the Blender package instead. Control: the rows built
    ///     with the unrounded factor differ in the document text (rejects "the GLB writer reports the unrounded
    ///     factor"). Fails before S2: the writer reports no linear-rest row.
    /// </summary>
    [Fact]
    public async Task Slaughterfish_GlbWriter_ReportsTheSharedLinearRestRows_WithItsFloat32UnitFactor()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var token = TestContext.Current.CancellationToken;
        AssertPinsMatchTheCensus(Require(SlaughterfishSha256));
        var document = ReadSkeleton().Result.Document;
        var measurement = MeasurePinned(document);
        var expected = SceneLinearRestFidelity.CreateRows(measurement, GlbMetersPerUnit, token).ToArray();

        var (writer, environment, plan) = await PlanGlbAsync(document);

        var planned = LinearRestRows(plan.Fidelity.Rows);
        Assert.Equal(expected, planned);
        AssertPinnedRows(document, planned);
        Assert.Contains(" m) at node ", planned[1].Description, StringComparison.Ordinal);
        var unrounded = SceneLinearRestFidelity.CreateRows(measurement, OblivionMetersPerUnit, token).ToArray();
        Assert.NotEqual(unrounded[1].Description, planned[1].Description);
        var pelvis = NodeIndex(document, PelvisName);
        Assert.DoesNotContain(plan.Fidelity.Rows,
            candidate => candidate.Target == NodeRef(pelvis) && candidate.FeatureId == MatrixFeature);
        Assert.DoesNotContain(plan.Fidelity.Rows, static candidate => candidate.FeatureId == StaticHelperFeature);
        Assert.DoesNotContain(plan.Fidelity.Rows,
            static candidate => candidate.FeatureId.StartsWith(ReflectedScalePrefix, StringComparison.Ordinal));

        var (resolved, refusal) = Attempt(() => ModelGlbWriter.ResolvePlan(plan, environment, token));
        Assert.True(refusal is null, RefusalMessage("GLB", refusal));
        Assert.NotNull(resolved);
        Assert.Equal(expected, LinearRestRows(resolved.Rows));

        var output = Path.Combine(OutputDirectory(), "skeleton.glb");
        var result = await writer.WriteAsync(new ModelWriteRequest(plan, output), token);
        Assert.Equal(ModelItemOutcome.Skipped, result.Outcome);
        Assert.Equal("No drawable geometry is selected.", result.Reason);
        Assert.False(File.Exists(output));
    }

    /// <summary>
    ///     B2, Blender writer: its plan carries exactly the shared rows built with the package root scale,
    ///     MetersPerUnit times the option scale (1), unrounded, pinned as in the GLB test. The pelvis node row equals
    ///     the GLB writer's row exactly; the document rows agree in target, outcome, code and bounds and differ only in
    ///     their text, each writer stating the meters of its own factor. The pelvis has no transform row (its matrix
    ///     branch would describe a layout the importer does not build). Controls: the threshold neighbour 'Bip01 Tail'
    ///     keeps its Exact node-trs transform row (rejects "the transform row is dropped for every node"), and the GLB
    ///     document text differs from this one (rejects "both writers report one factor"). Fails before S3: admission
    ///     refuses the '(controllers)' clip on the pelvis, which has no authored TRS.
    /// </summary>
    [Fact]
    public async Task Slaughterfish_BlenderWriter_ReportsTheSameRows_WithItsUnroundedUnitFactor()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var token = TestContext.Current.CancellationToken;
        var census = Require(SlaughterfishSha256);
        AssertPinsMatchTheCensus(census);
        var document = ReadSkeleton().Result.Document;
        var measurement = MeasurePinned(document);
        var expected = SceneLinearRestFidelity.CreateRows(measurement, OblivionMetersPerUnit, token).ToArray();
        var (_, _, glbPlan) = await PlanGlbAsync(document);
        var glbRows = LinearRestRows(glbPlan.Fidelity.Rows);

        var (plan, refusal) = Attempt(() => PlanBlend(document));
        Assert.True(refusal is null, RefusalMessage("Blender", refusal));
        Assert.NotNull(plan);

        var planned = LinearRestRows(plan.Fidelity.Rows);
        Assert.Equal(expected, planned);
        AssertPinnedRows(document, planned);
        Assert.Contains(" m) at node ", planned[1].Description, StringComparison.Ordinal);
        Assert.Equal(2, glbRows.Length);
        Assert.Equal(glbRows[0], planned[0]);
        Assert.Equal(glbRows[1].Target, planned[1].Target);
        Assert.Equal(glbRows[1].FeatureId, planned[1].FeatureId);
        Assert.Equal(glbRows[1].Outcome, planned[1].Outcome);
        Assert.Equal(glbRows[1].ReasonCode, planned[1].ReasonCode);
        Assert.Equal(glbRows[1].Bounds, planned[1].Bounds);
        Assert.NotEqual(glbRows[1].Description, planned[1].Description);

        var pelvis = NodeIndex(document, PelvisName);
        Assert.DoesNotContain(plan.Fidelity.Rows,
            candidate => candidate.Target == NodeRef(pelvis) && candidate.FeatureId == TransformFeature);
        var tail = NodeIndex(document, census["thresholdNeighbour"]!["name"]!.GetValue<string>());
        var kept = Assert.Single(plan.Fidelity.Rows,
            candidate => candidate.Target == NodeRef(tail) && candidate.FeatureId == TransformFeature);
        Assert.Equal(ModelFidelityOutcome.Exact, kept.Outcome);
        Assert.Equal("node-trs", kept.ReasonCode);
    }

    /// <summary>
    ///     B2, Blender package: the manifest writes the pelvis <c>trs</c> as its written components bit for bit (the
    ///     stored translation words, the polar rotation befa4d8d 3f02bdfa befa4d8d 3f02d4b6 and unit scale), keeps
    ///     <c>localMatrix</c> as the exact stored composite (the census words through the element rule) and declares
    ///     no <c>directMatrix</c>, so the importer builds the object on its ordinary TRS path; the '(controllers)' clip
    ///     is packaged with the pelvis rotation channel. The GLB writer skips the skeleton, so this is the output the
    ///     written components are read back from. Control: the written components' own composite differs from the
    ///     stored composite, so the <c>localMatrix</c> check rejects "the package writes the written TRS as the local
    ///     matrix". Fails before S3: admission refuses the clip, and a node without authored TRS gets no <c>trs</c>.
    /// </summary>
    [Fact]
    public async Task Slaughterfish_BlenderPackage_WritesThePelvisAsItsWrittenComponents_BesideTheExactMatrix()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var census = Require(SlaughterfishSha256);
        AssertPinsMatchTheCensus(census);
        var document = ReadSkeleton().Result.Document;
        var pelvis = NodeIndex(document, PelvisName);
        Assert.Empty(LinearProblems(document.Nodes[pelvis], census));
        var (plan, refusal) = Attempt(() => PlanBlend(document));
        Assert.True(refusal is null, RefusalMessage("Blender", refusal));
        Assert.NotNull(plan);

        var (manifest, nodes) = await PackageAsync(plan, "skeleton");

        var node = manifest.Nodes[pelvis];
        Assert.Equal(PelvisName, node.Name);
        var trs = node.Trs;
        Assert.NotNull(trs);
        Assert.Equal(WrittenTranslationBits, FloatBits(trs.Translation));
        Assert.Equal(WrittenRotationBits, FloatBits(trs.Rotation));
        Assert.Equal(UnitScaleBits, FloatBits(trs.Scale));
        var stored = MatrixBits(document.Nodes[pelvis].LocalTransform);
        Assert.Equal(stored, FloatBits(node.LocalMatrix));
        Assert.Null(node.DirectMatrix);
        Assert.True(nodes[pelvis].TryGetProperty("trs", out _));
        Assert.False(nodes[pelvis].TryGetProperty("directMatrix", out _));
        var written = new SceneTrs(VectorFromBits(WrittenTranslationBits), QuaternionFromBits(WrittenRotationBits),
            Vector3.One);
        Assert.NotEqual(stored, MatrixBits(written.ToMatrix()));

        var animations = manifest.Animations;
        Assert.NotNull(animations);
        var controllers = ControllersClip(document);
        var clip = Assert.Single(animations, candidate => candidate.SourceIndex == controllers);
        Assert.Contains(clip.Channels, channel => channel.Node == pelvis && channel.Property == "Rotation");
    }

    /// <summary>
    ///     B2, FO3 minigun shell casing 'Root', an undriven linear slot: neither writer targets it. The GLB plan has
    ///     no linear-rest row, no transform/matrix row and no static helper, and the written GLB keeps Root's glTF
    ///     <c>matrix</c>, whose LocalMatrix bits equal the document's LocalTransform bits. The Blender plan has no
    ///     linear-rest row and keeps Root's Exact node-matrix transform row; the package manifest node has no
    ///     <c>trs</c> and no <c>directMatrix</c>, and its <c>localMatrix</c> is the stored composite bit for bit. The
    ///     file is read with texture companions over the FO3 Data folder, as the gate conversions are, so its
    ///     materials resolve. Control: Root carries the linear-slot form (the census words bit for bit), so "every
    ///     linear-slot node is written as components" would give it a <c>trs</c> and a linear-rest row; the writers
    ///     follow the driver, not the form. Passes before S2 and S3 as well: it guards the unchanged undriven path.
    /// </summary>
    [Fact]
    public async Task MinigunShellCasingRoot_BothWriters_KeepTheExactStoredMatrix_WithoutALinearRestRow()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var token = TestContext.Current.CancellationToken;
        var census = Require(MinigunSha256);
        var file = Cut1aCoverManifest.Require(MinigunSha256);
        var bytes = Cut1aFixtureResolver.Require(file);
        var build = Cut1aProbeExpectations.Require(file)["textures"]!["build"]!.GetValue<string>();
        var folder = Cut1aFixtureResolver.DataFolder(build);
        Assert.SkipWhen(folder is null, RealAssetPaths.SkipMessage($"the Data folder {build}"));
        Assert.NotNull(folder);
        await using var companions = new BethesdaTextureCompanions(folder, folder.Label, ownsFileSystem: false);
        var document = NifModelTestSupport.ReadWith(bytes, companions.ResolveAsync, path: file.DataRelativePath)
            .Document;
        var root = NodeIndex(document, census["name"]!.GetValue<string>());
        Assert.Empty(LinearProblems(document.Nodes[root], census));
        Assert.Empty(SceneLinearRestFidelity.Targets(document, token));
        var stored = MatrixBits(document.Nodes[root].LocalTransform);

        var (writer, _, plan) = await PlanGlbAsync(document);
        Assert.Empty(LinearRestRows(plan.Fidelity.Rows));
        Assert.DoesNotContain(plan.Fidelity.Rows,
            candidate => candidate.Target == NodeRef(root) && candidate.FeatureId == MatrixFeature);
        Assert.DoesNotContain(plan.Fidelity.Rows, static candidate => candidate.FeatureId == StaticHelperFeature);
        var output = Path.Combine(OutputDirectory(), "minigunshellcasing.glb");
        var result = await writer.WriteAsync(new ModelWriteRequest(plan, output), token);
        Assert.Equal(ModelItemOutcome.Converted, result.Outcome);
        Assert.Empty(LinearRestRows(result.Fidelity.Rows));
        var graph = ModelRoot.Load(output);
        var glbRoot = graph.LogicalNodes[root];
        Assert.Equal(document.Nodes[root].Name, glbRoot.Name);
        Assert.NotNull(JsonNode.Parse(graph.GetJsonPreview())!["nodes"]![root]!["matrix"]);
        Assert.Equal(stored, MatrixBits(glbRoot.LocalMatrix));

        var blend = PlanBlend(document);
        Assert.Empty(LinearRestRows(blend.Fidelity.Rows));
        var transform = Assert.Single(blend.Fidelity.Rows,
            candidate => candidate.Target == NodeRef(root) && candidate.FeatureId == TransformFeature);
        Assert.Equal(ModelFidelityOutcome.Exact, transform.Outcome);
        Assert.Equal("node-matrix", transform.ReasonCode);
        var (manifest, nodes) = await PackageAsync(blend, "minigunshellcasing");
        var node = manifest.Nodes[root];
        Assert.Equal(document.Nodes[root].Name, node.Name);
        Assert.Null(node.Trs);
        Assert.False(nodes[root].TryGetProperty("trs", out _));
        Assert.Null(node.DirectMatrix);
        Assert.Equal(stored, FloatBits(node.LocalMatrix));
    }

    private static (Cut1aCoverFile File, byte[] Bytes, ModelReadResult Result) ReadSkeleton()
    {
        var file = Cut2NifK1CoverManifest.Require(SlaughterfishSha256);
        var bytes = Cut1aFixtureResolver.Require(file);
        return (file, bytes, NifModelTestSupport.Read(bytes, path: file.DataRelativePath));
    }

    /// <summary>
    ///     The pinned literals are the census row's measured values (corrected by
    ///     TestOutput/exact-rest-extent-diagnosis-20261007), so editing either alone fails.
    /// </summary>
    private static void AssertPinsMatchTheCensus(JsonObject census)
    {
        var measured = census["linearRestMeasure"]!.AsObject();
        Assert.Equal(PinnedAngleDegrees, measured["angleBoundDegrees"]!.GetValue<double>());
        Assert.Equal(PinnedExtentRatio, measured["float32PathExtentRatio"]!.GetValue<double>());
        Assert.Equal(PinnedDisplacement, measured["float32PathMaximumDisplacement"]!.GetValue<double>());
        Assert.Equal(PinnedRestExtent, measured["restExtent"]!.GetValue<double>());
        Assert.Equal(ExtentBudget, measured["budget"]!.GetValue<double>());
        Assert.Equal(WorstNodeName, measured["float32PathWorstName"]!.GetValue<string>());
        Assert.Equal(WrittenRotationBits, UintWords(measured["writtenRotationBits"]!));
        Assert.Equal(WrittenTranslationBits, UintWords(census["translationBits"]!));
        Assert.Equal(UnitScaleBits, Enumerable.Repeat(census["scaleBits"]!.GetValue<uint>(), 3));
    }

    /// <summary>
    ///     Shared's writer-side measurement of the slaughterfish, pinned: the document declares Oblivion's units, the
    ///     one target is the pelvis, the '(controllers)' clip alone replaces its slot, and the angle bound, worst node,
    ///     displacement, extent and ratio are the measured values. Both writers build their rows from this
    ///     measurement.
    /// </summary>
    private static SceneLinearRestMeasurement MeasurePinned(ModelDocument document)
    {
        var units = document.Units;
        Assert.NotNull(units);
        Assert.Equal(OblivionMetersPerUnit, units.MetersPerUnit);
        var measurement = SceneLinearRestFidelity.Measure(document, TestContext.Current.CancellationToken);
        Assert.Null(measurement.Limitation);
        var target = Assert.Single(measurement.Nodes);
        Assert.Equal(NodeIndex(document, PelvisName), target.NodeIndex);
        Assert.Equal(ControllersClip(document), Assert.Single(target.SlotReplacingClips));
        Assert.Equal(PinnedAngleDegrees, target.AngleBoundDegrees, 1e-9);
        Assert.Equal(NodeIndex(document, WorstNodeName), measurement.WorstNode);
        Assert.Equal(PinnedDisplacement, measurement.MaximumDisplacement, 1e-10);
        Assert.Equal(PinnedRestExtent, measurement.RestExtent, 1e-9);
        Assert.Equal(PinnedExtentRatio, Assert.NotNull(measurement.ExtentRatio), 1e-10);
        return measurement;
    }

    /// <summary>
    ///     The two slaughterfish linear-rest rows as design section 10.2 states them: the pelvis node row Approximated
    ///     within the 0.1-degree budget naming the slot-replacing clip, then the document row Approximated within 2^-11
    ///     at the worst node.
    /// </summary>
    private static void AssertPinnedRows(ModelDocument document, ModelFidelityRow[] rows)
    {
        Assert.Equal(2, rows.Length);
        var node = rows[0];
        Assert.Equal(NodeRef(NodeIndex(document, PelvisName)), node.Target);
        Assert.Equal(NodeFeature, node.FeatureId);
        Assert.Equal(ModelFidelityOutcome.Approximated, node.Outcome);
        Assert.Equal("transform.linear-rest-polar", node.ReasonCode);
        var angle = node.Bounds;
        Assert.NotNull(angle);
        Assert.Equal(AngleDomain, angle.Domain);
        Assert.Equal("degrees", angle.Unit);
        Assert.Equal(AngleBudgetDegrees, angle.MaximumError);
        Assert.Equal(PinnedAngleDegrees, Assert.NotNull(angle.ObservedError), 1e-9);
        Assert.Contains(
            string.Create(CultureInfo.InvariantCulture, $"Clip {ControllersClip(document)} replaces the slot"),
            node.Description, StringComparison.Ordinal);

        var positions = rows[1];
        Assert.Equal(new SceneElementRef(SceneElementKind.Document), positions.Target);
        Assert.Equal(DocumentFeature, positions.FeatureId);
        Assert.Equal(ModelFidelityOutcome.Approximated, positions.Outcome);
        Assert.Equal("transform.linear-rest-positions-measured", positions.ReasonCode);
        var ratio = positions.Bounds;
        Assert.NotNull(ratio);
        Assert.Equal(RatioDomain, ratio.Domain);
        Assert.Equal("ratio", ratio.Unit);
        Assert.Equal(ExtentBudget, ratio.MaximumError);
        Assert.Equal(PinnedExtentRatio, Assert.NotNull(ratio.ObservedError), 1e-10);
        Assert.Contains(
            string.Create(CultureInfo.InvariantCulture,
                $" at node {NodeIndex(document, WorstNodeName)}, against a rest extent of "),
            positions.Description, StringComparison.Ordinal);
    }

    /// <summary>Plans the document with Shared's GLB writer under its empty option bag.</summary>
    private static async Task<(ModelGlbWriter Writer, ModelWriterEnvironment Environment, ModelWritePlan Plan)>
        PlanGlbAsync(ModelDocument document)
    {
        var token = TestContext.Current.CancellationToken;
        var writer = new ModelGlbWriter();
        var environment = await writer.PreflightAsync(new Dictionary<string, string>(StringComparer.Ordinal), token);
        return (writer, environment, writer.Plan(document, environment, new ModelConvertOptions(writer.Format), token));
    }

    /// <summary>
    ///     Plans the document with Shared's Blender writer through its package-only preflight (no Blender runs).
    /// </summary>
    private ModelWritePlan PlanBlend(ModelDocument document)
    {
        var token = TestContext.Current.CancellationToken;
        var writer = new ModelBlendWriter(
            new ExternalToolSettings(Path.Combine(OutputDirectory(), "blender-settings-unused.json")));
        var environment = ModelBlendWriter.PreflightPackage(new Dictionary<string, string>(StringComparer.Ordinal),
            token);
        return writer.Plan(document, environment, new ModelConvertOptions(writer.Format), token);
    }

    /// <summary>
    ///     Writes the plan's package (no Blender runs) and returns its manifest, typed and as the serialized node array
    ///     the importer reads (where an absent member is distinguishable from a present one).
    /// </summary>
    private async Task<(BlenderPackageManifest Manifest, JsonElement Nodes)> PackageAsync(ModelWritePlan plan,
        string name)
    {
        var token = TestContext.Current.CancellationToken;
        var path = Path.Combine(OutputDirectory(), name + ".zip");
        await ModelBlendWriter.WritePackageAsync(plan, path, token);
        await using var archive = await ZipFile.OpenReadAsync(path, token);
        var entry = archive.GetEntry(BlenderPackageWriter.ManifestEntryName);
        Assert.NotNull(entry);
        using var buffer = new MemoryStream();
        await using (var stream = await entry.OpenAsync(token))
        {
            await stream.CopyToAsync(buffer, token);
        }

        var bytes = buffer.ToArray();
        var manifest = JsonSerializer.Deserialize(bytes, BlenderPackageJsonContext.Default.BlenderPackageManifest);
        Assert.NotNull(manifest);
        using var json = JsonDocument.Parse(bytes);
        return (manifest, json.RootElement.GetProperty("nodes").Clone());
    }

    /// <summary>
    ///     Runs one writer step and returns a <see cref="NotSupportedException" /> as its message, so the caller
    ///     records the refusal in an assertion instead of skipping.
    /// </summary>
    private static (T? Value, string? Refusal) Attempt<T>(Func<T> step)
        where T : class
    {
        try
        {
            return (step(), null);
        }
        catch (NotSupportedException refusal)
        {
            return (null, refusal.Message);
        }
    }

    /// <summary>The finding a writer refusal of the slaughterfish records.</summary>
    private static string RefusalMessage(string writer, string? refusal)
    {
        return $"The {writer} writer refused the slaughterfish: {refusal} With Shared S2 and S3 the linear-rest " +
               "rows are reports and never a limitation, so a refusal there comes from another feature (the " +
               "'(controllers)' Gamebryo Squad clip is the one this skeleton adds). Record it as a finding; do not " +
               "skip.";
    }

    /// <summary>The rows of the shared linear-rest features, in report order.</summary>
    private static ModelFidelityRow[] LinearRestRows(IEnumerable<ModelFidelityRow> rows)
    {
        return rows.Where(static row => row.FeatureId.StartsWith(LinearRestPrefix, StringComparison.Ordinal))
            .ToArray();
    }

    /// <summary>The index of the single node with the given name.</summary>
    private static int NodeIndex(ModelDocument document, string name)
    {
        var nodes = document.Nodes.ToArray();
        var node = Assert.Single(nodes, candidate => candidate.Name == name);
        return Array.IndexOf(nodes, node);
    }

    /// <summary>The index of the free-running '(controllers)' clip.</summary>
    private static int ControllersClip(ModelDocument document)
    {
        var clips = document.Animations.ToArray();
        var clip = Assert.Single(clips,
            static candidate => candidate.Name == NifModelAnimationReader.ControllersClipName);
        return Array.IndexOf(clips, clip);
    }

    private static SceneElementRef NodeRef(int index)
    {
        return new SceneElementRef(SceneElementKind.Node, index);
    }

    private static uint[] MatrixBits(Matrix4x4 matrix)
    {
        return Elements(matrix).Select(Bits).ToArray();
    }

    private static uint[] FloatBits(IEnumerable<float> values)
    {
        return values.Select(Bits).ToArray();
    }

    private static uint[] UintWords(JsonNode words)
    {
        return words.AsArray().Select(static word => word!.GetValue<uint>()).ToArray();
    }

    private static Vector3 VectorFromBits(uint[] words)
    {
        return new Vector3(BitConverter.UInt32BitsToSingle(words[0]), BitConverter.UInt32BitsToSingle(words[1]),
            BitConverter.UInt32BitsToSingle(words[2]));
    }

    private static Quaternion QuaternionFromBits(uint[] words)
    {
        return new Quaternion(BitConverter.UInt32BitsToSingle(words[0]), BitConverter.UInt32BitsToSingle(words[1]),
            BitConverter.UInt32BitsToSingle(words[2]), BitConverter.UInt32BitsToSingle(words[3]));
    }

    /// <summary>
    ///     This test's temporary output directory, created on first use and deleted by <see cref="Dispose" />.
    /// </summary>
    private string OutputDirectory()
    {
        return _directory ??= Directory.CreateTempSubdirectory("bmt-linear-rest-").FullName;
    }

    /// <summary>
    ///     The largest node-origin displacement over the rest extent when one node's local is replaced, composed
    ///     independently of Shared: W = L * W[parent] in binary64 from the Float32 local coefficients, over every node
    ///     the scene reaches.
    /// </summary>
    private static (double Ratio, int Worst) RestRatio(ModelDocument document, int replaced, Matrix4x4 substitute)
    {
        var exact = Worlds(document, -1, default);
        var written = Worlds(document, replaced, substitute);
        double[] minimum = [double.MaxValue, double.MaxValue, double.MaxValue];
        double[] maximum = [double.MinValue, double.MinValue, double.MinValue];
        var largest = 0.0;
        var worst = -1;
        foreach (var (node, world) in exact.OrderBy(static pair => pair.Key))
        {
            var moved = written[node];
            var distance = 0.0;
            for (var axis = 0; axis < 3; axis++)
            {
                minimum[axis] = Math.Min(minimum[axis], world[12 + axis]);
                maximum[axis] = Math.Max(maximum[axis], world[12 + axis]);
                var delta = world[12 + axis] - moved[12 + axis];
                distance += delta * delta;
            }

            distance = Math.Sqrt(distance);
            if (distance > largest)
            {
                largest = distance;
                worst = node;
            }
        }

        var extent = Math.Sqrt(Enumerable.Range(0, 3).Sum(axis =>
            (maximum[axis] - minimum[axis]) * (maximum[axis] - minimum[axis])));
        return (largest / extent, worst);
    }

    private static Dictionary<int, double[]> Worlds(ModelDocument document, int replaced, Matrix4x4 substitute)
    {
        var worlds = new Dictionary<int, double[]>();
        var pending = new Queue<(int Node, double[]? Parent)>();
        foreach (var root in document.Scenes[0].RootNodeIndices)
        {
            pending.Enqueue((root, null));
        }

        while (pending.TryDequeue(out var item))
        {
            var local = Elements(item.Node == replaced ? substitute : document.Nodes[item.Node].LocalTransform)
                .Select(static value => (double)value).ToArray();
            var world = item.Parent is null ? local : Multiply(local, item.Parent);
            worlds.Add(item.Node, world);
            foreach (var child in document.Nodes[item.Node].Children)
            {
                pending.Enqueue((child, world));
            }
        }

        return worlds;
    }

    private static double[] Multiply(double[] left, double[] right)
    {
        var product = new double[16];
        for (var row = 0; row < 4; row++)
        {
            for (var column = 0; column < 4; column++)
            {
                var sum = 0.0;
                for (var k = 0; k < 4; k++)
                {
                    sum += left[row * 4 + k] * right[k * 4 + column];
                }

                product[row * 4 + column] = sum;
            }
        }

        return product;
    }
}
