using System.Buffers.Binary;
using System.Numerics;
using System.Security.Cryptography;
using BethesdaMultitool.Core.Actors.Dialogue;
using BethesdaMultitool.Core.Formats.Bsa.Extraction;
using BethesdaMultitool.Core.Formats.FaceGen.Tri;
using BethesdaMultitool.Core.Media.Audio.Lip;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Actors.Dialogue;

/// <summary>
///     The seven shipped FNV human face parts and the two hashed voice pairs against independent oracles: the Shared
///     part table (docs/m5-lip-clock-binding.md:102-112), and Python scans written from the published layouts
///     (TestOutput/phasef-speech-rig-20261005: scripts/fnv_head_parts_scan.py, receipt receipts/fnv-head-parts-scan.json;
///     scripts/fnv_lip_pairs_scan.py, receipt receipts/fnv-lip-pairs-scan.json; 2026-10-05; and
///     TestOutput/phasef-speech-rig-v2-20261006: scripts/fnv_rest_pose_scan.py, receipt receipts/fnv-rest-pose-scan.json,
///     2026-10-06, which hashes each bound block's whole stored vertex array). Sources are pinned by their own SHA-256,
///     never by the archive's.
/// </summary>
[Trait("Category", TestCategories.BucketB)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class ActorSpeechRigRetailTests
{
    /// <summary>The documented master value of fSpeechDelay (GMST 00056E31).</summary>
    private const float MasterSpeechDelay = 0.17f;

    /// <summary>The preview cadence the samples are taken at.</summary>
    private const int Cadence = 60;

    /// <summary>
    ///     Per part: the receipt's NIF and TRI hashes, the one geometry-data block whose oriented triangle multiset equals
    ///     the TRI's, the NIF's first vertex (exact float32), the bound block's stored-vertex bounds and whole-array hash
    ///     (the rest-pose scan), the TRI's triangle and degenerate counts, its morph labels in source order, and the
    ///     source morphs no LIP channel names (the receipt's morph lists less the part table's channels). Every float
    ///     literal rounds directly to the scanned float32 (scripts/emit_oracle_table.py, 63 of 63).
    /// </summary>
    private static readonly ActorSpeechPartOracle[] _parts =
    [
        new(ActorSpeechPartKind.Head, "headhuman",
            "B48C4AD89A78EC4819983E80D833C13F4FFE9DED3A2B13887EE371B385A05D97",
            "6262171EC744CF58EE7CF4E1FBE18482A8D589B948E6C968FF6CAAA8712C227C", 6, 1211, 238,
            new Vector3(0.999491394f, 6.76311636f, -0.757858276f),
            new Vector3(-6.2615814f, -6.251377f, -7.43544f), new Vector3(6.269848f, 9.559908f, 15.084885f),
            "08590be495d1251ef31b53fa47e0263e10251a066b92ef7bea4ec91bc6275a42", 2294, 0,
            [
                "Aah", "Anger", "BigAah", "BMP", "BrowDownLeft", "BrowDownRight", "BrowInLeft", "BrowInRight",
                "BrowUpLeft", "BrowUpRight", "ChJSh", "Disgust", "DST", "Ee", "Eh", "Fear", "FV", "Happy", "I", "K", "N",
                "Oh", "OohQ", "R", "Sad", "Surprise", "Th", "W", "MoodNeutral", "MoodAfraid", "MoodAnnoyed", "Cocky",
                "MoodDrugged", "MoodPleasant", "MoodAngry", "MoodSad", "Pained", "CombatAnger"
            ],
            ["BlinkLeft", "BlinkRight", "SquintLeft", "SquintRight", "LookDown", "LookLeft", "LookRight", "LookUp"],
            ["Anger", "Disgust", "Fear", "Happy", "Sad", "Surprise", "MoodNeutral", "MoodAfraid", "MoodAnnoyed", "Cocky",
                "MoodDrugged", "MoodPleasant", "MoodAngry", "MoodSad", "Pained", "CombatAnger"]),
        new(ActorSpeechPartKind.Mouth, "mouthhuman",
            "8969768B53BFD9C7AC2BBC8C5C34EDC8DA091AD2BE794ED1A833ACAD9ECC925E",
            "898B57ABB60A4706DA6C706B3950BFCECF91F5D6597CCC612CCED158C67CD744", 7, 27, 0,
            new Vector3(-0.99336195f, 1.40449452f, 4.44577742f),
            new Vector3(-2.2409332f, 1.4016548f, 0.36456552f), new Vector3(2.2272568f, 7.687074f, 5.209409f),
            "4297dc9cc1179b777b9f4ce3fd9c3da373dde4a2d6b53e51049310d3706f567a", 60, 22,
            ["Aah", "Anger", "BigAah", "Surprise", "W"], [], ["Anger", "Surprise"]),
        new(ActorSpeechPartKind.TeethLower, "teethlowerhuman",
            "CC6FC71BF7E1C87BD6008D96BE1A14877FBB690275EC8FFF757A38515AE35D18",
            "0336DF3EEF0F45841186712D29D3235F2DFB1C8D00F731C1A7D999D57CB46E76", 8, 14, 0,
            new Vector3(-1.65339208f, 4.14808989f, 1.67492914f),
            new Vector3(-1.6538169f, 4.138306f, 1.3863184f), new Vector3(1.6458919f, 7.4202504f, 2.6668296f),
            "b7acc4a833004c2ac17d1ce807d91728e7a30015ca82ac315e176876aa96a495", 12, 0,
            ["Aah", "BigAah", "Ee", "Eh", "Fear", "I", "K", "N", "Oh", "Th", "W", "CombatAnger"], [],
            ["Fear", "CombatAnger"]),
        new(ActorSpeechPartKind.TeethUpper, "teethupperhuman",
            "10A37CFE2B940FEE8C5C917570DF8A420F92FCFB4D1FA7CC8A559BC1D1533D47",
            "328D3D6C53D1D01D376AED350FCC627206770E1CFB1142A963DE0A3F42986574", 8, 14, 0,
            new Vector3(-1.97954249f, 3.84209108f, 3.39870667f),
            new Vector3(-1.9916081f, 3.833431f, 2.3724215f), new Vector3(2.0046022f, 7.592605f, 3.4318552f),
            "eeb6537ca4500d04c1e8e1be9bcbf172991b61d6e1dff6b3b821f453eef711a9", 15, 3, [], [], []),
        new(ActorSpeechPartKind.Tongue, "tonguehuman",
            "469E7BAAE276CAE083FEF50F3852022E2014F374D381EA32AC2694B865D5EBBB",
            "8C5105369F0EFB1D9E009B1CC7D5C8CCA6E44254FAAF26B941527A476780E38C", 7, 27, 0,
            new Vector3(-1.30800045f, 5.60752821f, 1.79801011f),
            new Vector3(-1.5349475f, 2.544447f, 1.6178101f), new Vector3(1.5145476f, 6.7916274f, 2.5907183f),
            "9eee03aad8374d7847677e27ddf5aa193dfa78d43bee2353e4a1698c088702dd", 57, 21,
            ["Aah", "BigAah", "Eh", "Fear", "N", "Oh", "Th", "W"], [], ["Fear"]),
        new(ActorSpeechPartKind.EyeLeft, "eyelefthuman",
            "AF8BB507BBE6C5D208305A3978B91572971C792AB19572246DDEF0D0972E0E70",
            "AB68E44B6227585116093E461562812A444466B1F648F192FA1612263A10019B", 7, 49, 196,
            new Vector3(-2.36175442f, 6.80394411f, 7.06537247f),
            new Vector3(-3.3307867f, 6.000774f, 6.274488f), new Vector3(-1.1472734f, 6.8507605f, 7.8256974f),
            "6cf7ceee66c16fc8f9e1da4e26700357d506e7caa3b2ba60d6db0f5e2863737d", 116, 35,
            [], ["LookDown", "LookLeft", "LookRight", "LookUp"], []),
        new(ActorSpeechPartKind.EyeRight, "eyerighthuman",
            "D3BDE10D59BA6422465674302BF1D8A983EE81B184DB0447CE69306655130FCF",
            "50AB3DF4C932DFC658C534B7C3C604C461237D07E7334BAC9020588404B92CD3", 7, 49, 196,
            new Vector3(2.36227608f, 6.8010788f, 7.0519557f),
            new Vector3(1.147751f, 5.9987984f, 6.268867f), new Vector3(3.3312445f, 6.8508196f, 7.813777f),
            "9cf7981a988891e80a9f2648c3e9308c6123a93b31e3704ebb6c52939ed93de1", 113, 32,
            [], ["LookDown", "LookLeft", "LookRight", "LookUp"], [])
    ];

    /// <summary>Requires the repository's explicit real-asset test opt-in.</summary>
    public ActorSpeechRigRetailTests() => BucketBTestGuard.SkipUnlessEnabled();

    /// <summary>
    ///     Every part binds the receipt's block with the receipt's hashes and counts. Its whole rest pose is the bound
    ///     block's stored vertex array: written as little-endian float32 it hashes to the rest-pose scan's hash of the
    ///     stored bytes, and its bounds and first vertex are the scans' (the first vertex differs from the TRI's on every
    ///     part), so a rest pose taken from the TRI, transformed, reordered or rounded fails. Its TRI carries exactly the
    ///     scanned morph labels in source order; the upper teeth carry none at all, which is the evidence that no channel
    ///     can move them. Its channel map is the Shared table, with Eee carried by the head and lower teeth through the Ee
    ///     repair and nothing carried by the upper teeth; the head transforms are unsupported; the undriven morphs are
    ///     exactly the receipt's expressions. Consistency only, not evidence: the geometry's non-degenerate facet count
    ///     equals the TRI's, which TriGeometryBinding requires of any successful bind.
    /// </summary>
    [Fact]
    public void HumanPartsBindTheIndependentlyScannedBlocks()
    {
        var rig = CreateRig(FaceGenMorphNamePolicy.Fallout3NewVegasEeCompatibility);

        foreach (var oracle in _parts)
        {
            var part = rig.Parts.Single(candidate => candidate.Kind == oracle.Kind);
            Assert.Equal(ActorSpeechPartStatus.Bound, part.Status);
            Assert.Equal(oracle.NifSha256, part.NifSha256);
            Assert.Equal(oracle.TriSha256, part.TriSha256);
            Assert.Equal(oracle.Block, part.GeometryBlockIndex);
            Assert.Equal(oracle.Vertices, part.Document!.Header.VertexCount);
            Assert.Equal(oracle.StatisticalVertices, part.Document.Header.StatisticalVertexCount);
            Assert.Equal(oracle.FirstVertex, part.RestPose.Span[0]);
            Assert.NotEqual(part.Document.Vertices.Span[0], part.RestPose.Span[0]);
            Assert.Equal(oracle.PositionsSha256, PositionsSha256(part.RestPose.Span));
            var (minimum, maximum) = Bounds(part.RestPose.Span);
            Assert.Equal(oracle.BoundsMin, minimum);
            Assert.Equal(oracle.BoundsMax, maximum);
            Assert.Equal(oracle.DifferentialLabels,
                part.Document.DifferentialMorphs.Select(static morph => morph.Label.Text));
            Assert.Equal(oracle.StatisticalLabels,
                part.Document.StatisticalMorphs.Select(static morph => morph.Label.Text));
            var topology = part.Topology!;
            Assert.Equal(oracle.TriTriangles, topology.TriFacets);
            Assert.Equal(oracle.TriDegenerates, topology.TriDegenerates);

            // Consistency, not evidence: a successful bind already requires equal non-degenerate facet multisets.
            Assert.Equal(oracle.TriTriangles - oracle.TriDegenerates, topology.GeometryFacets - topology.GeometryDegenerates);
            Assert.Equal(oracle.Undriven.Select(static label => "differential:" + label), part.UndrivenMorphs);
            foreach (var transform in new[] { 30, 31, 32 })
            {
                Assert.Equal(ActorSpeechChannelStatus.HeadTransformUnsupported, part.Channels[transform].Status);
            }
        }

        Assert.Equal(
            [ActorSpeechPartKind.Head, ActorSpeechPartKind.Mouth, ActorSpeechPartKind.TeethLower, ActorSpeechPartKind.Tongue],
            rig.GetCarriers(Track("Aah")));
        Assert.Equal([ActorSpeechPartKind.Head, ActorSpeechPartKind.TeethLower], rig.GetCarriers(Track("Eee")));
        Assert.Equal([ActorSpeechPartKind.Head, ActorSpeechPartKind.EyeLeft, ActorSpeechPartKind.EyeRight],
            rig.GetCarriers(Track("LookLeft")));
        Assert.Equal([ActorSpeechPartKind.Head], rig.GetCarriers(Track("BlinkLeft")));
        Assert.Equal(30, rig.Parts.Single(part => part.Kind == ActorSpeechPartKind.Head).Channels
            .Count(static row => row.Status == ActorSpeechChannelStatus.Mapped));
        Assert.All(Enumerable.Range(0, 33), channel =>
            Assert.DoesNotContain(ActorSpeechPartKind.TeethUpper, rig.GetCarriers(channel)));
    }

    /// <summary>
    ///     Single channels move exactly the parts whose morphs carry nonzero deltas: BigAah the head, mouth, lower teeth
    ///     and tongue; Aah the same parts but the mouth, whose Aah record is mapped yet holds no nonzero delta (0 of 27
    ///     vertices in the receipt); Eee the head and lower teeth (and nothing under the exact-source policy); LookLeft
    ///     only the eyes, because the head's LookLeft record is empty (Shared docs/m5-lip-clock-binding.md:111-112); the
    ///     three head transforms nothing. Every unmoved part is bit-identical to its rest pose. Wrong reading rejected:
    ///     moving every carrier of a channel would move the mouth on Aah.
    /// </summary>
    [Fact]
    public void SingleChannelsMoveExactlyTheCarryingParts()
    {
        var rig = CreateRig(FaceGenMorphNamePolicy.Fallout3NewVegasEeCompatibility);
        var exact = CreateRig(FaceGenMorphNamePolicy.ExactSource);

        AssertMoved(rig, Weights(("BigAah", 1f)), ActorSpeechPartKind.Head, ActorSpeechPartKind.Mouth,
            ActorSpeechPartKind.TeethLower, ActorSpeechPartKind.Tongue);
        AssertMoved(rig, Weights(("Aah", 1f)), ActorSpeechPartKind.Head, ActorSpeechPartKind.TeethLower,
            ActorSpeechPartKind.Tongue);
        Assert.Contains(ActorSpeechPartKind.Mouth, rig.GetCarriers(Track("Aah")));
        AssertMoved(rig, Weights(("Eee", 1f)), ActorSpeechPartKind.Head, ActorSpeechPartKind.TeethLower);
        AssertMoved(exact, Weights(("Eee", 1f)));
        AssertMoved(rig, Weights(("LookLeft", 1f)), ActorSpeechPartKind.EyeLeft, ActorSpeechPartKind.EyeRight);
        AssertMoved(rig, Weights(("HeadPitch", 1f), ("HeadRoll", 1f), ("HeadYaw", 1f)));
        Assert.Equal([Track("Eee")], exact.Evaluate(Weights(("Eee", 1f)), TestContext.Current.CancellationToken)
            .UnappliedChannels);
    }

    /// <summary>
    ///     The two hashed pairs drive the rig through the documented clock. At the peak phoneme row and the last speech
    ///     row every part's pose equals an independent recomputation from the TRI deltas, named by the Shared table's
    ///     labels (Eee through Ee) rather than by the rig's resolution, and started from a rest pose whose whole stored
    ///     vertex array is pinned here by the rest-pose scan's hash; zeroing the head transforms, which the receipt shows
    ///     are nonzero on every row, changes nothing; past the neutral tail every part is back at rest. The exact-source
    ///     rig's head differs exactly when the sample's Eee weight is nonzero, and Boone's peak row carries Eee 0.361 in the
    ///     receipt. Consistency only, not evidence: the upper teeth stay at rest through the whole line, which follows from
    ///     their TRI carrying no morph (pinned from the scan in HumanPartsBindTheIndependentlyScannedBlocks).
    /// </summary>
    [Theory]
    [InlineData(@"sound\voice\falloutnv.esm\maleuniquemrnewvegas\radionewvegas_rnvnewsintro_0014dfb7_1",
        "96812756df0ae03c6cbdbbbd094ed97c7792011865b6ca95ee817e79f4ab5586", 57, 83, false)]
    [InlineData(@"sound\voice\falloutnv.esm\maleuniquecraigboone\vdialoguec_craigboonewantm_00096530_1",
        "ef5a3c87fbde19dd8f66f6ba5fac56f2e04ea502ec6843794bd16547a05acff8", 103, 172, true)]
    public void HashedVoicePairsDriveTheRigThroughTheDocumentedClock(string stem, string lipSha256, int peakRow,
        int lastSpeechRow, bool peakCarriesEee)
    {
        var token = TestContext.Current.CancellationToken;
        var archive = RealAssetPaths.SteamGameFile("Fallout New Vegas", @"Data\Fallout - Voices1.bsa",
            @"Sample\Builds\Fallout - New Vegas (2022-5-24, Steam - Final)\Data\Fallout - Voices1.bsa");
        Assert.SkipUnless(archive is not null, RealAssetPaths.SkipMessage("Fallout - Voices1.bsa"));
        byte[] lip;
        using (var extractor = new BsaExtractor(archive))
        {
            var record = extractor.Archive.FindFile(stem + ".lip");
            Assert.NotNull(record);
            lip = extractor.ExtractFile(record);
        }

        Assert.Equal(lipSha256, Convert.ToHexStringLower(SHA256.HashData(lip)));
        var timeline = LipDecoder.Decode(lip, token);
        var schedule = LipSpeechSchedule.Create(timeline, MasterSpeechDelay, token);
        var cursor = new LipSpeechCursor(schedule, Cadence);
        var rig = CreateRig(FaceGenMorphNamePolicy.Fallout3NewVegasEeCompatibility);
        var exact = CreateRig(FaceGenMorphNamePolicy.ExactSource);
        var weights = new float[33];
        foreach (var oracle in _parts)
        {
            Assert.Equal(oracle.PositionsSha256,
                PositionsSha256(rig.Parts.Single(part => part.Kind == oracle.Kind).RestPose.Span));
        }

        foreach (var row in new[] { peakRow, lastSpeechRow })
        {
            cursor.Evaluate(schedule.GetRowEndpointSeconds(row), weights, token);
            var frame = rig.Evaluate(weights, token);
            foreach (var part in rig.Parts)
            {
                AssertNear(Recompute(part, weights), frame.GetPose(part.Kind).Span);
            }

            var withoutTransforms = (float[])weights.Clone();
            withoutTransforms[30] = withoutTransforms[31] = withoutTransforms[32] = 0f;
            Assert.True(weights[30] != 0f || weights[31] != 0f || weights[32] != 0f);
            AssertSamePoses(frame, rig.Evaluate(withoutTransforms, token), rig);
        }

        cursor.Evaluate(schedule.GetRowEndpointSeconds(peakRow), weights, token);
        var head = rig.Evaluate(weights, token).GetPose(ActorSpeechPartKind.Head).ToArray();
        var exactHead = exact.Evaluate(weights, token).GetPose(ActorSpeechPartKind.Head).ToArray();
        Assert.True(MaximumDisplacement(head, rig.Parts[0].RestPose.Span) > 0.01f);
        Assert.Equal(weights[Track("Eee")] != 0f, !head.SequenceEqual(exactHead));
        if (peakCarriesEee)
        {
            Assert.True(weights[Track("Eee")] > 0.3f);
        }

        var end = schedule.QueueDurationSeconds - schedule.AudioDelaySeconds + 0.25;

        // Consistency, not evidence: with no morph in its TRI the upper teeth cannot move (see the summary).
        for (var time = 0d; time <= end; time += 1d / 30)
        {
            cursor.Evaluate(time, weights, token);
            var frame = rig.Evaluate(weights, token);
            Assert.True(frame.GetPose(ActorSpeechPartKind.TeethUpper).Span
                .SequenceEqual(Rest(rig, ActorSpeechPartKind.TeethUpper)));
        }

        cursor.Evaluate(end, weights, token);
        var settled = rig.Evaluate(weights, token);
        Assert.All(weights, static weight => Assert.Equal(0f, weight));
        foreach (var part in rig.Parts)
        {
            Assert.True(settled.GetPose(part.Kind).Span.SequenceEqual(part.RestPose.Span));
        }
    }

    /// <summary>Loads the seven parts from the installed meshes archive and binds them under a policy.</summary>
    private static ActorSpeechRig CreateRig(FaceGenMorphNamePolicy policy)
    {
        var archive = RealAssetPaths.SteamGameFile("Fallout New Vegas", @"Data\Fallout - Meshes.bsa",
            @"Sample\Builds\Fallout - New Vegas (2022-5-24, Steam - Final)\Data\Fallout - Meshes.bsa");
        Assert.SkipUnless(archive is not null, RealAssetPaths.SkipMessage("Fallout - Meshes.bsa"));
        using var extractor = new BsaExtractor(archive);
        var sources = new List<ActorSpeechPartSource>();
        foreach (var oracle in _parts)
        {
            var nifPath = $@"meshes\characters\head\{oracle.Stem}.nif";
            var triPath = $@"meshes\characters\head\{oracle.Stem}.tri";
            var nif = extractor.Archive.FindFile(nifPath);
            var tri = extractor.Archive.FindFile(triPath);
            Assert.NotNull(nif);
            Assert.NotNull(tri);
            sources.Add(new ActorSpeechPartSource(oracle.Kind, extractor.ExtractFile(nif), nifPath,
                extractor.ExtractFile(tri), triPath));
        }

        return ActorSpeechRig.Create(sources, policy, TestContext.Current.CancellationToken);
    }

    /// <summary>
    ///     Recomputes a part's pose from its own TRI: the rest pose (whose stored-array hash the caller pins first) plus,
    ///     for each nonzero facial weight in track order, the morph whose label equals the track name (ASCII
    ///     case-insensitively), or "Ee" for the Eee track, as the Shared table spells the repair. Differential deltas are
    ///     the packed shorts times the scale; statistical deltas are the V+K target minus the base coordinate.
    /// </summary>
    private static Vector3[] Recompute(ActorSpeechPart part, ReadOnlySpan<float> weights)
    {
        var document = part.Document!;
        var pose = part.RestPose.ToArray();
        Vector3[] domain = [.. document.Vertices.Span, .. document.StatisticalVertices.Span];
        for (var channel = 0; channel < 30; channel++)
        {
            if (weights[channel] == 0f)
            {
                continue;
            }

            var name = LipTimeline.Tracks[channel].Name;
            var label = name == "Eee" ? "Ee" : name;
            var differential = document.DifferentialMorphs
                .Where(morph => string.Equals(morph.Label.Text, label, StringComparison.OrdinalIgnoreCase)).ToArray();
            var statistical = document.StatisticalMorphs
                .Where(morph => string.Equals(morph.Label.Text, label, StringComparison.OrdinalIgnoreCase)).ToArray();
            Assert.True(differential.Length + statistical.Length <= 1, $"{part.Kind} spells {label} more than once.");
            if (differential.Length == 1)
            {
                var packed = differential[0].PackedDeltas.Span;
                for (var vertex = 0; vertex < pose.Length; vertex++)
                {
                    var delta = new Vector3(packed[vertex * 3], packed[vertex * 3 + 1], packed[vertex * 3 + 2]) *
                                differential[0].Scale;
                    pose[vertex] += weights[channel] * delta;
                }
            }
            else if (statistical.Length == 1)
            {
                var indices = statistical[0].VertexIndices.Span;
                for (var affected = 0; affected < indices.Length; affected++)
                {
                    var vertex = indices[affected];
                    pose[vertex] += weights[channel] * (domain[statistical[0].FirstTargetVertex + affected] - domain[vertex]);
                }
            }
        }

        return pose;
    }

    /// <summary>Evaluates a sample and requires exactly the named parts to leave their rest poses.</summary>
    private static void AssertMoved(ActorSpeechRig rig, float[] weights, params ActorSpeechPartKind[] moved)
    {
        var frame = rig.Evaluate(weights, TestContext.Current.CancellationToken);
        foreach (var part in rig.Parts)
        {
            var identical = frame.GetPose(part.Kind).Span.SequenceEqual(part.RestPose.Span);
            Assert.True(moved.Contains(part.Kind) != identical, $"{part.Kind} moved: {!identical}");
        }
    }

    /// <summary>Requires two frames to hold bit-identical poses for every bound part.</summary>
    private static void AssertSamePoses(ActorSpeechFrame expected, ActorSpeechFrame actual, ActorSpeechRig rig)
    {
        foreach (var part in rig.Parts)
        {
            Assert.True(expected.GetPose(part.Kind).Span.SequenceEqual(actual.GetPose(part.Kind).Span),
                $"{part.Kind} changed when the head transforms were zeroed.");
        }
    }

    /// <summary>Allows only single-precision rounding between two pose computations of the same sum.</summary>
    private static void AssertNear(Vector3[] expected, ReadOnlySpan<Vector3> actual)
    {
        Assert.Equal(expected.Length, actual.Length);
        for (var vertex = 0; vertex < expected.Length; vertex++)
        {
            Assert.InRange(Vector3.Distance(expected[vertex], actual[vertex]), 0f, 1e-5f);
        }
    }

    /// <summary>The largest per-vertex distance between two poses.</summary>
    private static float MaximumDisplacement(Vector3[] pose, ReadOnlySpan<Vector3> rest)
    {
        var largest = 0f;
        for (var vertex = 0; vertex < pose.Length; vertex++)
        {
            largest = MathF.Max(largest, Vector3.Distance(pose[vertex], rest[vertex]));
        }

        return largest;
    }

    /// <summary>A bound part's rest pose.</summary>
    private static ReadOnlySpan<Vector3> Rest(ActorSpeechRig rig, ActorSpeechPartKind kind) =>
        rig.Parts.Single(part => part.Kind == kind).RestPose.Span;

    /// <summary>The LIP track index of a name.</summary>
    private static int Track(string name) => LipTimeline.Tracks.Single(track => track.Name == name).Index;

    /// <summary>A 33-weight sample with the named tracks set.</summary>
    private static float[] Weights(params (string Track, float Weight)[] weights) => SpeechRigFixture.Sample(weights);

    /// <summary>
    ///     Lowercase SHA-256 of a pose written as V x (x, y, z) little-endian float32, the layout of a NIF geometry-data
    ///     block's vertex array, so it compares directly with the scan's hash of the stored bytes.
    /// </summary>
    private static string PositionsSha256(ReadOnlySpan<Vector3> pose)
    {
        var bytes = new byte[pose.Length * 12];
        for (var vertex = 0; vertex < pose.Length; vertex++)
        {
            BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(vertex * 12), pose[vertex].X);
            BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(vertex * 12 + 4), pose[vertex].Y);
            BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(vertex * 12 + 8), pose[vertex].Z);
        }

        return Convert.ToHexStringLower(SHA256.HashData(bytes));
    }

    /// <summary>The per-axis minimum and maximum of a pose.</summary>
    private static (Vector3 Minimum, Vector3 Maximum) Bounds(ReadOnlySpan<Vector3> pose)
    {
        var minimum = new Vector3(float.PositiveInfinity);
        var maximum = new Vector3(float.NegativeInfinity);
        foreach (var vertex in pose)
        {
            minimum = Vector3.Min(minimum, vertex);
            maximum = Vector3.Max(maximum, vertex);
        }

        return (minimum, maximum);
    }
}
