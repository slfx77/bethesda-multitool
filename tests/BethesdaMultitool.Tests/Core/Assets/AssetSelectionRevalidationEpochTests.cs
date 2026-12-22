using BethesdaMultitool.Core.Assets;
using BethesdaMultitool.Core.Formats.Bsa;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Assets;

/// <summary>
///     Pins the revalidation epoch behind <see cref="AssetProbeFreshness.Recent" /> probes on a manual clock. Inside one
///     epoch a repeated probe is answered without a stat and each mount is checked once; a finished read drops the probe
///     of its own path; a failed check of a mount the epoch trusted ends the epoch; a change on disk is seen once the
///     epoch is over. Current probes, reads and keys built from them still see every change at once. A later epoch keeps
///     the probe of a path whose mounts still answer the same, and takes it afresh after any change.
/// </summary>
public sealed class AssetSelectionRevalidationEpochTests
{
    private const string AssetPath = "meshes\\clutter\\bottle.nif";
    private const string OtherPath = "meshes\\clutter\\cup.nif";
    private static readonly string[] BothPaths = [AssetPath, OtherPath];
    private static readonly string[] AssetOnly = [AssetPath];
    private static readonly byte[] PackedPayload = [1, 2, 3];
    private static readonly byte[] LooseOverride = [3, 4, 5, 6];
    private static readonly byte[] PrimaryPayload = [1];
    private static readonly byte[] FallbackPayload = [9];

    [Fact]
    public void MeshKeyReusesEqualObservationsAcrossEpochsAndDetectsANewWinner()
    {
        var token = TestContext.Current.CancellationToken;
        using var files = new Files();
        var archive = files.Archive("packed", AssetOnly, PackedPayload, token);
        var clock = new ManualClock();
        using var session = new AssetSelectionSession(LooseThenArchive(files.Root, archive), clock, token);
        var keys = new MeshAdmissionKeys();

        var before = keys.Get(session, AssetPath, AssetPath);
        Assert.Equal(CurrentKey(session, AssetPath), before);
        clock.Advance(AssetSelectionSession.RevalidationEpochLength);
        Assert.Same(before, keys.Get(session, AssetPath, AssetPath));
        files.Loose(AssetPath, LooseOverride);
        clock.Advance(AssetSelectionSession.RevalidationEpochLength);
        var changed = keys.Get(session, before, AssetPath);
        Assert.NotEqual(before, changed);
        Assert.Equal(CurrentKey(session, AssetPath), changed);
    }

    /// <summary>
    ///     The keys of several models in view are each reused: one model's key does not push out another's until a
    ///     generation has filled twice over. One slot per hash recomputed both keys of a shared slot on every lookup.
    /// </summary>
    [Fact]
    public void MeshKeysOfSeveralModelsAreEachReused()
    {
        var token = TestContext.Current.CancellationToken;
        using var files = new Files();
        var archive = files.Archive("packed", BothPaths, PackedPayload, token);
        using var session = new AssetSelectionSession(AssetSourcePlan.FromPaths([archive]), new ManualClock(), token);
        var keys = new MeshAdmissionKeys(generationCapacity: 1);

        var first = keys.Get(session, AssetPath, AssetPath);
        var other = keys.Get(session, OtherPath, OtherPath);
        Assert.NotEqual(first, other);
        for (var lookup = 0; lookup < 3; lookup++)
        {
            Assert.Same(first, keys.Get(session, AssetPath, AssetPath));
            Assert.Same(other, keys.Get(session, OtherPath, OtherPath));
        }
    }

