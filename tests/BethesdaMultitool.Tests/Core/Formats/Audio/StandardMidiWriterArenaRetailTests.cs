using System.Security.Cryptography;
using BethesdaMultitool.Core.Formats.Audio;
using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Audio;

/// <summary>
///     Opt-in (<c>RUN_BUCKET_B=1</c>): the XMIDI conversion of all 33 <c>.XMI</c> entries of Arena's
///     <c>GLOBAL.BSA</c> is byte for byte what it was before <see cref="StandardMidiWriter" /> took over the writing.
///     The digests were recorded BEFORE the refactor with a line-for-line Python mirror of the converter as it
///     then stood (the staged package's receipts/scripts/xmi_sha256.py; the Steam install's GLOBAL.BSA and the
///     1994 CD build's give the same 33), and the mirror reproduces the board's corpus figures (24,130 NOTE ONs
///     and 209 tempo events over the 33). DUNGEON1 and DUNGEON5 are the same file.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class StandardMidiWriterArenaRetailTests
{
    private static readonly Dictionary<string, string> Sha256ByEntry = new(StringComparer.OrdinalIgnoreCase)
    {
        ["ARABCITY.XMI"] = "dedb1dbde160bf6d351653541aecdfdf210c5a49c0e4e8ece6955c077222a235",
        ["ARABTOWN.XMI"] = "d196bab664801fb4790340631758bc56e87608c4108d4e9a4f600a16e5f37b69",
        ["ARAB_VLG.XMI"] = "f73ff93be1cd4d7cdf184602b269fb96cd1ab7143f1d62db783e59b1cb0f93f0",
        ["CITY.XMI"] = "59c60b67ee99a269bc48d2f88a31d52912f74979b8311de3f76545c7ad6573fa",
        ["COMBAT.XMI"] = "6ccddfd19175d6f98c19b1bcf9023449bb70c61c608558d2cfd57a23670dbaa2",
        ["CREDITS.XMI"] = "61df694ad36c3c7ab2f3ebd6585e3d6484e1a5e071777dcbd060532540c43496",
        ["DUNGEON1.XMI"] = "62f687f129ed8da08bcbecdcfdec3f1de2a240954350bbf4047aba4ce2824abe",
        ["DUNGEON2.XMI"] = "f135ca8c47873659a9d1dae47c3317c6aa3451b9cda4ffef249ca91787c62177",
        ["DUNGEON3.XMI"] = "5cdd2e82064ba5063403bf1a10966fb03136431348b34533e7a241df6a4d973f",
        ["DUNGEON4.XMI"] = "b31e87a82a46d718bf38f718c84fe9d5cecbdb2c48f2a6c4474a99825b571d01",
        ["DUNGEON5.XMI"] = "62f687f129ed8da08bcbecdcfdec3f1de2a240954350bbf4047aba4ce2824abe",
        ["EQUIPMNT.XMI"] = "77c997b993a356fb818ef38aca7e0eb21147427a6159284dc4901840f2790b7e",
        ["EVIL.XMI"] = "6dc25e64331940a1beb7de6b15cf499f32fcc7e8e07728285ae748499787ae2a",
        ["EVLINTRO.XMI"] = "e0a4635c551709ee21055de516e39717658b20982f3f1bcc8ba3840ed12d182a",
        ["MAGIC_2.XMI"] = "a43fa226d0528efb4fc99a36eb86f324e94668d717c0a5150e652b855c576e14",
        ["NIGHT.XMI"] = "b5cfb493762855ae3b0fded0d5ecf4f798305c5b29be069b6900b337ab405a5a",
        ["OVERCAST.XMI"] = "a3890b3c81e61a4129f3cb20e9e1c54199f6b7c614a7df31a62e6e486bb2c95d",
        ["OVERSNOW.XMI"] = "ce3e5f99bf3dd01c5b59885b749eb218c5bd36fe1ac8f6afae2871e864697769",
        ["PALACE.XMI"] = "5c6afc5aeea2fce9ade1020eaf0a6f5643382323d830fbde11af87e797cb50b3",
        ["PERCNTRO.XMI"] = "efa70c0e10c70792cb1060bd96c38cc35f25bf125a831adf342a4b00e49c84f2",
        ["RAINING.XMI"] = "4921539fd840fa521651098e5727fed2d488d7a82b1361bb7db2ec756584d3dd",
        ["SHEET.XMI"] = "420591b2b56ae94b687bcea6dc5dfbaf4df4e8c88b4a74e2a246a53e6837b71c",
        ["SNEAKING.XMI"] = "2a2ca7c5e4388d492436b261adcdbfea3a28f8d36f810cf941ba018e30555c48",
        ["SNOWING.XMI"] = "17bc1946a929a2b093b56b699adf9ad5c0227b8c515c16b531f010165075d83e",
        ["SQUARE.XMI"] = "33a1a5d1d5e355f9cb16b20ebbb0994285a3c120cffc7733b6e6a650a1319f2d",
        ["SUNNYDAY.XMI"] = "afab840322a160c9654edd34cfc2ecab04756c80e5b3da8dd60cbc85ebd897e8",
        ["SWIMMING.XMI"] = "2d83bdd48f0502441b26fce377d55b36d17da3b00c58d9dec5bb2e7b0335eba0",
        ["TAVERN.XMI"] = "ee262ce2310d8073461b1ed0abc71f1c8ffc14bcc4274ce1902a6d489473f6f7",
        ["TEMPLE.XMI"] = "70009d8c8537f1fe2670764bc5f4528b70b7e1c23686760796cd1b6076187855",
        ["TOWN.XMI"] = "e5dc476e527da0c1ee7006e6388cf045cb1941574fc56678e83102c1120e3683",
        ["VILLAGE.XMI"] = "9ce1a0abc9835c9997004a9191912b5dbad128bed87dfa7f20cfbfc4c641bd28",
        ["VISION.XMI"] = "07d669d86ed0d3e8e2579a55034983f7be44db46460919dc3a97c8be519dd0c8",
        ["WINGAME.XMI"] = "1781cd08d0b2447df1a3fa7dde2266591e8752a22fbfd3bd6e10ff44e83fbd53"
    };

    [Fact]
    public void EveryArenaXmi_ConvertsToTheBytesTheConverterWroteBeforeTheSharedWriter()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.Classics.Arena();
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("Arena"));
        var path = Path.Combine(root, "GLOBAL.BSA");
        Assert.SkipWhen(!File.Exists(path), RealAssetPaths.SkipMessage("Arena GLOBAL.BSA"));

        using var archive = ArchiveReader.Open(path);
        var mismatches = new List<string>();
        var converted = 0;
        foreach (var entry in archive.ListFiles())
        {
            if (!entry.Name.EndsWith(".XMI", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var bytes = archive.ReadFile(entry.FullPath);
            Assert.NotNull(bytes);
            var digest = System.Convert.ToHexStringLower(
                SHA256.HashData(XmidiFile.Parse(bytes, entry.Name).ToStandardMidi()));
            converted++;
            if (!Sha256ByEntry.TryGetValue(entry.Name, out var expected) || expected != digest)
            {
                mismatches.Add($"{entry.Name}: {digest}");
            }
        }

        Assert.Equal(33, converted);
        Assert.Empty(mismatches);
    }
}
