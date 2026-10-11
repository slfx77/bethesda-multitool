using System.Security.Cryptography;
using BethesdaMultitool.Core.Assets;
using BethesdaMultitool.Core.Formats.Esm.Plugin.AssetPacking;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Thumbnails;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Npc.Thumbnails;

/// <summary>
///     Pins how a composition's captured lookups become a stated dependency set (plan slice A4): reads by the hash their
///     source plan computed, misses and probes by their outcome, bounded reads by their hash and limit, in one canonical
///     order whatever order they were captured in. Every lookup that cannot be stated refuses the whole set. Receipts are
///     built by hand in the shapes AssetSelectionSession records.
/// </summary>
public sealed class ActorTileDependencySetTests
{
    private static readonly string HashA = Sha256(1);
    private static readonly string HashB = Sha256(2);
    private static readonly string HashC = Sha256(3);

    /// <summary>Each kind of lookup is stated with its outcome and hash, in canonical order.</summary>
    [Fact]
    public void EveryLookupIsStatedInCanonicalOrder()
    {
        var set = Create(
            [Read(@"meshes\head.nif", HashA), Miss(@"meshes\head.egt")],
            [Read(@"textures\face.dds", HashB)],
            [
                Bounded(@"meshes\head.tri", 4096, HashC), Probe(@"meshes\creature\mtidle.kf", true),
                Probe(@"meshes\creature\locomotion\mtidle.kf", false)
            ],
            out var refusal);

        Assert.Equal(ActorTileRefusal.None, refusal);
        Assert.NotNull(set);
        ActorTileDependency[] expected =
        [
            new(ActorTileDependencyKind.MeshRead, @"meshes\head.egt", 0, ActorTileDependencyOutcome.Missing, null),
            new(ActorTileDependencyKind.MeshRead, @"meshes\head.nif", 0, ActorTileDependencyOutcome.Read, HashA),
            new(ActorTileDependencyKind.TextureRead, @"textures\face.dds", 0, ActorTileDependencyOutcome.Read, HashB),
            new(ActorTileDependencyKind.MeshPathProbe, @"meshes\creature\locomotion\mtidle.kf", 0,
                ActorTileDependencyOutcome.Missing, null),
            new(ActorTileDependencyKind.MeshPathProbe, @"meshes\creature\mtidle.kf", 0,
                ActorTileDependencyOutcome.Present, null),
            new(ActorTileDependencyKind.MeshBoundedRead, @"meshes\head.tri", 4096, ActorTileDependencyOutcome.Read,
                HashC)
        ];
        Assert.Equal(expected, set.Items);
    }

    /// <summary>The same lookups captured in another order, or captured twice, state the same set.</summary>
    [Fact]
    public void CaptureOrderAndRepetitionDoNotChangeTheSet()
    {
        var first = Create([Read(@"meshes\a.nif", HashA), Read(@"meshes\b.nif", HashB)],
            [Read(@"textures\c.dds", HashC)], [Probe(@"meshes\d.kf", false)], out _);
        var second = Create(
            [Read(@"meshes\b.nif", HashB), Read(@"meshes\a.nif", HashA), Read(@"meshes\b.nif", HashB)],
            [Read(@"textures\c.dds", HashC), Read(@"textures\c.dds", HashC)],
            [Probe(@"meshes\d.kf", false), Probe(@"meshes\d.kf", false)], out _);

        Assert.NotNull(first);
        Assert.NotNull(second);
        Assert.Equal(first.Items, second.Items);
        Assert.Equal(4, second.Items.Count);
    }

    /// <summary>A read that is not a clean single read, or a miss with an attempt, refuses the set.</summary>
    [Theory]
    [InlineData("unavailable")]
    [InlineData("ambiguous")]
    [InlineData("fallback")]
    [InlineData("undecodable-fallback")]
    [InlineData("no-hash")]
    [InlineData("unsearchable-miss")]
    public void AReceiptThatCannotBeStatedRefusesTheSet(string shape)
    {
        var receipt = Unstatable(shape);

        var meshes = Create([Read(@"meshes\head.nif", HashA), receipt], [], [], out var meshRefusal);
        var textures = Create([Read(@"meshes\head.nif", HashA)], [receipt], [], out var textureRefusal);

        Assert.Null(meshes);
        Assert.Null(textures);
        Assert.Equal(ActorTileRefusal.IncompleteDependencies, meshRefusal);
        Assert.Equal(ActorTileRefusal.IncompleteDependencies, textureRefusal);
    }