    /// <summary>Repeated appearance variants reuse an unchanged observation's digest without delaying revalidation.</summary>
    [Fact]
    public void RecentStatDigestIsReusedOnlyWhileItsProbeIsCurrent()
    {
        var token = TestContext.Current.CancellationToken;
        using var files = new Files();
        var archive = files.Archive("packed", AssetOnly, PackedPayload, token);
        var clock = new ManualClock();
        using var session = new AssetSelectionSession(LooseThenArchive(files.Root, archive), clock, token);

        var before = session.StatIdentity(AssetPath, AssetProbeFreshness.Recent);
        Assert.Equal(session.StatIdentity(AssetPath), before);
        for (var variant = 0; variant < 128; variant++)
            Assert.Same(before, session.StatIdentity(AssetPath, AssetProbeFreshness.Recent));

        // The next epoch confirms the unchanged observation and keeps its probe, and with it the digest.
        clock.Advance(AssetSelectionSession.RevalidationEpochLength);
        var refreshed = session.StatIdentity(AssetPath, AssetProbeFreshness.Recent);
        Assert.Same(before, refreshed);

        files.Loose(AssetPath, LooseOverride);
        Assert.Same(refreshed, session.StatIdentity(AssetPath, AssetProbeFreshness.Recent));
        var current = session.StatIdentity(AssetPath);
        Assert.NotEqual(refreshed, current);

        _ = session.Read(AssetPath, cancellationToken: token);
        var afterRead = session.StatIdentity(AssetPath, AssetProbeFreshness.Recent);
        Assert.Equal(current, afterRead);
        Assert.Same(afterRead, session.StatIdentity(AssetPath, AssetProbeFreshness.Recent));
    }

    /// <summary>
    ///     The same receipt object comes back while a new loose override sits on disk, so no mount was statted for it;
    ///     a Current probe sees the override at once, and the recent probe sees it once the epoch is over.
    /// </summary>
    [Fact]
    public void RecentProbeIsReusedInsideTheEpochAndRetakenAfterIt()
    {
        var token = TestContext.Current.CancellationToken;
        using var files = new Files();
        var archive = files.Archive("packed", BothPaths, PackedPayload, token);
        var clock = new ManualClock();
        using var session = new AssetSelectionSession(LooseThenArchive(files.Root, archive), clock, token);

        var first = session.Probe(AssetPath, AssetProbeFreshness.Recent, token);
        Assert.Equal(archive, first.Selected?.SourcePath);
        var unchanged = session.StatIdentity(AssetPath, AssetProbeFreshness.Recent);
        Assert.Equal(session.StatIdentity(AssetPath), unchanged);
        var loose = files.Loose(AssetPath, LooseOverride);

        Assert.Same(first, session.Probe(AssetPath, AssetProbeFreshness.Recent, token));
        Assert.Equal(unchanged, session.StatIdentity(AssetPath, AssetProbeFreshness.Recent));
        Assert.Equal(loose, session.Probe(AssetPath, token).Selected?.SourcePath);
        Assert.NotEqual(unchanged, session.StatIdentity(AssetPath));

        clock.Advance(AssetSelectionSession.RevalidationEpochLength);
        var retaken = session.Probe(AssetPath, AssetProbeFreshness.Recent, token);
        Assert.NotSame(first, retaken);
        Assert.Equal(loose, retaken.Selected?.SourcePath);
        Assert.Equal(session.StatIdentity(AssetPath), session.StatIdentity(AssetPath, AssetProbeFreshness.Recent));
    }

    /// <summary>
    ///     A path first probed later in the epoch reuses the epoch's archive check, so a changed archive stays unseen by
    ///     recent probes until the epoch ends, and is seen by the first recent probe after it.
    /// </summary>
    [Fact]
    public void RecentProbesCheckEachArchiveOncePerEpoch()
    {
        var token = TestContext.Current.CancellationToken;
        using var files = new Files();
        var archive = files.Archive("packed", BothPaths, PackedPayload, token);
        var clock = new ManualClock();
        using var session = new AssetSelectionSession(AssetSourcePlan.FromPaths([archive]), clock, token);

        Assert.Empty(session.Probe(AssetPath, AssetProbeFreshness.Recent, token).Attempts);
        File.SetLastWriteTimeUtc(archive, File.GetLastWriteTimeUtc(archive).AddHours(1));

        var other = session.Probe(OtherPath, AssetProbeFreshness.Recent, token);
        Assert.Equal(AssetSelectionStatus.Selected, other.Status);
        Assert.Empty(other.Attempts);

        clock.Advance(AssetSelectionSession.RevalidationEpochLength);
        var rechecked = session.Probe(OtherPath, AssetProbeFreshness.Recent, token);
        Assert.Equal(AssetSelectionStatus.Unavailable, rechecked.Status);
        Assert.StartsWith("source-unavailable:", Assert.Single(rechecked.Attempts).Status, StringComparison.Ordinal);
    }

