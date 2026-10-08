using System.Globalization;
using System.Numerics;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Modeling;
using BethesdaMultitool.Core.Modeling.Nif;
using BethesdaMultitool.Tests.Core.Modeling.Nif;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Export;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;
using static BethesdaMultitool.Tests.Core.Modeling.RealAsset.Cut2NifLinearRestCensusExpectations;

namespace BethesdaMultitool.Tests.Core.Modeling.RealAsset;

/// <summary>
///     Bucket B acceptance of the exact-rest reader rule (B1) on the two in-scope census rows: a stored rotation that is
///     not orthonormal is read as its stored linear-slot components, bit for bit, wherever the node is read (its own
///     file, or every paired <c>.kf</c> read over it), with or without a driver. Expectations come from the measured
///     census rows (<see cref="Cut2NifLinearRestCensusExpectations" />), never from NifModelTransform.
/// </summary>
/// <remarks>
///     Every test fails on the reader before B1, which wrote both nodes matrix-only: no
///     <see cref="SceneNode.LocalLinearTrs" />, no clip-start diagnostic, and a slaughterfish document that Shared's
///     structure validation refuses ("Transform channels require explicit authored base components; matrix
///     decomposition is not implicit."). Each test also carries a control that rejects a named wrong reading.
/// </remarks>
[Trait("Category", TestCategories.BucketB)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class Cut2NifLinearRestCensusTests
{
    private const string PelvisName = "Bip01 Pelvis";
    private const string TurnRightKf = "meshes/creatures/slaughterfish/swimturnright.kf";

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

    private static (Cut1aCoverFile File, byte[] Bytes, ModelReadResult Result) ReadSkeleton()
    {
        var file = Cut2NifK1CoverManifest.Require(SlaughterfishSha256);
        var bytes = Cut1aFixtureResolver.Require(file);
        return (file, bytes, NifModelTestSupport.Read(bytes, path: file.DataRelativePath));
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
