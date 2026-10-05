using BethesdaMultitool.Core.Formats.Esm.Enums;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Media.Audio.Lip;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Media.Audio.Lip;

/// <summary>Pins the fSpeechDelay precedence rules of Shared docs/m5-lip-clock-binding.md:83-87 and :161-170.</summary>
public sealed class SpeechDelayResolverTests
{
    /// <summary>The documented FNV master FormID of the fSpeechDelay GMST.</summary>
    private const uint SpeechDelayFormId = 0x00056E31;

    /// <summary>The last loaded definition wins, matched case-insensitively, and every earlier one stays reported.</summary>
    [Fact]
    public void LastLoadedDefinitionWinsAndOverriddenCandidatesStayReported()
    {
        var masterRecord = Float(SpeechDelayFormId, "fSpeechDelay", 0.17f);
        var pluginRecord = Float(SpeechDelayFormId, "FSPEECHDELAY", 0.25f);
        var master = new GameSettingSource("FalloutNV.esm", [Float(0x00056E30, "fItemRepairCostMult", 2f), masterRecord]);
        var plugin = new GameSettingSource("Override.esp", [pluginRecord]);

        var resolution = SpeechDelayResolver.Resolve([master, plugin], TestContext.Current.CancellationToken);

        Assert.Equal(SpeechDelayResolutionStatus.Resolved, resolution.Status);
        Assert.Equal(0.25f, resolution.Value);
        Assert.Same(pluginRecord, resolution.Winner!.Record);
        Assert.Equal(1, resolution.Winner.SourceIndex);
        Assert.Equal("Override.esp", resolution.Winner.SourceName);
        var overridden = Assert.Single(resolution.Overridden);
        Assert.Same(masterRecord, overridden.Record);
        Assert.Equal(2, resolution.Candidates.Count);
        Assert.Empty(resolution.Diagnostics);
        var emptyLaterSource = new GameSettingSource("Unrelated.esp", [Float(0x1234, "fOtherSetting", 1f)]);
        Assert.Same(pluginRecord, SpeechDelayResolver.Resolve([master, plugin, emptyLaterSource],
            TestContext.Current.CancellationToken).Winner!.Record);
        // Control: a first-definition-wins reading of the same unmerged inventory keeps the master's 0.17.
        var firstWins = new[] { master, plugin }.SelectMany(source => source.Settings)
            .First(setting => string.Equals(setting.EditorId, "fSpeechDelay", StringComparison.OrdinalIgnoreCase));
        Assert.NotEqual(resolution.Value, firstWins.FloatValue);
        // Order is the caller's: reversing it changes the winner.
        Assert.Equal(0.17f, SpeechDelayResolver.Resolve([plugin, master], TestContext.Current.CancellationToken).Value);
    }

    /// <summary>A missing setting yields no value; the executable's static zero would mistime the documented pair.</summary>
    [Fact]
    public void MissingSettingYieldsNoValueRatherThanTheStaticZero()
    {
        var master = new GameSettingSource("FalloutNV.esm", [Float(0x00056E30, "fItemRepairCostMult", 2f)]);

        var resolution = SpeechDelayResolver.Resolve([master], TestContext.Current.CancellationToken);
        var empty = SpeechDelayResolver.Resolve([], TestContext.Current.CancellationToken);

        Assert.Equal(SpeechDelayResolutionStatus.Missing, resolution.Status);
        Assert.Null(resolution.Value);
        Assert.Null(resolution.Winner);
        Assert.Empty(resolution.Candidates);
        Assert.Empty(resolution.Diagnostics);
        Assert.Equal(SpeechDelayResolutionStatus.Missing, empty.Status);
        // Control: the static zero schedules Mr. New Vegas's audio 166 ms after submission, not the documented 336 ms.
        var lead = LipSpeechFixture.Blank(-5, 124);
        Assert.Equal(166, LipSpeechSchedule.Create(lead, 0f, TestContext.Current.CancellationToken).AudioDelayMilliseconds);
        Assert.Equal(336, LipSpeechSchedule.Create(lead, 0.17f, TestContext.Current.CancellationToken).AudioDelayMilliseconds);
    }