    /// <summary>A failed bounded read refuses the set: its outcome may not repeat.</summary>
    [Fact]
    public void AFailedBoundedReadRefusesTheSet()
    {
        var failed = new MeshArchiveObservation(MeshArchiveObservationKind.BoundedRead, @"meshes\head.tri", 4096,
            MeshArchiveObservationOutcome.Failed, Failure: nameof(IOException));

        Assert.Null(Create([Read(@"meshes\head.nif", HashA)], [], [failed], out var refusal));
        Assert.Equal(ActorTileRefusal.IncompleteDependencies, refusal);
    }

    /// <summary>One lookup with two results means the file changed under the composition: refused, case aside.</summary>
    [Fact]
    public void OneLookupWithTwoResultsRefusesTheSet()
    {
        Assert.Null(Create([Read(@"meshes\head.nif", HashA), Read(@"MESHES\Head.nif", HashB)], [], [], out var hashes));
        Assert.Null(Create([Read(@"meshes\head.nif", HashA), Miss(@"meshes\head.nif")], [], [], out var outcomes));
        Assert.Null(Create([Read(@"meshes\a.nif", HashA)], [],
            [Probe(@"meshes\idle.kf", true), Probe(@"meshes\idle.kf", false)], out var probes));

        Assert.Equal(ActorTileRefusal.IncompleteDependencies, hashes);
        Assert.Equal(ActorTileRefusal.IncompleteDependencies, outcomes);
        Assert.Equal(ActorTileRefusal.IncompleteDependencies, probes);
    }

    /// <summary>A composition that looked nothing up cannot be stated.</summary>
    [Fact]
    public void NothingLookedUpIsRefused()
    {
        Assert.Null(Create([], [], [], out var refusal));
        Assert.Equal(ActorTileRefusal.IncompleteDependencies, refusal);
    }

    /// <summary>A stored list is accepted only as the canonical set it was written from.</summary>
    [Fact]
    public void OnlyACanonicalListIsAcceptedBack()
    {
        var set = Create([Read(@"meshes\a.nif", HashA), Read(@"meshes\b.nif", HashB)], [], [], out _);
        Assert.NotNull(set);
        var items = set.Items.ToArray();

        Assert.NotNull(ActorTileDependencySet.FromCanonical(items));
        Assert.Null(ActorTileDependencySet.FromCanonical([items[1], items[0]]));
        Assert.Null(ActorTileDependencySet.FromCanonical([items[0], items[0], items[1]]));
        Assert.Null(ActorTileDependencySet.FromCanonical([]));
        Assert.Null(ActorTileDependencySet.FromCanonical([items[0] with { PayloadSha256 = "not a hash" }]));
        Assert.Null(ActorTileDependencySet.FromCanonical([items[0] with { PayloadSha256 = null }]));
        Assert.Null(ActorTileDependencySet.FromCanonical(
            [items[0] with { Outcome = ActorTileDependencyOutcome.Present, PayloadSha256 = null }]));
        Assert.Null(ActorTileDependencySet.FromCanonical(
            [items[0] with { Outcome = ActorTileDependencyOutcome.Unavailable, PayloadSha256 = null }]));
        Assert.Null(ActorTileDependencySet.FromCanonical([items[0] with { MaximumBytes = 7 }]));
    }

    /// <summary>A stated dependency matches only the same lookup with the same result; Unavailable never matches.</summary>
    [Fact]
    public void ADependencyMatchesOnlyTheSameLookupAndResult()
    {
        var stated = new ActorTileDependency(ActorTileDependencyKind.MeshRead, @"meshes\head.nif", 0,
            ActorTileDependencyOutcome.Read, HashA);

        Assert.True(stated.Matches(stated with { RequestedPath = @"MESHES\HEAD.NIF" }));
        Assert.False(stated.Matches(stated with { PayloadSha256 = HashB }));
        Assert.False(stated.Matches(stated with { Outcome = ActorTileDependencyOutcome.Missing, PayloadSha256 = null }));
        Assert.False(stated.Matches(stated with { Kind = ActorTileDependencyKind.TextureRead }));
        Assert.False(stated.Matches(stated with { RequestedPath = @"meshes\other.nif" }));
        Assert.False(stated.Matches(stated with { Outcome = ActorTileDependencyOutcome.Unavailable }));
    }

