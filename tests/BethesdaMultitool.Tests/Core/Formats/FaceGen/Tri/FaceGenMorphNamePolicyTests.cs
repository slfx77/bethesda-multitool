using System.Text;
using BethesdaMultitool.Core.Formats.FaceGen.Tri;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.FaceGen.Tri;

/// <summary>Pins the Ee/Eee naming policy of Shared docs/m5-lip-clock-binding.md:130-139 on synthetic TRI documents.</summary>
public sealed class FaceGenMorphNamePolicyTests
{
    private static readonly TriMorphReference _firstDifferential = new(TriMorphKind.Differential, 0);
    private static readonly TriMorphReference _secondDifferential = new(TriMorphKind.Differential, 1);
    private static readonly TriMorphReference _firstStatistical = new(TriMorphKind.Statistical, 0);

    /// <summary>A single raw Ee maps the engine's Eee only under the repair policy; the document stays exact.</summary>
    [Fact]
    public void SingleRawEeMapsEeeOnlyUnderTheRepairPolicy()
    {
        var document = CreateDocument(["Aah", "Ee"], ["BlinkLeft"]);
        var hash = document.SourceHash;

        var repaired = FaceGenMorphNamePolicy.Fallout3NewVegasEeCompatibility.Resolve(document, "Eee");

        Assert.Equal(FaceGenMorphNameStatus.Mapped, repaired.Status);
        Assert.Equal(_secondDifferential, repaired.Morph);
        Assert.True(repaired.UsedEeCompatibility);
        Assert.Empty(repaired.CanonicalCandidates);
        Assert.Equal(new[] { _secondDifferential }, repaired.CompatibilityCandidates);
        Assert.Empty(repaired.Conflicts);
        // Control: the exact-source policy must not alias; without the repair the channel is missing.
        var exact = FaceGenMorphNamePolicy.ExactSource.Resolve(document, "Eee");
        Assert.Equal(FaceGenMorphNameStatus.Missing, exact.Status);
        Assert.Null(exact.Morph);
        Assert.Empty(exact.CompatibilityCandidates);
        // The repair changes no source identity: label, hash and the exact-name lookup are untouched.
        Assert.Equal("Ee", document.DifferentialMorphs[1].Label.Text);
        Assert.Equal(hash, document.SourceHash);
        Assert.Throws<KeyNotFoundException>(() => document.ResolveMorph("Eee"));
        Assert.Equal(_secondDifferential, document.ResolveMorph("Ee"));
    }

    /// <summary>A unique canonical Eee wins over every raw Ee spelling, which stays reported as a conflict.</summary>
    [Fact]
    public void CanonicalEeeWinsAndEveryRawEeIsReportedAsAConflict()
    {
        var document = CreateDocument(["Ee", "Eee"], ["ee"]);

        var result = FaceGenMorphNamePolicy.Fallout3NewVegasEeCompatibility.Resolve(document, "Eee");

        Assert.Equal(FaceGenMorphNameStatus.Mapped, result.Status);
        // Control: a first-match reader walking the differential family would pick index 0 (Ee) instead.
        Assert.Equal(_secondDifferential, result.Morph);
        Assert.False(result.UsedEeCompatibility);
        Assert.Equal(new[] { _secondDifferential }, result.CanonicalCandidates);
        Assert.Equal(new[] { _firstDifferential, _firstStatistical }, result.Conflicts);
        Assert.Equal(result.CompatibilityCandidates, result.Conflicts);
    }

    /// <summary>Several canonical candidates, including one per family, are ambiguous and never fall back to Ee.</summary>
    [Fact]
    public void MultipleCanonicalCandidatesAreAmbiguousAndNeverFallBackToEe()
    {
        var document = CreateDocument(["Eee", "Ee"], ["EEE"]);

        var result = FaceGenMorphNamePolicy.Fallout3NewVegasEeCompatibility.Resolve(document, "Eee");

        Assert.Equal(FaceGenMorphNameStatus.Ambiguous, result.Status);
        // Control: falling back to the single raw Ee (index 1) would map instead of refusing.
        Assert.Null(result.Morph);
        Assert.False(result.UsedEeCompatibility);
        Assert.Equal(new[] { _firstDifferential, _firstStatistical }, result.CanonicalCandidates);
        Assert.Equal(new[] { _secondDifferential }, result.CompatibilityCandidates);
        Assert.Equal(new[] { _secondDifferential }, result.Conflicts);
    }

    /// <summary>Several raw Ee candidates without a canonical Eee are ambiguous, across families too.</summary>
    [Fact]
    public void MultipleRawEeCandidatesWithoutCanonicalAreAmbiguous()
    {
        var crossFamily = CreateDocument(["Ee"], ["EE"]);
        var sameFamily = CreateDocument(["Ee", "eE"], []);

        var across = FaceGenMorphNamePolicy.Fallout3NewVegasEeCompatibility.Resolve(crossFamily, "Eee");
        var within = FaceGenMorphNamePolicy.Fallout3NewVegasEeCompatibility.Resolve(sameFamily, "Eee");

        Assert.Equal(FaceGenMorphNameStatus.Ambiguous, across.Status);
        Assert.Null(across.Morph);
        Assert.Equal(new[] { _firstDifferential, _firstStatistical }, across.CompatibilityCandidates);
        Assert.Empty(across.Conflicts);
        Assert.Equal(FaceGenMorphNameStatus.Ambiguous, within.Status);
        Assert.Equal(new[] { _firstDifferential, _secondDifferential }, within.CompatibilityCandidates);
    }