    /// <summary>
    ///     A Current probe that finds a trusted archive changed reports it at once and ends the epoch, so the next recent
    ///     probe agrees with it without the clock moving.
    /// </summary>
    [Fact]
    public void FailedCheckOfAnArchiveTheEpochTrustedEndsTheEpoch()
    {
        var token = TestContext.Current.CancellationToken;
        using var files = new Files();
        var archive = files.Archive("packed", BothPaths, PackedPayload, token);
        using var session = new AssetSelectionSession(AssetSourcePlan.FromPaths([archive]), new ManualClock(), token);
        Assert.Empty(session.Probe(AssetPath, AssetProbeFreshness.Recent, token).Attempts);
        var trusted = session.Probe(OtherPath, AssetProbeFreshness.Recent, token);
        File.SetLastWriteTimeUtc(archive, File.GetLastWriteTimeUtc(archive).AddHours(1));

        var current = session.Probe(OtherPath, token);
        Assert.StartsWith("source-unavailable:", Assert.Single(current.Attempts).Status, StringComparison.Ordinal);

        var recent = session.Probe(OtherPath, AssetProbeFreshness.Recent, token);
        Assert.NotSame(trusted, recent);
        Assert.Equal(AssetSelectionStatus.Unavailable, recent.Status);
        Assert.Equal(current.Attempts.ToArray(), recent.Attempts.ToArray());
        Assert.Equal(session.StatIdentity(OtherPath), session.StatIdentity(OtherPath, AssetProbeFreshness.Recent));
    }

    /// <summary>
    ///     A path first probed later in the epoch reuses the epoch's loose-directory check; a Current probe sees the
    ///     directory gone at once, and because the epoch trusted it, the next recent probe checks it again.
    /// </summary>
    [Fact]
    public void RecentProbesCheckEachLooseDirectoryOncePerEpoch()
    {
        var token = TestContext.Current.CancellationToken;
        using var files = new Files();
        var archive = files.Archive("packed", BothPaths, PackedPayload, token);
        var looseRoot = Directory.CreateDirectory(Path.Combine(files.Root, "loose")).FullName;
        using var session = new AssetSelectionSession(LooseThenArchive(looseRoot, archive), new ManualClock(), token);
        Assert.Empty(session.Probe(AssetPath, AssetProbeFreshness.Recent, token).Attempts);
        Directory.Delete(looseRoot);

        var reused = session.Probe(OtherPath, AssetProbeFreshness.Recent, token);
        Assert.Equal(archive, reused.Selected?.SourcePath);
        Assert.Empty(reused.Attempts);

        var current = session.Probe(OtherPath, token);
        Assert.Equal("source-unavailable:IOException", Assert.Single(current.Attempts).Status);
        var rechecked = session.Probe(OtherPath, AssetProbeFreshness.Recent, token);
        Assert.NotSame(reused, rechecked);
        Assert.Equal(current.Attempts.ToArray(), rechecked.Attempts.ToArray());
        Assert.Equal(archive, rechecked.Selected?.SourcePath);
    }

