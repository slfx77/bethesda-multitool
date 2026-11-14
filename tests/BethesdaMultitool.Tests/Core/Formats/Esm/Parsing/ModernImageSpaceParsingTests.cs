using System.Buffers.Binary;
using System.Text;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.Parsing;
using BethesdaMultitool.Core.Formats.Esm.Parsing.Handlers;
using BethesdaMultitool.Core.Formats.Esm.Records;
using BethesdaMultitool.Core.Formats.Esm.Runtime;
using BethesdaMultitool.Core.Games;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.Parsing;

public sealed class ModernImageSpaceParsingTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SplitHnam_DecodesSkyrimSemanticsWithoutClassicOrdinalAliases(bool bigEndian)
    {
        var bytes = Floats(bigEndian, 1, 2, 3, 4, 5, 6, 7, 8, 9);
        var hdr = MiscEnvironmentHandler.ReadModernImageSpaceHdr(bytes, bigEndian, BethesdaGame.Skyrim);

        Assert.Equal(ImageSpaceModernFamily.Skyrim, hdr.Family);
        Assert.Equal(2f, hdr.BloomBlurRadius);
        Assert.Equal(3f, hdr.BloomThreshold);
        Assert.Equal(5f, hdr.ReceiveBloomThreshold);
        Assert.Equal(6f, hdr.White);
        Assert.Equal(9f, hdr.EyeAdaptStrength);
        Assert.Null(hdr.TonemapE);
        Assert.Null(hdr.MiddleGray);
    }

    [Theory]
    [InlineData(BethesdaGame.Fallout4, false)]
    [InlineData(BethesdaGame.Fallout4, true)]
    [InlineData(BethesdaGame.Fallout76, false)]
    [InlineData(BethesdaGame.Fallout76, true)]
    public void SplitHnam_DecodesFo4FamilySemantics(BethesdaGame game, bool bigEndian)
    {
        var bytes = Floats(bigEndian, 1, 2, 3, 4, 5, 6, 7, 8, 9);
        var hdr = MiscEnvironmentHandler.ReadModernImageSpaceHdr(bytes, bigEndian, game);

        Assert.Equal(ImageSpaceModernFamily.Fallout4, hdr.Family);
        Assert.Equal(2f, hdr.TonemapE);
        Assert.Equal(5f, hdr.AutoExposureMax);
        Assert.Equal(6f, hdr.AutoExposureMin);
        Assert.Equal(9f, hdr.MiddleGray);
        Assert.Null(hdr.BloomBlurRadius);
        Assert.Null(hdr.White);
    }

    [Theory]
    [InlineData(BethesdaGame.Skyrim, false)]
    [InlineData(BethesdaGame.Skyrim, true)]
    [InlineData(BethesdaGame.Fallout4, false)]
    [InlineData(BethesdaGame.Fallout4, true)]
    public void PackedEnam_PreservesHdrCinematicAndTint(BethesdaGame game, bool bigEndian)
    {
        var packed = MiscEnvironmentHandler.ReadModernImageSpacePackedData(
            Floats(bigEndian, 1, 2, 3, 4, 5, 6, 7, 0.8f, 0.9f, 1.1f, 0.4f, 0.2f, 0.3f, 0.5f),
            bigEndian, game);

        Assert.True(packed.Hdr.IsLegacyPackedEnam);
        Assert.Equal(6f, packed.Hdr.SunlightScale);
        Assert.Equal(7f, packed.Hdr.SkyScale);
        Assert.Equal(0.8f, packed.Cinematic.Saturation);
        Assert.Equal(1.1f, packed.Cinematic.Contrast);
        Assert.Equal(0.4f, packed.Tint.Amount);
        Assert.Equal(0.5f, packed.Tint.Blue);
        if (game == BethesdaGame.Fallout4)
        {
            Assert.Equal(5f, packed.Hdr.AutoExposureMax);
            Assert.Equal(5f, packed.Hdr.AutoExposureMin);
            Assert.Null(packed.Hdr.MiddleGray);
        }
        else
        {
            Assert.Equal(5f, packed.Hdr.ReceiveBloomThreshold);
            Assert.Null(packed.Hdr.White);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Dnam_PreservesMixedFloatByteU16LayoutAndVignette(bool bigEndian)
    {
        var bytes = new byte[24];
        WriteSingle(bytes.AsSpan(0, 4), 1.25f, bigEndian);
        WriteSingle(bytes.AsSpan(4, 4), 2.5f, bigEndian);
        WriteSingle(bytes.AsSpan(8, 4), 3.75f, bigEndian);
        bytes[12] = 0xAA;
        bytes[13] = 0x55;
        if (bigEndian) BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(14, 2), 0x1234);
        else BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(14, 2), 0x1234);
        WriteSingle(bytes.AsSpan(16, 4), 4.5f, bigEndian);
        WriteSingle(bytes.AsSpan(20, 4), 5.5f, bigEndian);

        var dof = MiscEnvironmentHandler.ReadModernImageSpaceDepthOfField(bytes, bigEndian);

        Assert.Equal(1.25f, dof.Strength);
        Assert.Equal(0xAA, dof.Unused0);
        Assert.Equal(0x55, dof.Unused1);
        Assert.Equal(0x1234, dof.SkyBlurRadius);
        Assert.Equal(4.5f, dof.VignetteRadius);
        Assert.Equal(5.5f, dof.VignetteStrength);
        Assert.Equal(bytes, dof.RawData);
    }

    /// <summary>
    ///     Test 15. The Fallout 76 sky-light reader takes floats 6 and 7 (bytes 24 and 28) from 32 bytes and float 11
    ///     (byte 44) from 48 bytes, and returns null below 32 bytes without throwing.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ReadFallout76SkyLighting_ReadsFloats6_7_And11(bool bigEndian)
    {
        // Catches the packed layout's offsets (floats 5 and 6 at bytes 20 and 24 would read 6 and 300 here), an endian
        // slip, float 11 read below 48 bytes (throws at 44 and 36 bytes), and a missing 32-byte guard (throws at 31 and
        // 28 bytes).
        foreach (var length in new[] { 48, 52, 68 })
        {
            var sky = MiscEnvironmentHandler.ReadFallout76SkyLighting(
                HdrBlock(bigEndian, length, 1f, (6, 300f), (7, 100f), (11, 3.4f)), bigEndian);
            AssertSkyLighting(sky, 300f, 100f, 3.4f);
        }

        foreach (var length in new[] { 44, 36, 32 })
        {
            var sky = MiscEnvironmentHandler.ReadFallout76SkyLighting(
                HdrBlock(bigEndian, length, 1f, (6, 300f), (7, 100f), (11, 3.4f)), bigEndian);
            AssertSkyLighting(sky, 300f, 100f, null);
        }

        foreach (var length in new[] { 31, 28 })
        {
            Assert.Null(MiscEnvironmentHandler.ReadFallout76SkyLighting(
                HdrBlock(bigEndian, length, 1f, (6, 300f), (7, 100f)), bigEndian));
        }
    }

    /// <summary>
    ///     Test 16a (conditions 1 and 2). A Fallout 76 68-byte ENAM reaches the Fallout 76 arm, not the generic packed
    ///     arm: the sky-light floats are read and ModernHdr is null, the intended removal (at HEAD this record yields a
    ///     packed Fallout 4 ModernHdr with SunlightScale 4.5). CNAM and TNAM keep the cinematic and the tint in either
    ///     subrecord order.
    /// </summary>
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void ParseImageSpaces_Fallout76Enam_ReadsSkyLightingAndNoLongerYieldsPackedModernHdr(
        bool bigEndian, bool cinematicAndTintFirst)
    {
        // Catches the Fallout 76 arm placed after the packed arm (ModernHdr non-null with SunlightScale 4.5, sky
        // lighting null) and a removal that also drops the cinematic or the tint.
        var enam = ("ENAM", HdrBlock(bigEndian, 68, 1f, (5, 4.5f), (6, 200f), (7, 150f), (11, 0.8f)));
        var cnam = ("CNAM", Floats(bigEndian, 0.9f, 1.1f, 1.2f));
        var tnam = ("TNAM", Floats(bigEndian, 0.3f, 0.4f, 0.5f, 0.6f));

        var record = cinematicAndTintFirst
            ? ParseImageSpace(BethesdaGame.Fallout76, bigEndian, cnam, tnam, enam)
            : ParseImageSpace(BethesdaGame.Fallout76, bigEndian, enam, cnam, tnam);

        AssertSkyLighting(record.Fallout76SkyLighting, 200f, 150f, 0.8f);
        Assert.Null(record.ModernHdr);
        Assert.NotNull(record.Cinematic);
        Assert.Equal(0.9f, record.Cinematic.Saturation);
        Assert.Equal(1.1f, record.Cinematic.Brightness);
        Assert.Equal(1.2f, record.Cinematic.Contrast);
        Assert.NotNull(record.Tint);
        Assert.Equal(0.3f, record.Tint.Amount);
        Assert.Equal(0.6f, record.Tint.Blue);
    }

    /// <summary>
    ///     Test 16b. Fallout 76's 48-, 52- and 56-byte ENAM reach the Fallout 76 arm too: the sky-light floats are read,
    ///     float 11 at byte 44 included, and ModernHdr stays null. A 40-byte ENAM (no float 11) reaches it as well. The
    ///     retail file holds only 48, 52 and 68 bytes; the 56 and 40 are plugin lengths, the arm's "every length".
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ParseImageSpaces_Fallout76ShortEnamLayouts(bool bigEndian)
    {
        // Catches a Fallout 76 arm gated on length: >= 56 or == 68 leaves the 48- and 52-byte records without sky
        // lighting; a gate on the retail lengths (48 or 52 or 68) sends the 56-byte ENAM on to the generic packed arm
        // (ModernHdr non-null, sky lighting null); a >= 48 gate drops the 40-byte ENAM (sky lighting null).
        foreach (var length in new[] { 48, 52, 56 })
        {
            var record = ParseImageSpace(BethesdaGame.Fallout76, bigEndian,
                ("ENAM", HdrBlock(bigEndian, length, 1f, (6, 200f), (7, 150f), (11, 0.8f))));

            AssertSkyLighting(record.Fallout76SkyLighting, 200f, 150f, 0.8f);
            Assert.Null(record.ModernHdr);
        }

        var forty = ParseImageSpace(BethesdaGame.Fallout76, bigEndian,
            ("ENAM", HdrBlock(bigEndian, 40, 1f, (6, 200f), (7, 150f))));
        AssertSkyLighting(forty.Fallout76SkyLighting, 200f, 150f, null);
        Assert.Null(forty.ModernHdr);
    }

    /// <summary>
    ///     Test 16c. FNAM, GNAM and HNAM supply floats 6 and 7 when a Fallout 76 record has no ENAM (Inferred from the
    ///     schema; the game's loader is unread); HNAM keeps its ModernHdr; an ENAM wins over each of them in either
    ///     subrecord order (BMT's order), and an ENAM too short to read keeps their values.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ParseImageSpaces_Fallout76AlternativeHdrBlocks(bool bigEndian)
    {
        // Catches a missing FNAM or GNAM arm (null sky lighting), the HNAM line missing or replacing the ModernHdr
        // read, an FNAM, GNAM or HNAM read that overwrites the ENAM's values (the ENAM-first orders), and an ENAM arm
        // that only fills an empty value (the ENAM-last orders). The FNAM-then-short-ENAM case catches an ENAM arm
        // that assigns the reader's result without `?? fallout76SkyLighting`: the 31-byte ENAM reads null and would
        // discard the FNAM's floats.
        var fnam = ("FNAM", HdrBlock(bigEndian, 44, 1f));
        var gnam = ("GNAM", HdrBlock(bigEndian, 36, 1f, (6, 5f), (7, 2.5f)));
        var hnam = ("HNAM", HdrBlock(bigEndian, 36, 1f, (6, 2f), (7, 3f)));
        var enam = ("ENAM", HdrBlock(bigEndian, 52, 1f, (6, 200f), (7, 150f), (11, 0.8f)));

        var fnamOnly = ParseImageSpace(BethesdaGame.Fallout76, bigEndian, fnam);
        AssertSkyLighting(fnamOnly.Fallout76SkyLighting, 7f, 8f, null);
        Assert.Null(fnamOnly.ModernHdr);

        var gnamOnly = ParseImageSpace(BethesdaGame.Fallout76, bigEndian, gnam);
        AssertSkyLighting(gnamOnly.Fallout76SkyLighting, 5f, 2.5f, null);
        Assert.Null(gnamOnly.ModernHdr);

        var gnam44Only = ParseImageSpace(BethesdaGame.Fallout76, bigEndian,
            ("GNAM", HdrBlock(bigEndian, 44, 1f, (6, 400f), (7, 20000f))));
        AssertSkyLighting(gnam44Only.Fallout76SkyLighting, 400f, 20000f, null);

        var hnamOnly = ParseImageSpace(BethesdaGame.Fallout76, bigEndian, hnam);
        AssertSkyLighting(hnamOnly.Fallout76SkyLighting, 2f, 3f, null);
        Assert.NotNull(hnamOnly.ModernHdr);
        Assert.Equal(ImageSpaceModernFamily.Fallout4, hnamOnly.ModernHdr.Family);
        Assert.False(hnamOnly.ModernHdr.IsLegacyPackedEnam);
        Assert.Equal(2f, hnamOnly.ModernHdr.SunlightScale);
        Assert.Equal(3f, hnamOnly.ModernHdr.SkyScale);

        // A short ENAM (31 bytes, below the reader's 32) after an FNAM keeps the FNAM's floats 6 and 7 (7, 8; 44 bytes
        // hold no float 11).
        var fnamThenShortEnam = ParseImageSpace(BethesdaGame.Fallout76, bigEndian,
            fnam, ("ENAM", HdrBlock(bigEndian, 31, 1f)));
        AssertSkyLighting(fnamThenShortEnam.Fallout76SkyLighting, 7f, 8f, null);
        Assert.Null(fnamThenShortEnam.ModernHdr);

        foreach (var other in new[] { fnam, gnam, hnam })
        {
            var enamFirst = ParseImageSpace(BethesdaGame.Fallout76, bigEndian, enam, other);
            AssertSkyLighting(enamFirst.Fallout76SkyLighting, 200f, 150f, 0.8f);

            var enamLast = ParseImageSpace(BethesdaGame.Fallout76, bigEndian, other, enam);
            AssertSkyLighting(enamLast.Fallout76SkyLighting, 200f, 150f, 0.8f);
        }
    }

    /// <summary>
    ///     Test 16d (condition 2). Fallout 4 and Skyrim parse a 56-byte ENAM through the generic packed arm exactly as
    ///     before, a split HNAM still wins over it in either order, and their FNAM and GNAM stay unread.
    /// </summary>
    [Theory]
    [InlineData(BethesdaGame.Fallout4, false)]
    [InlineData(BethesdaGame.Fallout4, true)]
    [InlineData(BethesdaGame.Skyrim, false)]
    [InlineData(BethesdaGame.Skyrim, true)]
    public void ParseImageSpaces_Fallout4AndSkyrimEnamUnchanged(BethesdaGame game, bool bigEndian)
    {
        // Catches a game gate that leaks the new arms or reader to Fallout 4 or Skyrim (ModernHdr null or sky lighting
        // non-null), an endian slip, and an ENAM that overwrites the split HNAM.
        var family = game == BethesdaGame.Fallout4 ? ImageSpaceModernFamily.Fallout4 : ImageSpaceModernFamily.Skyrim;
        var enam = ("ENAM", HdrBlock(bigEndian, 56, 1f));
        var hnam = ("HNAM", HdrBlock(bigEndian, 36, 101f));

        var packed = ParseImageSpace(game, bigEndian, enam);
        Assert.NotNull(packed.ModernHdr);
        Assert.Equal(family, packed.ModernHdr.Family);
        Assert.True(packed.ModernHdr.IsLegacyPackedEnam);
        Assert.Equal(6f, packed.ModernHdr.SunlightScale);
        Assert.Equal(7f, packed.ModernHdr.SkyScale);
        Assert.NotNull(packed.Cinematic);
        Assert.Equal(8f, packed.Cinematic.Saturation);
        Assert.NotNull(packed.Tint);
        Assert.Equal(11f, packed.Tint.Amount);
        Assert.Null(packed.Fallout76SkyLighting);

        foreach (var split in new[]
                 {
                     ParseImageSpace(game, bigEndian, enam, hnam),
                     ParseImageSpace(game, bigEndian, hnam, enam)
                 })
        {
            Assert.NotNull(split.ModernHdr);
            Assert.Equal(family, split.ModernHdr.Family);
            Assert.False(split.ModernHdr.IsLegacyPackedEnam);
            Assert.Equal(107f, split.ModernHdr.SunlightScale);
            Assert.Equal(108f, split.ModernHdr.SkyScale);
            Assert.NotNull(split.Cinematic);
            Assert.Equal(8f, split.Cinematic.Saturation);
            Assert.NotNull(split.Tint);
            Assert.Equal(11f, split.Tint.Amount);
            Assert.Null(split.Fallout76SkyLighting);
        }

        foreach (var alternative in new[]
                 {
                     ("FNAM", HdrBlock(bigEndian, 44, 1f)),
                     ("GNAM", HdrBlock(bigEndian, 36, 1f))
                 })
        {
            var ignored = ParseImageSpace(game, bigEndian, alternative);
            Assert.Null(ignored.Fallout76SkyLighting);
            Assert.Null(ignored.ModernHdr);
        }
    }

    /// <summary>
    ///     Test 16e (condition 2). Payloads one byte or more below each arm's size read nothing and do not throw; the
    ///     parsed EDID shows the record body was read.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ParseImageSpaces_ShortPayloadsReadNothingAndDoNotThrow(bool bigEndian)
    {
        // Catches a new arm or reader that throws below its size (the packed, HNAM and DNAM readers throw below 56, 36
        // and 16 bytes) and a guard that drifted (any value read from these payloads).
        var fallout4 = ParseImageSpace(BethesdaGame.Fallout4, bigEndian,
            ("ENAM", HdrBlock(bigEndian, 55, 1f)),
            ("HNAM", HdrBlock(bigEndian, 35, 1f)),
            ("CNAM", HdrBlock(bigEndian, 11, 1f)),
            ("TNAM", HdrBlock(bigEndian, 15, 1f)));
        Assert.Null(fallout4.ModernHdr);
        Assert.Null(fallout4.Hdr);
        Assert.Null(fallout4.Cinematic);
        Assert.Null(fallout4.Tint);
        Assert.Null(fallout4.Fallout76SkyLighting);

        var fallout76 = ParseImageSpace(BethesdaGame.Fallout76, bigEndian,
            ("ENAM", HdrBlock(bigEndian, 31, 1f)),
            ("FNAM", HdrBlock(bigEndian, 31, 1f)),
            ("GNAM", HdrBlock(bigEndian, 31, 1f)),
            ("HNAM", HdrBlock(bigEndian, 35, 1f)));
        Assert.Null(fallout76.Fallout76SkyLighting);
        Assert.Null(fallout76.ModernHdr);
        Assert.Null(fallout76.Cinematic);
        Assert.Null(fallout76.Tint);
    }

    /// <summary>
    ///     Parses one IMGS record through <c>MiscEnvironmentHandler.ParseImageSpaces</c>: a 24-byte header, an
    ///     EDID, then <paramref name="subrecords" /> in order. The EDID check proves the body was read (an unreadable
    ///     record returns early with every field null, which would pass a null assertion).
    /// </summary>
    private static ImageSpaceRecord ParseImageSpace(
        BethesdaGame game,
        bool bigEndian,
        params (string Signature, byte[] Data)[] subrecords)
    {
        const string editorId = "ImageSpaceTest";
        var body = BuildSubrecords(bigEndian,
            [("EDID", Encoding.ASCII.GetBytes(editorId + "\0")), .. subrecords]);
        const int headerSize = 24;
        var file = new byte[headerSize + body.Length];
        body.CopyTo(file, headerSize);

        var detected = new DetectedMainRecord(
            "IMGS", (uint)body.Length, 0, 0x0100_1234, 0, bigEndian)
        {
            HeaderSize = headerSize
        };
        var scan = new EsmRecordScanResult
        {
            Game = game,
            MainRecords = [detected]
        };
        var context = new RecordParserContext(
            scan,
            null,
            new ByteArrayMemoryAccessor(file),
            file.Length,
            null);

        var record = Assert.Single(new MiscEnvironmentHandler(context).ParseImageSpaces());
        Assert.Equal(editorId, record.EditorId);
        return record;
    }

    private static byte[] BuildSubrecords(bool bigEndian, (string Signature, byte[] Data)[] subrecords)
    {
        var result = new List<byte>();
        foreach (var (signature, data) in subrecords)
        {
            var signatureBytes = Encoding.ASCII.GetBytes(signature);
            if (bigEndian)
            {
                Array.Reverse(signatureBytes);
            }

            result.AddRange(signatureBytes);
            var length = new byte[sizeof(ushort)];
            if (bigEndian)
            {
                BinaryPrimitives.WriteUInt16BigEndian(length, checked((ushort)data.Length));
            }
            else
            {
                BinaryPrimitives.WriteUInt16LittleEndian(length, checked((ushort)data.Length));
            }

            result.AddRange(length);
            result.AddRange(data);
        }

        return [.. result];
    }

    /// <summary>
    ///     An HDR block of <paramref name="length" /> bytes: float i (byte 4 i) holds <paramref name="first" /> + i
    ///     unless overridden, for every float that fits whole; the remaining bytes are zero. Overrides past the end are
    ///     dropped.
    /// </summary>
    private static byte[] HdrBlock(bool bigEndian, int length, float first, params (int Index, float Value)[] overrides)
    {
        var bytes = new byte[length];
        for (var index = 0; (index + 1) * sizeof(float) <= length; index++)
        {
            var value = first + index;
            foreach (var (overrideIndex, overrideValue) in overrides)
            {
                if (overrideIndex == index)
                {
                    value = overrideValue;
                }
            }

            WriteSingle(bytes.AsSpan(index * sizeof(float), sizeof(float)), value, bigEndian);
        }

        return bytes;
    }

    private static void AssertSkyLighting(
        ImageSpaceSkyLighting? actual, float sunlightScale, float skyScale, float? skyEmittanceScale)
    {
        Assert.NotNull(actual);
        Assert.Equal(sunlightScale, actual.SunlightScale);
        Assert.Equal(skyScale, actual.SkyScale);
        Assert.Equal(skyEmittanceScale, actual.SkyEmittanceScale);
    }

    private static byte[] Floats(bool bigEndian, params float[] values)
    {
        var result = new byte[values.Length * 4];
        for (var i = 0; i < values.Length; i++)
            WriteSingle(result.AsSpan(i * 4, 4), values[i], bigEndian);
        return result;
    }

    private static void WriteSingle(Span<byte> target, float value, bool bigEndian)
    {
        if (bigEndian) BinaryPrimitives.WriteSingleBigEndian(target, value);
        else BinaryPrimitives.WriteSingleLittleEndian(target, value);
    }
}