    /// <summary>A duplicate identity across families is ambiguous for any channel, not only for Eee.</summary>
    [Fact]
    public void DuplicateIdentityAcrossFamiliesIsAmbiguous()
    {
        var document = CreateDocument(["BlinkLeft"], ["blinkleft"]);

        foreach (var policy in new[] { FaceGenMorphNamePolicy.ExactSource, FaceGenMorphNamePolicy.Fallout3NewVegasEeCompatibility })
        {
            var result = policy.Resolve(document, "BlinkLeft");
            Assert.Equal(FaceGenMorphNameStatus.Ambiguous, result.Status);
            Assert.Equal(new[] { _firstDifferential, _firstStatistical }, result.CanonicalCandidates);
        }
    }

    /// <summary>Matching folds ASCII case only and is exact in length; the repair touches no other channel.</summary>
    [Fact]
    public void MatchingIsAsciiCaseInsensitiveExactLengthAndRepairsOnlyEee()
    {
        var document = CreateDocument(["AAH", "Aahh", (char)0xC0 + "ah"], ["Ee"]);
        var policy = FaceGenMorphNamePolicy.Fallout3NewVegasEeCompatibility;

        var aah = policy.Resolve(document, "Aah");

        // Control: a case-sensitive ordinal compare misses AAH; a prefix compare would also claim Aahh.
        Assert.Equal(FaceGenMorphNameStatus.Mapped, aah.Status);
        Assert.Equal(_firstDifferential, aah.Morph);
        Assert.Equal(new[] { _firstDifferential }, aah.CanonicalCandidates);
        Assert.Equal(FaceGenMorphNameStatus.Missing, policy.Resolve(document, "Aa").Status);
        Assert.Equal(FaceGenMorphNameStatus.Missing, policy.Resolve(document, "Eh").Status);
        Assert.Empty(policy.Resolve(document, "Eh").CompatibilityCandidates);
        // The engine's channel names are case-insensitive too, so a differently cased Eee still repairs.
        var shouted = policy.Resolve(document, "EEE");
        Assert.Equal(FaceGenMorphNameStatus.Mapped, shouted.Status);
        Assert.True(shouted.UsedEeCompatibility);
        Assert.Equal(_firstStatistical, shouted.Morph);
        Assert.True(FaceGenMorphNamePolicy.NamesMatch("BLINKleft", "BlinkLeft"));
        Assert.False(FaceGenMorphNamePolicy.NamesMatch((char)0xC0 + "ah", "Aah"));
        Assert.False(FaceGenMorphNamePolicy.NamesMatch("Aah ", "Aah"));
    }

    /// <summary>Missing channels keep empty candidate lists and argument errors are explicit.</summary>
    [Fact]
    public void MissingChannelsAndInvalidArgumentsAreExplicit()
    {
        var document = CreateDocument(["Aah"], []);
        var policy = FaceGenMorphNamePolicy.Fallout3NewVegasEeCompatibility;

        var missing = policy.Resolve(document, "Th");

        Assert.Equal(FaceGenMorphNameStatus.Missing, missing.Status);
        Assert.Null(missing.Morph);
        Assert.Empty(missing.CanonicalCandidates);
        Assert.Empty(missing.CompatibilityCandidates);
        Assert.Equal("Th", missing.EngineChannel);
        Assert.Same(policy, missing.Policy);
        Assert.Equal("Fallout3NewVegasEeCompatibility", policy.Name);
        Assert.True(policy.RepairsEeSpelling);
        Assert.False(FaceGenMorphNamePolicy.ExactSource.RepairsEeSpelling);
        Assert.Throws<ArgumentNullException>(() => policy.Resolve(null!, "Aah"));
        Assert.Throws<ArgumentNullException>(() => policy.Resolve(document, null!));
        Assert.Throws<ArgumentException>(() => policy.Resolve(document, string.Empty));
        Assert.Throws<ArgumentException>(() => policy.Resolve(document, "Ee\0"));
        Assert.Throws<ArgumentException>(() => policy.Resolve(document, (char)0xC8 + "e"));
    }

    /// <summary>Writes a minimal valid FRTRI003 document: one base vertex, no facets and the given morph labels.</summary>
    private static TriDocument CreateDocument(string[] differential, string[] statistical)
    {
        using var stream = new MemoryStream();
        using (var writer = new BinaryWriter(stream, Encoding.Latin1, leaveOpen: true))
        {
            writer.Write("FRTRI003"u8);
            int[] header = [1, 0, 0, 0, 0, 0, 0, differential.Length, statistical.Length, statistical.Length];
            foreach (var value in header)
            {
                writer.Write(value);
            }

            writer.Write(new byte[16]);
            for (var coordinate = 0; coordinate < 3 * (1 + statistical.Length); coordinate++)
            {
                writer.Write(0f);
            }

            foreach (var name in differential)
            {
                WriteName(writer, name);
                writer.Write(1f);
                writer.Write(new byte[6]);
            }

            foreach (var name in statistical)
            {
                WriteName(writer, name);
                writer.Write(1);
                writer.Write(0);
            }
        }

        return TriReader.Read(stream.ToArray(), TestContext.Current.CancellationToken);
    }

    /// <summary>Writes one NUL-terminated Latin-1 morph label with its length prefix.</summary>
    private static void WriteName(BinaryWriter writer, string name)
    {
        var bytes = Encoding.Latin1.GetBytes(name);
        writer.Write(bytes.Length + 1);
        writer.Write(bytes);
        writer.Write((byte)0);
    }
}