    /// <summary>
    ///     Each folder under a loose directory is checked once per epoch: a path first probed later in the epoch, under a
    ///     folder the epoch saw missing, is reported missing from the loose mount without a stat of its own, even though
    ///     the file now exists. A Current probe sees the file at once, and the first recent probe after the epoch does.
    /// </summary>
    [Fact]
    public void RecentProbesCheckEachLooseFolderOncePerEpoch()
    {
        var token = TestContext.Current.CancellationToken;
        using var files = new Files();
        var archive = files.Archive("packed", BothPaths, PackedPayload, token);
        var clock = new ManualClock();
        using var session = new AssetSelectionSession(LooseThenArchive(files.Root, archive), clock, token);
        Assert.Equal(archive, session.Probe(AssetPath, AssetProbeFreshness.Recent, token).Selected?.SourcePath);
        var loose = files.Loose(OtherPath, LooseOverride);

        var unseen = session.Probe(OtherPath, AssetProbeFreshness.Recent, token);
        Assert.Equal(archive, unseen.Selected?.SourcePath);
        Assert.Single(unseen.Candidates);
        Assert.Equal(loose, session.Probe(OtherPath, token).Selected?.SourcePath);

        clock.Advance(AssetSelectionSession.RevalidationEpochLength);
        var seen = session.Probe(OtherPath, AssetProbeFreshness.Recent, token);
        Assert.Equal(loose, seen.Selected?.SourcePath);
        Assert.Equal(session.Probe(OtherPath, token).Candidates.ToArray(), seen.Candidates.ToArray());
        Assert.Equal(session.StatIdentity(OtherPath), session.StatIdentity(OtherPath, AssetProbeFreshness.Recent));
    }

    /// <summary>
    ///     A read that finds a loose file under a folder the epoch saw missing records the folder, so a recent probe of
    ///     the same path in that epoch agrees with the read instead of with the earlier folder check.
    /// </summary>
    [Fact]
    public void FinishedReadOfALooseFileOutranksTheEpochsMissingFolder()
    {
        var token = TestContext.Current.CancellationToken;
        using var files = new Files();
        var archive = files.Archive("packed", BothPaths, PackedPayload, token);
        using var session = new AssetSelectionSession(LooseThenArchive(files.Root, archive), new ManualClock(), token);
        Assert.Equal(archive, session.Probe(AssetPath, AssetProbeFreshness.Recent, token).Selected?.SourcePath);
        var loose = files.Loose(AssetPath, LooseOverride);

        var read = session.Read(AssetPath, cancellationToken: token);
        Assert.Equal(loose, read.Receipt.Selected?.SourcePath);

        var after = session.Probe(AssetPath, AssetProbeFreshness.Recent, token);
        Assert.Equal(read.Receipt.Selected, after.Selected);
        Assert.Equal(read.Receipt.Candidates.ToArray(), after.Candidates.ToArray());
    }

    /// <summary>
    ///     A read stats every mount itself, so it drops the recent probe of its own path and the next recent probe agrees
    ///     with it inside the same epoch. Other paths keep their probes until the epoch ends.
    /// </summary>
    [Fact]
    public void FinishedReadDropsOnlyItsOwnPathsRecentProbe()
    {
        var token = TestContext.Current.CancellationToken;
        using var files = new Files();
        var archive = files.Archive("packed", BothPaths, PackedPayload, token);
        using var session = new AssetSelectionSession(LooseThenArchive(files.Root, archive), new ManualClock(), token);
        var before = session.Probe(AssetPath, AssetProbeFreshness.Recent, token);
        var otherBefore = session.Probe(OtherPath, AssetProbeFreshness.Recent, token);
        files.Loose(AssetPath, LooseOverride);
        files.Loose(OtherPath, LooseOverride);
        Assert.Same(before, session.Probe(AssetPath, AssetProbeFreshness.Recent, token));

        var read = session.Read(AssetPath, cancellationToken: token);
        Assert.Equal(LooseOverride, read.Value);

        var after = session.Probe(AssetPath, AssetProbeFreshness.Recent, token);
        Assert.NotSame(before, after);
        Assert.Equal(read.Receipt.Selected, after.Selected);
        Assert.Same(otherBefore, session.Probe(OtherPath, AssetProbeFreshness.Recent, token));
    }

