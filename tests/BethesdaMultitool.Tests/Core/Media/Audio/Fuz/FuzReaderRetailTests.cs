using System.Buffers.Binary;
using System.Security.Cryptography;
using BethesdaMultitool.Core.Formats.Bsa.Extraction;
using BethesdaMultitool.Core.Media.Audio.Fuz;
using BethesdaMultitool.Core.Media.Audio.Lip;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Media.Audio.Fuz;

/// <summary>
///     The retail Skyrim and Skyrim Special Edition voice archives against an independent Python layout scan
///     (TestOutput/phasef-speech-rig-20261005/scripts/fuz_layout_scan.py, receipt receipts/fuz-scan-skyrim-all.json,
///     2026-10-05). Members are pinned by their own SHA-256, never by the archive's hash; the two editions ship the same
///     paths with different bytes, so each edition carries its own rows.
/// </summary>
[Trait("Category", TestCategories.BucketB)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class FuzReaderRetailTests
{
    private const string Legendary = "Skyrim";
    private const string LegendaryVoices = @"Data\Skyrim - Voices.bsa";
    private const string Special = "Skyrim Special Edition";
    private const string SpecialVoices = @"Data\Skyrim - Voices_en0.bsa";
    private const string EmptySha256 = "e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855";

    /// <summary>Requires the repository's explicit real-asset test opt-in.</summary>
    public FuzReaderRetailTests() => BucketBTestGuard.SkipUnlessEnabled();

    /// <summary>Checks one already pinned original Skyrim line against a literal independent byte/grid witness.</summary>
    /// <remarks>
    ///     TESV.exe/map SHA 311e7173/fed7f0b9: LoadFromStream 004BB7C0, Scatter 004BBB20 and indexed channel
    ///     names 0064B2E0/0064B310. A read-only Python byte expansion measured 17964 bytes (12 + 136*132),
    ///     SHA 0b661f1fd6f848f5b94bb02eeec6a9eb52a273cbb5f5bfae7277aa75636c7c4f.
    ///     This checks source decoding only, not SSE engine parity, actor morph mapping or audio synchronization.
    /// </remarks>
    [Fact]
    public void OriginalSkyrimLipMatchesIndependentGridWitness()
    {
        var archive = RealAssetPaths.SteamGameFile(Legendary, LegendaryVoices,
            @"Sample\Builds\The Elder Scrolls V - Skyrim (2026-6-16, Steam - Final)\Data\Skyrim - Voices.bsa");
        Assert.SkipUnless(archive is not null, RealAssetPaths.SkipMessage("Original Skyrim - Voices.bsa"));
        byte[] original;
        using (var extractor = new BsaExtractor(archive))
        {
            var entry = extractor.Archive.FindFile(
                @"sound\voice\skyrim.esm\malecommoneraccented\dgintimidatequest__0003ff66_1.fuz");
            Assert.NotNull(entry);
            original = extractor.ExtractFile(entry);
        }
        Assert.Equal(26080, original.Length);
        Assert.Equal("704cdd1ce8c86e621d41772ba2cfda3019c620ec55177df52046c42360e471ba",
            Convert.ToHexStringLower(SHA256.HashData(original)));
        var container = FuzReader.Read(original, TestContext.Current.CancellationToken);
        Assert.Equal(5140, container.LipLength);
        Assert.Equal("49420e013ca9c56a43b0880892cc1e05ccd3b5e8a9f4ccabec73f36740a368fa",
            Convert.ToHexStringLower(SHA256.HashData(container.Lip.Span)));
        var timeline = LipDecoder.Decode(container.Lip.Span, TestContext.Current.CancellationToken);
        Assert.Equal(13u, timeline.Flags);
        Assert.Equal(17980u, timeline.DeclaredSize);
        Assert.Equal(5140, timeline.EncodedSize);
        Assert.Equal(136, timeline.FrameCount);
        Assert.Equal(-4, timeline.StartingFrame);
        Assert.Equal(0x3977C773, BitConverter.SingleToInt32Bits(timeline.GetValue(0, 0)));
        Assert.Equal(0x39F7C773, BitConverter.SingleToInt32Bits(timeline.GetValue(0, 5)));
        Assert.Equal(0x39D1D8C6, BitConverter.SingleToInt32Bits(timeline.GetValue(0, 8)));
        Assert.Equal(4.5, timeline.GetRelativeTimeSeconds(135));
        var nonzero = 0;
        for (var row = 0; row < timeline.FrameCount; row++)
        {
            foreach (var track in LipTimeline.Tracks)
            {
                if (timeline.GetValue(row, track.Index) != 0f)
                {
                    nonzero++;
                }
            }
        }
        Assert.Equal(804, nonzero);
    }

    /// <summary>
    ///     Each sampled member splits into the LIP and audio byte ranges the scan hashed. The rows are every member the
    ///     scan sampled from the two main voice archives (the receipt's archives[].samples, in its order): in each archive
    ///     the first three members in archive order and the first stereo member (Namira's line, an empty LIP), plus the
    ///     members the scan was asked for by name, which are dgintimidatequest_0003ff66 (Skyrim - Voices.bsa's first
    ///     member, which Voices_en0 re-ships at the same size with different bytes), the largest LIP payload (32,199 bytes)
    ///     and the smallest member (1,558 bytes with an empty LIP, byte-identical in both editions). A non-empty LIP payload
    ///     opens with the little-endian word 1, as every non-empty retail payload does, so an off-by-four boundary would fail
    ///     that check as well as the hashes.
    /// </summary>
    [Theory]
    [InlineData(Legendary, LegendaryVoices,
        @"sound\voice\skyrim.esm\malecommoneraccented\dgintimidatequest__0003ff66_1.fuz", 26080,
        "704cdd1ce8c86e621d41772ba2cfda3019c620ec55177df52046c42360e471ba", 5140,
        "49420e013ca9c56a43b0880892cc1e05ccd3b5e8a9f4ccabec73f36740a368fa",
        "0ac51938f883fcafe4bbf443ce21b6d21c6d97ceec48f2c906cdefed03d52dba")]
    [InlineData(Legendary, LegendaryVoices,
        @"sound\voice\skyrim.esm\malecommoneraccented\dgintimidatequest__0003ff67_1.fuz", 34118,
        "806bfd851b36e770fcf27e6a5568a2473c06c15e26cf4cfa5813bac1420af68a", 7214,
        "9ca8f8c51eb1534c9d8a5ac7adb584094f43e8dfc627fbf339582ed712315229",
        "b1c5b220abd3576c3e536f1624a7eda71bfa8024b9a91dbe61dfec305dd21873")]
    [InlineData(Legendary, LegendaryVoices,
        @"sound\voice\skyrim.esm\malecommoneraccented\dialoguecarriagesystem__000da590_1.fuz", 27038,
        "7666ffd9a9dd7b581b4ffeef246a67f57ea3e2c71566f584dcf05d87f8d3a265", 6098,
        "7d83e76ca980c1daaec51e44501db3106440c07f07fccfbbedc9d90f1839776b",
        "dfa0bfb57c75d3f34328eb8ecea21f5b7efa8cd815dfc6c25b66e1a77639d153")]
    [InlineData(Legendary, LegendaryVoices,
        @"sound\voice\skyrim.esm\femaleuniquenamira\da11_da11voiceofnamirabloc_00089423_1.fuz", 78984,
        "7c50bc27845bf1a3b28ce6d467f69deb3809946c7111fe8e37f5a0648a409e30", 0, EmptySha256,
        "2651520631088376a2f199861bc133a961b5068cd729717ad53c9bae0de94c44")]
    [InlineData(Legendary, LegendaryVoices,
        @"sound\voice\skyrim.esm\femaleargonian\dialoguegeneric__0006aea9_1.fuz", 57613,
        "cb3c5e8572fa2e8cb6d63aa5cbd0138af3175e2cb92f1a5a451d5b313982d02a", 32199,
        "05b3d89e843bfc6bcedf530386f92cea2e5884556bd285d3551f282c3af9d2ab",
        "a65a24e7814b5d3f4176207f37a4de1f9eb3e2db268df688faf0bb4b03a1b988")]
    [InlineData(Legendary, LegendaryVoices,
        @"sound\voice\skyrim.esm\crdogvoice\dialoguefollower__000d8db4_1.fuz", 1558,
        "af88f17d92d7208b78f9a6a48c818976f3aeec18e36496743042e2258e80c600", 0, EmptySha256,
        "b53b079d1977ec500cf7f81767e96a6ef7972342f676d0b43051d64558f0b4f2")]
    [InlineData(Special, SpecialVoices,
        @"sound\voice\dawnguard.esm\femalekhajiit\voicepowers_shout03_0000c6fc_1.fuz", 11978,
        "9dfae2fa529f3ca217df120a693936c0eb3ff008083fa8bf8d2d96e73305e91c", 1474,
        "e311138b7db3e7fb3a77ba94a96d2ec872db6f0981af381c158ef5bac47c091e",
        "a4b612135d47d12c92858c0fbbf0e7f57309a0b949956649136fecb91ee057cc")]
    [InlineData(Special, SpecialVoices,
        @"sound\voice\dawnguard.esm\femalekhajiit\voicepowers_shout01b_0000c6fa_1.fuz", 4857,
        "30fd170ab4f07a97294930d71eb522f98d202dabc3b36e83c62d125e4515bbb8", 317,
        "3f0b128d5dbfc92b01583c66fec510cdc0f38f556eeb5a2086f3450522a1c91f",
        "fd940b2dc838821949344003db117b12e59dcf829bb1998e41fbcb4910090bed")]
    [InlineData(Special, SpecialVoices,
        @"sound\voice\dawnguard.esm\femalekhajiit\voicepowers_shout02_00014ca9_1.fuz", 10757,
        "3b756c2ced110501f5355092ab6946b3b373ace498d530fca0a1aa9242afb920", 253,
        "7ada06975f791d6e6e2f023b2bb08cc9ec180571b18ef9a50e79b25c1535c551",
        "46293bacea8820070f53a8648371b34a1131a9cc506cc152d36be0d587c8b269")]
    [InlineData(Special, SpecialVoices,
        @"sound\voice\skyrim.esm\malecommoneraccented\dgintimidatequest__0003ff66_1.fuz", 26080,
        "78575743f077761edaf9cb933b49f97443d7d68afeb0389366c7f0cd424a677e", 5140,
        "49420e013ca9c56a43b0880892cc1e05ccd3b5e8a9f4ccabec73f36740a368fa",
        "e8663313a977ef876cf1584e511e8bd38fe73aedce78890e423c414b502ce453")]
    [InlineData(Special, SpecialVoices,
        @"sound\voice\skyrim.esm\femaleuniquenamira\da11_da11voiceofnamirabloc_00089423_1.fuz", 78984,
        "65106b50725e81c317f77e71ef64aded020cdf043eaaa1495c60a528eb4d6179", 0, EmptySha256,
        "6d320b1ab37e837bc1edb9af35309fbb2cd6ec3c100c657cac8c409aefee7558")]
    [InlineData(Special, SpecialVoices,
        @"sound\voice\skyrim.esm\femaleargonian\dialoguegeneric__0006aea9_1.fuz", 57613,
        "4defe3e675e8f4f0d2e37c6105f9af517e93a66ac08640178516dd28788f2ec4", 32199,
        "05b3d89e843bfc6bcedf530386f92cea2e5884556bd285d3551f282c3af9d2ab",
        "5e505d855163897631d5145bf25ccb3b8ed0214255fdc090f67b58bf40ef482f")]
    [InlineData(Special, SpecialVoices,
        @"sound\voice\skyrim.esm\crdogvoice\dialoguefollower__000d8db4_1.fuz", 1558,
        "af88f17d92d7208b78f9a6a48c818976f3aeec18e36496743042e2258e80c600", 0, EmptySha256,
        "b53b079d1977ec500cf7f81767e96a6ef7972342f676d0b43051d64558f0b4f2")]
    public void SampledMemberSplitsWhereTheIndependentScanDid(string game, string archivePath, string member,
        int bytes, string sha256, int lipLength, string lipSha256, string audioSha256)
    {
        var archive = RealAssetPaths.SteamGameFile(game, archivePath);
        Assert.SkipUnless(archive is not null, RealAssetPaths.SkipMessage($"{game} {archivePath}"));
        using var extractor = new BsaExtractor(archive);
        var record = extractor.Archive.FindFile(member);
        Assert.NotNull(record);
        var source = extractor.ExtractFile(record);
        Assert.Equal(bytes, source.Length);

        var document = FuzReader.Read(source, TestContext.Current.CancellationToken);

        Assert.Equal(sha256.ToUpperInvariant(), document.SourceHash);
        Assert.Equal(lipLength, document.LipLength);
        Assert.Equal(lipSha256, Convert.ToHexStringLower(SHA256.HashData(document.Lip.Span)));
        Assert.Equal(12 + lipLength, document.AudioOffset);
        Assert.Equal(bytes - 12 - lipLength, document.AudioLength);
        Assert.Equal(audioSha256, Convert.ToHexStringLower(SHA256.HashData(document.Audio.Span)));
        Assert.Equal("XWMA", document.AudioFormType);
        if (lipLength > 0)
        {
            Assert.Equal(1u, BinaryPrimitives.ReadUInt32LittleEndian(document.Lip.Span));
        }
    }

    /// <summary>
    ///     Every FUZ member of the main voice archive reads, with the scan's census: all XWMA, the documented count of
    ///     empty LIP payloads, and every non-empty payload opening with the word 1. Control: the scan found a RIFF at
    ///     byte 12 on exactly the empty-LIP members (and at L or 8 + L on none), so a reader that ignored the declared
    ///     length would fail every other member; the per-member opening word additionally fixes the LIP start.
    /// </summary>
    [Theory]
    [InlineData(Legendary, LegendaryVoices, 61211, 1068)]
    [InlineData(Special, SpecialVoices, 75408, 1338)]
    public void EveryVoiceMemberReadsWithTheScannedCensus(string game, string archivePath, int members, int emptyLips)
    {
        var archive = RealAssetPaths.SteamGameFile(game, archivePath);
        Assert.SkipUnless(archive is not null, RealAssetPaths.SkipMessage($"{game} {archivePath}"));
        using var extractor = new BsaExtractor(archive);
        var read = 0;
        var empty = 0;
        var openWithOne = 0;
        var xwma = 0;
        foreach (var record in extractor.Archive.AllFiles)
        {
            TestContext.Current.CancellationToken.ThrowIfCancellationRequested();
            Assert.EndsWith(".fuz", record.FullPath, StringComparison.OrdinalIgnoreCase);
            var document = FuzReader.Read(extractor.ExtractFile(record), TestContext.Current.CancellationToken);
            read++;
            if (!document.HasLip)
            {
                empty++;
            }
            else if (document.LipLength >= 4 && BinaryPrimitives.ReadUInt32LittleEndian(document.Lip.Span) == 1u)
            {
                openWithOne++;
            }

            if (document.AudioFormType == "XWMA")
            {
                xwma++;
            }
        }

        Assert.Equal(members, read);
        Assert.Equal(emptyLips, empty);
        Assert.Equal(members - emptyLips, openWithOne);
        Assert.Equal(members, xwma);
    }
}
