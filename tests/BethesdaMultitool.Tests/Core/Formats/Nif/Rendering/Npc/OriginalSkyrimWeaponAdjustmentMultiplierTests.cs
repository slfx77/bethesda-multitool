using BethesdaMultitool.Core.Formats.Esm.Enums;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.Records;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Semantic.LoadOrder;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Npc;

/// <summary>Complete original-source evidence distinguishes the native pose multiplier from missing or invalid overrides.</summary>
public sealed class OriginalSkyrimWeaponAdjustmentMultiplierTests
{
    /// <summary>Only proved absence across all loaded sources selects the executable's native default.</summary>
    [Fact]
    public void CompleteSourcesWithoutAnOverrideUseTheExplicitNativeDefault()
    {
        var view = View([Setting(3, "fUnrelatedSetting")], []);
        Assert.True(view.HasCompleteGameSettingSources);

        var result = OriginalSkyrimWeaponAdjustmentMultiplierResolver.Resolve(view);

        Assert.Equal(0.5f, result.Value);
        Assert.True(result.UsesNativeDefault);
        Assert.Null(result.Winner);
        Assert.Empty(result.Candidates);
        Assert.Empty(result.Diagnostics);
        Assert.Contains("no override", result.Reason);
    }

    /// <summary>Last defining source wins case-insensitively, preserving zero and negative values and original record identity.</summary>
    [Theory]
    [InlineData(0f)]
    [InlineData(0.5f)]
    [InlineData(-0.25f)]
    [InlineData(1.75f)]
    public void UniqueFiniteOverrideWinsWithoutClampingOrMergedRecordFallback(float value)
    {
        var master = Setting(0.2f);
        var plugin = Setting(value, "FBODYMORPHWEAPONADJUSTMULT") with { FormId = 0x801, Offset = 48 };
        var view = View([master], [plugin], []);
        view.Records.GameSettings.Clear(); // A display/winner-filtered collection is not the setting inventory.

        var result = OriginalSkyrimWeaponAdjustmentMultiplierResolver.Resolve(view);

        Assert.Equal(BitConverter.SingleToUInt32Bits(value), BitConverter.SingleToUInt32Bits(result.Value!.Value));
        Assert.False(result.UsesNativeDefault);
        Assert.NotNull(result.Winner);
        Assert.Equal(1, result.Winner.SourceIndex);
        Assert.Equal(view.Order.Entries[1].Path, result.Winner.SourcePath);
        Assert.Same(plugin, result.Winner.Record);
        Assert.Equal(2, result.Candidates.Count);
        Assert.Same(master, result.Candidates[0].Record);
        Assert.Equal(view.Order.Entries[0].Path, result.Candidates[0].SourcePath);
        Assert.Empty(result.Diagnostics);
    }

    /// <summary>The last defining source cannot inherit an earlier value or native default when its own value is invalid.</summary>
    [Theory]
    [InlineData("missing-float")]
    [InlineData("nan")]
    [InlineData("positive-infinity")]
    [InlineData("negative-infinity")]
    [InlineData("integer")]
    public void MalformedWinningOverrideRemainsUnavailable(string scenario)
    {
        var malformed = scenario switch
        {
            "missing-float" => Setting(null),
            "nan" => Setting(float.NaN),
            "positive-infinity" => Setting(float.PositiveInfinity),
            "negative-infinity" => Setting(float.NegativeInfinity),
            _ => Setting(0.75f) with { ValueType = GameSettingType.Integer, IntValue = 1 }
        };
        var view = View([Setting(0.25f)], [malformed], []);
        Assert.True(view.HasCompleteGameSettingSources);

        var result = OriginalSkyrimWeaponAdjustmentMultiplierResolver.Resolve(view);

        Assert.Null(result.Value);
        Assert.False(result.UsesNativeDefault);
        Assert.Null(result.Winner);
        Assert.Equal(2, result.Candidates.Count);
        Assert.Same(malformed, result.Candidates[^1].Record);
        Assert.Contains(view.Order.Entries[1].Path, Assert.Single(result.Diagnostics));
        Assert.Contains("not fallbacks", result.Reason);
    }