    /// <summary>
    ///     Recent qualification still retries a transient failure: the failed read's receipt sequence changes the key at
    ///     once, a clean read restores it, and at every step it equals the Current key. All inside one epoch.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TransientFailureStillRetriesThroughRecentQualification(bool withFallback)
    {
        var token = TestContext.Current.CancellationToken;
        using var files = new Files();
        var paths = new List<string> { files.Archive("primary", AssetOnly, PrimaryPayload, token) };
        if (withFallback)
        {
            paths.Add(files.Archive("fallback", AssetOnly, FallbackPayload, token));
        }

        using var session = new AssetSelectionSession(AssetSourcePlan.FromPaths(paths), new ManualClock(), token);
        var meshKeys = new MeshAdmissionKeys();
        var originalKey = RecentKey(session, AssetPath);
        Assert.Equal(CurrentKey(session, AssetPath), originalKey);
        Assert.Equal(originalKey, meshKeys.Get(session, AssetPath, AssetPath));

        var failed = session.Read<byte[]>(AssetPath, bytes => bytes[0] == 1 ? null : bytes, cancellationToken: token);
        var retryKey = RecentKey(session, AssetPath);
        Assert.Equal(retryKey, meshKeys.Get(session, AssetPath, AssetPath));

        Assert.Equal(withFallback ? AssetSelectionStatus.Selected : AssetSelectionStatus.Unavailable, failed.Receipt.Status);
        Assert.NotEqual(originalKey, retryKey);
        Assert.Equal(CurrentKey(session, AssetPath), retryKey);
        Assert.Equal(PrimaryPayload, session.Read(AssetPath, cancellationToken: token).Value);
        Assert.Equal(originalKey, meshKeys.Get(session, retryKey, AssetPath));
        Assert.Equal(originalKey,
            AssetCacheIdentity.Qualify(session, retryKey, AssetPath, freshness: AssetProbeFreshness.Recent));
        Assert.Equal(originalKey, CurrentKey(session, AssetPath));
    }

    /// <summary>While nothing changes on disk, Recent and Current qualification build the same key, before and after reads.</summary>
    [Theory]
    [InlineData("meshes\\clutter\\bottle.nif")]
    [InlineData("textures\\clutter\\cup.dds")]
    [InlineData("textures\\clutter\\cup_n.dds")]
    [InlineData("textures\\clutter\\cup.tga")]
    public void RecentAndCurrentQualificationAgreeWhileNothingChanges(string path)
    {
        var token = TestContext.Current.CancellationToken;
        using var files = new Files();
        var archive = files.Archive("packed", [path, "textures\\clutter\\cup_s.ddx"], PackedPayload, token);
        files.Loose("textures\\clutter\\cup.ddx", LooseOverride);
        using var session = new AssetSelectionSession(LooseThenArchive(files.Root, archive), new ManualClock(), token);

        for (var pass = 0; pass < 2; pass++)
        {
            Assert.Equal(CurrentKey(session, path), RecentKey(session, path));
            Assert.Equal(CurrentKey(session, path), RecentKey(session, path));
            Assert.Equal(PackedPayload, session.Read(path, cancellationToken: token).Value);
        }

        Assert.Equal(CurrentKey(session, path), RecentKey(session, path));
    }

    /// <summary>Another spelling of a remembered path is probed afresh, so its receipt keeps reporting its own spelling.</summary>
    [Fact]
    public void RecentProbeOfAnotherSpellingIsTakenAfresh()
    {
        var token = TestContext.Current.CancellationToken;
        using var files = new Files();
        var archive = files.Archive("packed", BothPaths, PackedPayload, token);
        using var session = new AssetSelectionSession(AssetSourcePlan.FromPaths([archive]), new ManualClock(), token);
        var upperPath = AssetPath.ToUpperInvariant();

        var lower = session.Probe(AssetPath, AssetProbeFreshness.Recent, token);
        var upper = session.Probe(upperPath, AssetProbeFreshness.Recent, token);

        Assert.NotSame(lower, upper);
        Assert.Equal(upperPath, upper.RequestedPath);
        Assert.Equal(session.Probe(upperPath, token).Candidates.ToArray(), upper.Candidates.ToArray());
        Assert.Equal(session.StatIdentity(upperPath), session.StatIdentity(upperPath, AssetProbeFreshness.Recent));
    }