    /// <summary>Earlier duplicate definitions stay diagnostic when a later source supplies one valid winner.</summary>
    [Fact]
    public void EarlierDuplicateDefinitionsAreReportedWithoutPoisoningALaterWinner()
    {
        var master = new GameSettingSource("FalloutNV.esm",
            [Float(SpeechDelayFormId, "fSpeechDelay", 0.17f), Float(0x00F00001, "fspeechdelay", 0.5f)]);
        var plugin = new GameSettingSource("Override.esp", [Float(SpeechDelayFormId, "fSpeechDelay", 0.25f)]);

        var resolution = SpeechDelayResolver.Resolve([master, plugin], TestContext.Current.CancellationToken);

        Assert.Equal(SpeechDelayResolutionStatus.Resolved, resolution.Status);
        Assert.Equal(0.25f, resolution.Value);
        Assert.Same(plugin.Settings[0], resolution.Winner!.Record);
        Assert.Equal(3, resolution.Candidates.Count);
        Assert.Equal(2, resolution.Overridden.Count);
        var diagnostic = Assert.Single(resolution.Diagnostics);
        Assert.Equal(SpeechDelayResolutionStatus.Ambiguous, diagnostic.Status);
        Assert.Equal(0, diagnostic.SourceIndex);
        Assert.Equal("FalloutNV.esm", diagnostic.SourceName);
        Assert.Contains("2 times", diagnostic.Reason, StringComparison.Ordinal);
    }

    /// <summary>A duplicated winning source cannot pick its final record or fall back to an earlier valid source.</summary>
    [Fact]
    public void DuplicateWinningDefinitionsAreAmbiguousRegardlessOfRecordOrder()
    {
        var master = new GameSettingSource("SameName.esp", [Float(SpeechDelayFormId, "fSpeechDelay", 0.17f)]);
        var first = Float(SpeechDelayFormId, "fSpeechDelay", 0.25f);
        var second = Float(0x00F00001, "FSPEECHDELAY", 0.5f);
        foreach (var definitions in new[] { new[] { first, second }, new[] { second, first } })
        {
            var duplicate = new GameSettingSource("SameName.esp", definitions);
            var resolution = SpeechDelayResolver.Resolve([master, duplicate, new GameSettingSource("Empty.esp", [])],
                TestContext.Current.CancellationToken);

            Assert.Equal(SpeechDelayResolutionStatus.Ambiguous, resolution.Status);
            Assert.Null(resolution.Winner);
            Assert.Null(resolution.Value);
            Assert.Empty(resolution.Overridden);
            Assert.Equal(3, resolution.Candidates.Count);
            var diagnostic = Assert.Single(resolution.Diagnostics);
            Assert.Equal(SpeechDelayResolutionStatus.Ambiguous, diagnostic.Status);
            // Names are display identities, not precedence keys: source index 1 is the ambiguous winner.
            Assert.Equal(1, diagnostic.SourceIndex);
        }
    }

    /// <summary>An invalid winning value stays unresolved; an earlier valid value is never a silent fallback.</summary>
    [Fact]
    public void MalformedWinningDefinitionsRefuseInsteadOfFallingBack()
    {
        var master = new GameSettingSource("FalloutNV.esm", [Float(SpeechDelayFormId, "fSpeechDelay", 0.17f)]);
        foreach (var bad in MalformedDefinitions())
        {
            var invalid = new GameSettingSource("Bad.esp", [bad]);
            var alone = SpeechDelayResolver.Resolve([invalid], TestContext.Current.CancellationToken);
            var afterValid = SpeechDelayResolver.Resolve([master, invalid], TestContext.Current.CancellationToken);

            Assert.Equal(SpeechDelayResolutionStatus.Malformed, alone.Status);
            Assert.Equal(SpeechDelayResolutionStatus.Malformed, afterValid.Status);
            Assert.Null(afterValid.Winner);
            Assert.Null(afterValid.Value);
            Assert.Empty(afterValid.Overridden);
            Assert.Equal(2, afterValid.Candidates.Count);
            var diagnostic = Assert.Single(afterValid.Diagnostics);
            Assert.Equal(SpeechDelayResolutionStatus.Malformed, diagnostic.Status);
            Assert.Equal(1, diagnostic.SourceIndex);
            Assert.Equal("Bad.esp", diagnostic.SourceName);
            Assert.Contains("0x00056E31", diagnostic.Reason, StringComparison.Ordinal);
        }
    }