    /// <summary>Ordering duplicate records within the final defining plugin never manufactures a winner.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void DuplicateWinningDefinitionsRemainAmbiguous(bool reverse)
    {
        var first = Setting(0.25f);
        var second = Setting(0.75f, "fbodymorphweaponadjustmult") with { FormId = 0x801, Offset = 48 };
        var view = View([Setting(0.1f)], reverse ? [second, first] : [first, second], []);
        Assert.True(view.HasCompleteGameSettingSources);

        var result = OriginalSkyrimWeaponAdjustmentMultiplierResolver.Resolve(view);

        Assert.Null(result.Value);
        Assert.False(result.UsesNativeDefault);
        Assert.Null(result.Winner);
        Assert.Equal(3, result.Candidates.Count);
        Assert.All(result.Candidates.Skip(1), candidate => Assert.Equal(1, candidate.SourceIndex));
        Assert.Contains("2 times", Assert.Single(result.Diagnostics));
        Assert.Contains("more than once", result.Reason);
    }

    /// <summary>Earlier malformed and duplicate definitions remain visible while a unique later override resolves.</summary>
    [Fact]
    public void EarlierInvalidDefinitionsRetainProvenanceWithoutOverridingAValidWinner()
    {
        var malformed = Setting(float.NaN);
        var earlier = Setting(0.2f) with { FormId = 0x801, Offset = 48 };
        var winner = Setting(0.75f);
        var view = View([malformed, earlier], [winner]);

        var result = OriginalSkyrimWeaponAdjustmentMultiplierResolver.Resolve(view);

        Assert.Equal(0.75f, result.Value);
        Assert.False(result.UsesNativeDefault);
        Assert.Same(winner, result.Winner!.Record);
        Assert.Equal(3, result.Candidates.Count);
        Assert.Same(malformed, result.Candidates[0].Record);
        Assert.Same(earlier, result.Candidates[1].Record);
        Assert.Equal(2, result.Diagnostics.Count);
        Assert.All(result.Diagnostics, message => Assert.Contains(view.Order.Entries[0].Path, message));
    }

    /// <summary>Typed-only records cannot prove a value or hide a target definition behind an unrelated parsed name.</summary>
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void MissingRawEvidenceCannotSelectOrDefault(bool target, bool earlierOverride)
    {
        var unverified = Setting(0.75f, target ? OriginalSkyrimWeaponAdjustmentMultiplierResolver.EditorId : "fUnrelated")
            with { RawEvidence = null };
        var view = View(earlierOverride ? [Setting(0.25f)] : [], [unverified]);
        Assert.True(view.HasCompleteGameSettingSources);

        var result = OriginalSkyrimWeaponAdjustmentMultiplierResolver.Resolve(view);

        Assert.Null(result.Value);
        Assert.False(result.UsesNativeDefault);
        Assert.Null(result.Winner);
        Assert.Equal((earlierOverride ? 1 : 0) + (target ? 1 : 0), result.Candidates.Count);
        Assert.Contains(result.Diagnostics, issue => issue.Contains(view.Order.Entries[1].Path, StringComparison.Ordinal) &&
            issue.Contains("raw identity evidence", StringComparison.Ordinal));
    }

    /// <summary>A later proved override may replace uncertain earlier definitions while retaining their diagnostic.</summary>
    [Fact]
    public void EarlierUncertainIdentityCanBeSupersededByAProvedLaterWinner()
    {
        var unverified = Setting(0.25f, "fUnrelated") with { RawEvidence = null };
        var winner = Setting(0.75f);
        var view = View([unverified], [winner]);

        var result = OriginalSkyrimWeaponAdjustmentMultiplierResolver.Resolve(view);

        Assert.Equal(0.75f, result.Value);
        Assert.False(result.UsesNativeDefault);
        Assert.Same(winner, result.Winner!.Record);
        Assert.Same(winner, Assert.Single(result.Candidates).Record);
        Assert.Contains(view.Order.Entries[0].Path, Assert.Single(result.Diagnostics));
    }

    /// <summary>Record order in one source cannot override a sibling whose raw target identity remains unknown.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void UncertainSiblingCannotBeBypassedByRecordOrder(bool reverse)
    {
        var unverified = Setting(0.25f, "fUnrelated") with { RawEvidence = null };
        var candidate = Setting(0.75f) with { FormId = 0x801, Offset = 48 };
        var view = View(reverse ? [candidate, unverified] : [unverified, candidate]);

        var result = OriginalSkyrimWeaponAdjustmentMultiplierResolver.Resolve(view);

        Assert.Null(result.Value);
        Assert.False(result.UsesNativeDefault);
        Assert.Null(result.Winner);
        Assert.Same(candidate, Assert.Single(result.Candidates).Record);
        Assert.Single(result.Diagnostics);
    }