    /// <summary>A warm normalized path keeps its alias and validation semantics and observes subsequent reads.</summary>
    [Fact]
    public void RememberedSpellingStillNormalizesAliasesAndRejectsInvalidComponents()
    {
        var token = TestContext.Current.CancellationToken;
        using var files = new Files();
        var archive = files.Archive("packed", BothPaths, PackedPayload, token);
        using var session = new AssetSelectionSession(AssetSourcePlan.FromPaths([archive]), new ManualClock(), token);
        var probe = session.Probe(AssetPath, AssetProbeFreshness.Recent, token);

        Assert.Same(probe, session.Probe("/" + AssetPath.Replace('\\', '/'), AssetProbeFreshness.Recent, token));
        Assert.Throws<ArgumentException>(() => session.Probe("some/../" + AssetPath, AssetProbeFreshness.Recent, token));
        var read = session.Read(AssetPath, cancellationToken: token);
        Assert.Same(read.Receipt, session.LastReceipt(probe));
    }

    /// <summary>A disposed session refuses a recent probe even when it still remembers one for the path.</summary>
    [Fact]
    public void DisposedSessionRefusesRememberedRecentProbes()
    {
        var token = TestContext.Current.CancellationToken;
        using var files = new Files();
        var archive = files.Archive("packed", BothPaths, PackedPayload, token);
        using var session = new AssetSelectionSession(AssetSourcePlan.FromPaths([archive]), new ManualClock(), token);
        Assert.Equal(AssetSelectionStatus.Selected, session.Probe(AssetPath, AssetProbeFreshness.Recent, token).Status);

        session.Dispose();

        Assert.Throws<ObjectDisposedException>(() => session.Probe(AssetPath, AssetProbeFreshness.Recent, token));
    }

    /// <summary>
    ///     A later epoch returns the probe it already has while the mounts answer the same. A loose override that
    ///     arrives, changes or goes is seen by the first recent probe of the next epoch, which is taken afresh.
    /// </summary>
    [Fact]
    public void UnchangedProbeIsKeptAcrossEpochsAndRetakenAfterALooseChange()
    {
        var token = TestContext.Current.CancellationToken;
        using var files = new Files();
        var archive = files.Archive("packed", BothPaths, PackedPayload, token);
        var clock = new ManualClock();
        using var session = new AssetSelectionSession(LooseThenArchive(files.Root, archive), clock, token);

        var first = session.Probe(AssetPath, AssetProbeFreshness.Recent, token);
        for (var epoch = 0; epoch < 3; epoch++)
        {
            clock.Advance(AssetSelectionSession.RevalidationEpochLength);
            Assert.Same(first, session.Probe(AssetPath, AssetProbeFreshness.Recent, token));
            Assert.Equal(session.Probe(AssetPath, token).Candidates.ToArray(), first.Candidates.ToArray());
        }

        var loose = files.Loose(AssetPath, LooseOverride);
        clock.Advance(AssetSelectionSession.RevalidationEpochLength);
        var overridden = session.Probe(AssetPath, AssetProbeFreshness.Recent, token);
        Assert.NotSame(first, overridden);
        Assert.Equal(loose, overridden.Selected?.SourcePath);
        Assert.Equal(2, overridden.Candidates.Length);
        clock.Advance(AssetSelectionSession.RevalidationEpochLength);
        Assert.Same(overridden, session.Probe(AssetPath, AssetProbeFreshness.Recent, token));

        File.WriteAllBytes(loose, PackedPayload);
        clock.Advance(AssetSelectionSession.RevalidationEpochLength);
        var rewritten = session.Probe(AssetPath, AssetProbeFreshness.Recent, token);
        Assert.NotSame(overridden, rewritten);
        Assert.Equal(PackedPayload.Length, rewritten.Selected?.SourceLength);
        Assert.Equal(session.Probe(AssetPath, token).Candidates.ToArray(), rewritten.Candidates.ToArray());

        File.Delete(loose);
        clock.Advance(AssetSelectionSession.RevalidationEpochLength);
        var restored = session.Probe(AssetPath, AssetProbeFreshness.Recent, token);
        Assert.NotSame(rewritten, restored);
        Assert.Equal(archive, restored.Selected?.SourcePath);
        Assert.Equal(first.Candidates.ToArray(), restored.Candidates.ToArray());
        Assert.Equal(session.StatIdentity(AssetPath), session.StatIdentity(AssetPath, AssetProbeFreshness.Recent));
    }