    /// <summary>Earlier malformed values remain in the report while a later unique valid definition resolves.</summary>
    [Fact]
    public void EarlierMalformedDefinitionsAreDiagnosticWithoutPoisoningALaterWinner()
    {
        var valid = new GameSettingSource("Override.esp", [Float(SpeechDelayFormId, "fSpeechDelay", 0.25f)]);
        foreach (var bad in MalformedDefinitions())
        {
            var resolution = SpeechDelayResolver.Resolve([new GameSettingSource("Bad.esp", [bad]), valid],
                TestContext.Current.CancellationToken);

            Assert.Equal(SpeechDelayResolutionStatus.Resolved, resolution.Status);
            Assert.Equal(0.25f, resolution.Value);
            Assert.Same(valid.Settings[0], resolution.Winner!.Record);
            Assert.Same(bad, Assert.Single(resolution.Overridden).Record);
            var diagnostic = Assert.Single(resolution.Diagnostics);
            Assert.Equal(SpeechDelayResolutionStatus.Malformed, diagnostic.Status);
            Assert.Equal(0, diagnostic.SourceIndex);
            Assert.Equal("Bad.esp", diagnostic.SourceName);
        }
    }

    /// <summary>Finite negative source values resolve exactly, but the scheduler explicitly refuses to preview them.</summary>
    [Fact]
    public void NegativeFiniteValueIsRetainedButSchedulingIsUnsupported()
    {
        var record = Float(SpeechDelayFormId, "fSpeechDelay", -0.01f);
        var resolution = SpeechDelayResolver.Resolve([new GameSettingSource("Negative.esp", [record])],
            TestContext.Current.CancellationToken);

        Assert.Equal(SpeechDelayResolutionStatus.Resolved, resolution.Status);
        Assert.Same(record, resolution.Winner!.Record);
        var value = resolution.Value!.Value;
        Assert.Equal(BitConverter.SingleToInt32Bits(-0.01f), BitConverter.SingleToInt32Bits(value));
        Assert.Empty(resolution.Diagnostics);
        var unsupported = Assert.Throws<NotSupportedException>(() => LipSpeechSchedule.Create(
            LipSpeechFixture.Blank(-5, 124), value, TestContext.Current.CancellationToken));
        Assert.Contains("negative fSpeechDelay", unsupported.Message, StringComparison.Ordinal);
        Assert.Contains("not clamped or replaced", unsupported.Message, StringComparison.Ordinal);
        // Refusal must neither erase the resolved value nor replace it with the master's default or static zero.
        Assert.Equal(-0.01f, resolution.Value);
    }

    /// <summary>Sources copy their records, and invalid inventories and cancellation are rejected explicitly.</summary>
    [Fact]
    public void SourcesCopyTheirInventoryAndArgumentsAreChecked()
    {
        var records = new List<GameSettingRecord> { Float(SpeechDelayFormId, "fSpeechDelay", 0.17f) };
        var source = new GameSettingSource("FalloutNV.esm", records);
        records.Clear();
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();

        Assert.Single(source.Settings);
        Assert.Equal(0.17f, SpeechDelayResolver.Resolve([source], TestContext.Current.CancellationToken).Value);
        Assert.Throws<ArgumentNullException>(() => SpeechDelayResolver.Resolve(null!, TestContext.Current.CancellationToken));
        Assert.Throws<ArgumentException>(() => SpeechDelayResolver.Resolve([source, null!], TestContext.Current.CancellationToken));
        Assert.Throws<OperationCanceledException>(() => SpeechDelayResolver.Resolve([source], cancelled.Token));
        Assert.Throws<ArgumentException>(() => new GameSettingSource(" ", []));
        Assert.Throws<ArgumentNullException>(() => new GameSettingSource("a.esp", null!));
        Assert.Throws<ArgumentException>(() => new GameSettingSource("a.esp", [null!]));
    }

    /// <summary>Creates a float GMST as the ESM parser would.</summary>
    private static GameSettingRecord Float(uint formId, string editorId, float value)
        => new() { FormId = formId, EditorId = editorId, ValueType = GameSettingType.Float, FloatValue = value };

    /// <summary>Independent invalid encodings: wrong kind, absent value and each class of nonfinite float.</summary>
    private static GameSettingRecord[] MalformedDefinitions() =>
    [
        new() { FormId = SpeechDelayFormId, EditorId = "fSpeechDelay", ValueType = GameSettingType.Integer, IntValue = 0 },
        new() { FormId = SpeechDelayFormId, EditorId = "fSpeechDelay", ValueType = GameSettingType.Float },
        Float(SpeechDelayFormId, "fSpeechDelay", float.NaN),
        Float(SpeechDelayFormId, "fSpeechDelay", float.PositiveInfinity),
        Float(SpeechDelayFormId, "fSpeechDelay", float.NegativeInfinity)
    ];
}
