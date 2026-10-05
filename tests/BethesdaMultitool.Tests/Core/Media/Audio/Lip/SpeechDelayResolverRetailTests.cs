using System.Buffers.Binary;
using System.Text;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Media.Audio.Lip;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Media.Audio.Lip;

/// <summary>
///     The installed FalloutNV.esm resolves fSpeechDelay to GMST 00056E31 = 0.17 (Shared docs/m5-lip-clock-binding.md:83-87),
///     pinned by FormID, editor ID and encoded value, never by the master's hash.
/// </summary>
[Trait("Category", TestCategories.BucketB)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class SpeechDelayResolverRetailTests
{
    /// <summary>The documented FormID of the master's fSpeechDelay GMST.</summary>
    private const uint SpeechDelayFormId = 0x00056E31;

    /// <summary>The documented DATA bytes 7B 14 2E 3E, read little-endian: float32 0.17000000178813934.</summary>
    private const int SpeechDelayBits = 0x3E2E147B;

    /// <summary>Requires the repository's explicit real-asset test opt-in.</summary>
    public SpeechDelayResolverRetailTests() => BucketBTestGuard.SkipUnlessEnabled();

    /// <summary>
    ///     An independent byte walk of the master's GMST group proves the parsed inventory complete and supplies the
    ///     raw DATA bytes; the resolver must return that record. Controls: the FormID and editor ID lookups must agree,
    ///     an inventory without the record is missing rather than zero, and the static zero would schedule
    ///     Mr. New Vegas's audio at 166 ms instead of 336 ms.
    /// </summary>
    [Fact]
    public async Task InstalledMasterResolvesTheDocumentedSetting()
    {
        var esm = RealAssetPaths.Masters.FalloutNv();
        Assert.SkipUnless(esm is not null, RealAssetPaths.SkipMessage("FalloutNV.esm"));
        var (rawCount, rawFormId, rawData) = WalkGmstGroup(esm);
        var loaded = await RealAssetEsmCache.LoadAsync(esm, TestContext.Current.CancellationToken);
        var settings = loaded.Records.GameSettings;

        Assert.Equal(rawCount, settings.Count);
        Assert.Equal(SpeechDelayFormId, rawFormId);
        Assert.Equal(SpeechDelayBits, BinaryPrimitives.ReadInt32LittleEndian(rawData));
        var byFormId = Assert.Single(settings, setting => setting.FormId == SpeechDelayFormId);
        Assert.Equal("fSpeechDelay", byFormId.EditorId);

        var resolution = SpeechDelayResolver.Resolve([new GameSettingSource("FalloutNV.esm", settings)],
            TestContext.Current.CancellationToken);

        Assert.Equal(SpeechDelayResolutionStatus.Resolved, resolution.Status);
        Assert.Same(byFormId, resolution.Winner!.Record);
        var value = resolution.Value!.Value;
        Assert.Equal(SpeechDelayBits, BitConverter.SingleToInt32Bits(value));
        Assert.Empty(resolution.Overridden);
        Assert.Empty(resolution.Diagnostics);
        var single = Assert.Single(resolution.Candidates);
        Assert.Equal(0, single.SourceIndex);

        var withoutRecord = settings.Where(setting => setting.FormId != SpeechDelayFormId);
        var missing = SpeechDelayResolver.Resolve([new GameSettingSource("FalloutNV.esm", withoutRecord)],
            TestContext.Current.CancellationToken);
        Assert.Equal(SpeechDelayResolutionStatus.Missing, missing.Status);
        Assert.Null(missing.Value);
        var lead = LipSpeechFixture.Blank(-5, 124);
        Assert.Equal(336, LipSpeechSchedule.Create(lead, value, TestContext.Current.CancellationToken).AudioDelayMilliseconds);
        Assert.Equal(166, LipSpeechSchedule.Create(lead, 0f, TestContext.Current.CancellationToken).AudioDelayMilliseconds);
    }

    /// <summary>
    ///     Counts every record in the top-level GMST group with a minimal little-endian FO3/FNV walker (24-byte record and
    ///     group headers), and returns the FormID and DATA bytes of the record whose EDID is fSpeechDelay.
    /// </summary>
    private static (int Count, uint FormId, byte[] Data) WalkGmstGroup(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        Span<byte> header = stackalloc byte[24];
        stream.ReadExactly(header);
        Assert.True(header[..4].SequenceEqual("TES4"u8), "The master does not start with a TES4 record.");
        stream.Seek(24 + BinaryPrimitives.ReadUInt32LittleEndian(header[4..]), SeekOrigin.Begin);
        while (stream.Position < stream.Length)
        {
            var groupStart = stream.Position;
            stream.ReadExactly(header);
            Assert.True(header[..4].SequenceEqual("GRUP"u8), $"Expected a top-level GRUP at byte {groupStart}.");
            var groupEnd = groupStart + BinaryPrimitives.ReadUInt32LittleEndian(header[4..]);
            if (!header[8..12].SequenceEqual("GMST"u8))
            {
                stream.Seek(groupEnd, SeekOrigin.Begin);
                continue;
            }

            var count = 0;
            var formId = 0u;
            byte[]? data = null;
            while (stream.Position < groupEnd)
            {
                stream.ReadExactly(header);
                Assert.True(header[..4].SequenceEqual("GMST"u8), $"Expected a GMST record at byte {stream.Position - 24}.");
                Assert.Equal(0u, BinaryPrimitives.ReadUInt32LittleEndian(header[8..]) & 0x00040000u);
                var payload = new byte[BinaryPrimitives.ReadUInt32LittleEndian(header[4..])];
                stream.ReadExactly(payload);
                count++;
                if (TryReadSpeechDelay(payload, out var value))
                {
                    Assert.Null(data);
                    data = value;
                    formId = BinaryPrimitives.ReadUInt32LittleEndian(header[12..]);
                }
            }

            Assert.NotNull(data);
            return (count, formId, data);
        }

        Assert.Fail("The master has no top-level GMST group.");
        return default;
    }

    /// <summary>Reads EDID and DATA subrecords; true when the EDID is exactly fSpeechDelay.</summary>
    private static bool TryReadSpeechDelay(byte[] payload, out byte[] data)
    {
        string? editorId = null;
        data = [];
        for (var offset = 0; offset < payload.Length;)
        {
            var signature = payload.AsSpan(offset, 4);
            var length = BinaryPrimitives.ReadUInt16LittleEndian(payload.AsSpan(offset + 4));
            Assert.False(signature.SequenceEqual("XXXX"u8), "A GMST subrecord unexpectedly needs an XXXX size.");
            var body = payload.AsSpan(offset + 6, length);
            if (signature.SequenceEqual("EDID"u8))
            {
                editorId = Encoding.ASCII.GetString(body.TrimEnd((byte)0));
            }
            else if (signature.SequenceEqual("DATA"u8))
            {
                data = body.ToArray();
            }

            offset += 6 + length;
        }

        return string.Equals(editorId, "fSpeechDelay", StringComparison.Ordinal);
    }
}