    /// <summary>
    ///     A kept probe still has every archive checked in the new epoch: a changed archive is reported by the first
    ///     recent probe of the same path after the epoch, and the report is not kept once the archive is back.
    /// </summary>
    [Fact]
    public void KeptProbeStillChecksItsArchiveInEachEpoch()
    {
        var token = TestContext.Current.CancellationToken;
        using var files = new Files();
        var archive = files.Archive("packed", BothPaths, PackedPayload, token);
        var written = File.GetLastWriteTimeUtc(archive);
        var clock = new ManualClock();
        using var session = new AssetSelectionSession(AssetSourcePlan.FromPaths([archive]), clock, token);
        var first = session.Probe(AssetPath, AssetProbeFreshness.Recent, token);
        Assert.Empty(first.Attempts);

        File.SetLastWriteTimeUtc(archive, written.AddHours(1));
        Assert.Same(first, session.Probe(AssetPath, AssetProbeFreshness.Recent, token));
        clock.Advance(AssetSelectionSession.RevalidationEpochLength);
        var changed = session.Probe(AssetPath, AssetProbeFreshness.Recent, token);
        Assert.Equal(AssetSelectionStatus.Unavailable, changed.Status);
        Assert.StartsWith("source-unavailable:", Assert.Single(changed.Attempts).Status, StringComparison.Ordinal);
        Assert.Equal(session.Probe(AssetPath, token).Attempts.ToArray(), changed.Attempts.ToArray());

        File.SetLastWriteTimeUtc(archive, written);
        clock.Advance(AssetSelectionSession.RevalidationEpochLength);
        var back = session.Probe(AssetPath, AssetProbeFreshness.Recent, token);
        Assert.Equal(AssetSelectionStatus.Selected, back.Status);
        Assert.Empty(back.Attempts);
        Assert.Equal(first.Candidates.ToArray(), back.Candidates.ToArray());
    }

    /// <summary>A kept probe of a path no mount holds sees a loose file arrive under a folder that did not exist.</summary>
    [Fact]
    public void KeptProbeOfAMissingPathSeesTheFileArrive()
    {
        const string absent = "meshes\\added\\crate.nif";
        var token = TestContext.Current.CancellationToken;
        using var files = new Files();
        var archive = files.Archive("packed", BothPaths, PackedPayload, token);
        var clock = new ManualClock();
        using var session = new AssetSelectionSession(LooseThenArchive(files.Root, archive), clock, token);

        var missing = session.Probe(absent, AssetProbeFreshness.Recent, token);
        Assert.Equal(AssetSelectionStatus.Missing, missing.Status);
        clock.Advance(AssetSelectionSession.RevalidationEpochLength);
        Assert.Same(missing, session.Probe(absent, AssetProbeFreshness.Recent, token));

        var loose = files.Loose(absent, LooseOverride);
        clock.Advance(AssetSelectionSession.RevalidationEpochLength);
        var found = session.Probe(absent, AssetProbeFreshness.Recent, token);
        Assert.Equal(AssetSelectionStatus.Selected, found.Status);
        Assert.Equal(loose, found.Selected?.SourcePath);
    }