    private static ActorTileDependencySet? Create(AssetSelectionReceipt[] meshes, AssetSelectionReceipt[] textures,
        MeshArchiveObservation[] observations, out ActorTileRefusal refusal)
    {
        return ActorTileDependencySet.TryCreate(meshes, textures, observations, out refusal);
    }

    private static AssetCandidate Candidate(string path, int mount = 0)
    {
        return new AssetCandidate(mount, @"C:\Data\Fixture - Meshes.bsa", path, 0, 128, 64, "fixture", 4096, 5);
    }

    private static AssetSelectionReceipt Read(string path, string sha256)
    {
        var candidate = Candidate(path);
        return new AssetSelectionReceipt("policy", "plan", path, AssetSelectionStatus.Selected, [candidate],
            candidate, [new AssetReadAttempt(candidate, 0, "read")], sha256, 1);
    }

    private static AssetSelectionReceipt Miss(string path)
    {
        return new AssetSelectionReceipt("policy", "plan", path, AssetSelectionStatus.Missing, [], null, [], null, 2);
    }

    private static MeshArchiveObservation Probe(string path, bool present)
    {
        return new MeshArchiveObservation(MeshArchiveObservationKind.PathProbe, path, 0,
            present ? MeshArchiveObservationOutcome.Present : MeshArchiveObservationOutcome.Missing);
    }

    private static MeshArchiveObservation Bounded(string path, int maximumBytes, string sha256)
    {
        return new MeshArchiveObservation(MeshArchiveObservationKind.BoundedRead, path, maximumBytes,
            MeshArchiveObservationOutcome.Read, sha256);
    }

    /// <summary>The receipt shapes AssetSelectionSession records that a dependency set must refuse.</summary>
    private static AssetSelectionReceipt Unstatable(string shape)
    {
        const string path = @"meshes\other.nif";
        var upper = Candidate(path);
        var lower = Candidate(path, 1);
        return shape switch
        {
            "unavailable" => new AssetSelectionReceipt("policy", "plan", path, AssetSelectionStatus.Unavailable,
                [upper], null, [new AssetReadAttempt(upper, 0, "read-failed:IOException")]),
            "ambiguous" => new AssetSelectionReceipt("policy", "plan", path, AssetSelectionStatus.Ambiguous,
                [upper, upper with { Occurrence = 1 }], null, [new AssetReadAttempt(null, 0, "ambiguous-physical-entries")]),
            "fallback" => new AssetSelectionReceipt("policy", "plan", path, AssetSelectionStatus.Selected,
                [upper, lower], lower,
                [new AssetReadAttempt(upper, 0, "read-failed:IOException"), new AssetReadAttempt(lower, 1, "read")],
                HashC, 3),
            "undecodable-fallback" => new AssetSelectionReceipt("policy", "plan", path, AssetSelectionStatus.Selected,
                [upper, lower], lower,
                [new AssetReadAttempt(upper, 0, "decode-unavailable"), new AssetReadAttempt(lower, 1, "read")],
                HashC, 3),
            "no-hash" => new AssetSelectionReceipt("policy", "plan", path, AssetSelectionStatus.Selected, [upper],
                upper, [new AssetReadAttempt(upper, 0, "read")]),
            "unsearchable-miss" => new AssetSelectionReceipt("policy", "plan", path, AssetSelectionStatus.Missing, [],
                null, [new AssetReadAttempt(null, 0, "source-unavailable:IOException")]),
            _ => throw new ArgumentOutOfRangeException(nameof(shape), shape, "Unknown receipt shape.")
        };
    }

    private static string Sha256(byte value)
    {
        return Convert.ToHexStringLower(SHA256.HashData([value]));
    }
}