    /// <summary>Missing sources, masters, typed records or physical evidence cannot establish the absence needed for a default.</summary>
    [Theory]
    [InlineData("omitted-source")]
    [InlineData("missing-master")]
    [InlineData("unparsed-header")]
    [InlineData("no-physical-evidence")]
    public void IncompleteSourcesNeverBecomeANativeDefault(string scenario)
    {
        var order = scenario == "missing-master"
            ? PluginLoadOrder.Create(["Override.esp"], true, _ => ["Absent.esm"])
            : Order(2);
        var empty = Records([]);
        LoadOrderSelectionView view;
        if (scenario == "no-physical-evidence")
        {
            view = LoadOrderSelectionView.FromSources(order, LoadOrderRecordIndex.Create(order, []),
                [(order.Entries[0], empty), (order.Entries[1], empty)]);
        }
        else if (scenario == "unparsed-header")
        {
            view = LoadOrderSelectionView.FromParsedSources(order,
                [(order.Entries[0], empty, Scan([])), (order.Entries[1], empty, Scan([Setting(0.75f)]))]);
        }
        else
        {
            view = LoadOrderSelectionView.FromParsedSources(order, [(order.Entries[0], empty, Scan([]))]);
        }
        Assert.False(view.HasCompleteGameSettingSources);

        var result = OriginalSkyrimWeaponAdjustmentMultiplierResolver.Resolve(view);

        Assert.Null(result.Value);
        Assert.False(result.UsesNativeDefault);
        Assert.Null(result.Winner);
        Assert.Contains("complete GMST inventory", result.Reason);
    }

    /// <summary>A complete inventory from a different game cannot acquire original Skyrim's native constant.</summary>
    [Fact]
    public void OtherGameDoesNotAcquireTheSkyrimDefault()
    {
        var order = Order(1);
        var records = Records([]) with { Game = BethesdaGame.FalloutNewVegas };
        var view = LoadOrderSelectionView.FromParsedSources(order, [(order.Entries[0], records, Scan([]))]);
        Assert.True(view.HasCompleteGameSettingSources);

        var result = OriginalSkyrimWeaponAdjustmentMultiplierResolver.Resolve(view);

        Assert.Null(result.Value);
        Assert.False(result.UsesNativeDefault);
        Assert.Contains("original Skyrim", result.Reason);
    }

    /// <summary>Cancellation remains an explicit caller outcome instead of returning the native default.</summary>
    [Fact]
    public void CanceledResolutionDoesNotPublishAValue()
    {
        var view = View(Array.Empty<GameSettingRecord>());
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        Assert.Throws<OperationCanceledException>(() =>
            OriginalSkyrimWeaponAdjustmentMultiplierResolver.Resolve(view, cancellation.Token));
        Assert.Throws<ArgumentNullException>(() => OriginalSkyrimWeaponAdjustmentMultiplierResolver.Resolve(null!));
    }

    private static LoadOrderSelectionView View(params GameSettingRecord[][] inventories)
    {
        var order = Order(inventories.Length);
        return LoadOrderSelectionView.FromParsedSources(order, inventories.Select((records, index) =>
            (order.Entries[index], Records(records), Scan(records))).ToArray());
    }

    private static PluginLoadOrder Order(int count) => PluginLoadOrder.Create(
        Enumerable.Range(0, count).Select(index => $"Source{index}.esp").ToArray(), false, _ => []);

    private static RecordCollection Records(GameSettingRecord[] records) => new()
    {
        Game = BethesdaGame.Skyrim, GameSettings = [.. records]
    };

    private static EsmRecordScanResult Scan(GameSettingRecord[] records) => new()
    {
        MainRecords = records.Select(record => new DetectedMainRecord("GMST", 20, 0,
            record.FormId, record.Offset, record.IsBigEndian)).ToList()
    };

    /// <summary>Authors explicit synthetic raw-field proof; production typed-only records are not implicitly trusted.</summary>
    private static GameSettingRecord Setting(float? value, string editorId = OriginalSkyrimWeaponAdjustmentMultiplierResolver.EditorId) => new()
    {
        FormId = 0x800, Offset = 24, EditorId = editorId,
        ValueType = GameSettingType.Float, FloatValue = value,
        RawEvidence = new GameSettingRawEvidence([editorId], true, true, true, [])
    };
}