    /// <summary>
    ///     A finished read drops the kept probe of its path too: the next recent probe asks every mount, in the same
    ///     epoch and with nothing changed on disk, and that fresh probe is the one later epochs keep.
    /// </summary>
    [Fact]
    public void FinishedReadDropsTheKeptProbeOfItsPath()
    {
        var token = TestContext.Current.CancellationToken;
        using var files = new Files();
        var archive = files.Archive("packed", BothPaths, PackedPayload, token);
        var clock = new ManualClock();
        using var session = new AssetSelectionSession(LooseThenArchive(files.Root, archive), clock, token);
        var before = session.Probe(AssetPath, AssetProbeFreshness.Recent, token);
        var otherBefore = session.Probe(OtherPath, AssetProbeFreshness.Recent, token);

        _ = session.Read(AssetPath, cancellationToken: token);
        var after = session.Probe(AssetPath, AssetProbeFreshness.Recent, token);
        Assert.NotSame(before, after);
        Assert.Equal(before.Candidates.ToArray(), after.Candidates.ToArray());

        clock.Advance(AssetSelectionSession.RevalidationEpochLength);
        Assert.Same(after, session.Probe(AssetPath, AssetProbeFreshness.Recent, token));
        Assert.Same(otherBefore, session.Probe(OtherPath, AssetProbeFreshness.Recent, token));
    }

    /// <summary>
    ///     What is kept is bounded: a full generation turns over, a probe asked for since the turnover survives the
    ///     next one, and a probe not asked for across two turnovers is gone.
    /// </summary>
    [Fact]
    public void KeptProbesTurnOverInTwoGenerations()
    {
        static AssetSelectionReceipt Probe(string path) =>
            new("policy", "plan", path, AssetSelectionStatus.Missing, [], null, []);

        var kept = new CarriedRecentProbes(generationCapacity: 2);
        var a = Probe("a");
        var b = Probe("b");
        kept.Keep(a);
        kept.Keep(b);
        kept.Keep(Probe("c"));
        Assert.Same(a, kept.Find("a"));
        Assert.Null(kept.Find("A"));

        kept.Keep(Probe("d"));
        Assert.Same(a, kept.Find("a"));
        Assert.Null(kept.Find("b"));

        var replaced = Probe("a");
        kept.Keep(replaced);
        Assert.Same(replaced, kept.Find("a"));
        kept.Forget("a");
        Assert.Null(kept.Find("a"));
    }

    private static AssetSourcePlan LooseThenArchive(string looseRoot, string archive) => new([
        new(looseRoot, AssetMountKind.LooseDirectory, "explicit-loose"),
        new(archive, AssetMountKind.Archive, "explicit")
    ]);

    private static string RecentKey(AssetSelectionSession session, string path) =>
        AssetCacheIdentity.Qualify(session, path, path, freshness: AssetProbeFreshness.Recent);

    private static string CurrentKey(AssetSelectionSession session, string path) =>
        AssetCacheIdentity.Qualify(session, path, path);

    /// <summary>A clock that moves only when the test advances it.</summary>
    private sealed class ManualClock : TimeProvider
    {
        private long _timestamp = TimeSpan.TicksPerDay;

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public override long GetTimestamp() => Interlocked.Read(ref _timestamp);

        internal void Advance(TimeSpan elapsed) => Interlocked.Add(ref _timestamp, elapsed.Ticks);
    }

    /// <summary>A temporary data root holding uncompressed BSA archives and loose files.</summary>
    private sealed class Files : IDisposable
    {
        internal string Root { get; } = Directory.CreateTempSubdirectory("bmt-asset-epoch-").FullName;

        internal string Archive(string name, IReadOnlyList<string> assetPaths, byte[] payload, CancellationToken token)
        {
            var path = Path.Combine(Root, name + ".bsa");
            using var writer = BsaWriter.CreateWithAutoFlags(assetPaths, compressFiles: false);
            foreach (var assetPath in assetPaths)
            {
                writer.AddFile(assetPath, payload);
            }

            writer.Write(path, token);
            return path;
        }

        internal string Loose(string assetPath, byte[] payload)
        {
            var path = Path.Combine(Root, assetPath.Replace('\\', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, payload);
            return path;
        }

        public void Dispose() => Directory.Delete(Root, true);
    }
}
