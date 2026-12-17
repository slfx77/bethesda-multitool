using System.Buffers.Binary;
using System.Security.Cryptography;
using BethesdaMultitool.Core.Formats.Audio;
using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Media.Music;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Audio;

/// <summary>
///     Opt-in: 67 Arena files, once through and two/three passes for the 55 repeating songs (177 cases).
///     Channel digests are the 2026-10-16 survey receipt after exact comparison to the independent verifier's
///     driver predictor, itself matched against emulated GENMIDI.ADV. They are not hashes of this C# output.
///     The digest covers every emitted channel message in order: int64 little-endian tick, then message bytes.
///     Provenance: TestOutput/arena-xmidi-playback-20261016/scratch/out/channel_digests.json and survey.py;
///     binding driver evidence: TestOutput/arena-xmidi-loop-re-20261016-verify/VERDICT.txt.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class StandardMidiWriterArenaRetailTests
{
    private static readonly (string Name, int Passes, int Messages, long End, string Digest)[] Predictions =
    [
        ("ARABCITY.XFM", 1, 154, 396, "bb434775a8c80cfde3bed91051326595ecae4bda75ea05fd8549740e784fda38"),
        ("ARABCITY.XMI", 1, 164, 396, "7352eb68bc5eb954a46bbe108e06d65911d50f257535f9e9a6463d059be40067"),
        ("ARABTOWN.XFM", 1, 176, 489, "e807fe6a22a83d31e21f25e97c3636b88d5fe415a886374479981fc28debfd17"),
        ("ARABTOWN.XMI", 1, 184, 489, "ffe89c27668ba98927efb90fb3313263627d4192a8f0daddecf3d5135437ec05"),
        ("ARAB_VLG.XFM", 1, 66, 253, "7d5f625b321bf37a6b48ca26829b8889d111eb835e6511fcb0556edbad6e8aa8"),
        ("ARAB_VLG.XMI", 1, 70, 253, "cdf0ba3ef70ffdbc8a083dca38eb9f9a3a8cc36bb683a9780f023a471420a183"),
        ("CITY.XFM", 1, 353, 707, "a2129b7169e4d306e9c8826b5cc4c2b3bed391269b9721e81a9aa3e40e62b247"),
        ("CITY.XMI", 1, 353, 707, "47c6668a2e3c532cb24f2696244afc335fd2755d4f3ee16bf80fe4b32213dc79"),
        ("COMBAT.XFM", 1, 1525, 7234, "6f924d9f3a53afa0eb07352b19ef1f5b04aa723d9f63d9c8480b9814d67f2c8a"),
        ("COMBAT.XFM", 2, 2984, 14454, "b50aded8c0faffde3ed84450463b4548ee7b6eaea1aaaa4259cc59ec1507ae4d"),
        ("COMBAT.XFM", 3, 4443, 21674, "ab5a8a22a04f7b7db9fee4092ecb6fc63ade5d31d7817f3270e3fafdfb04da33"),
        ("COMBAT.XMI", 1, 1619, 7234, "2552aad77c0e39a33d7ee0415169a711a7b06608ad0f09ce4c55609bfe487426"),
        ("COMBAT.XMI", 2, 3154, 14454, "f710ee679216cdc15ef9c29e472f0e0657a93bd357d219f90c459b80c9b39870"),
        ("COMBAT.XMI", 3, 4689, 21674, "c7b3a91ec172700060d49c9169b8360da5480a67343beb63ba27ee43ee55ba6d"),
        ("CREDITS.XFM", 1, 3184, 7446, "a8bff68561f1b92284ae5538b5b2eccf4986b17a278d179b60ecea469a57fb87"),
        ("CREDITS.XFM", 2, 6299, 14864, "afa17563625a04da6cc08af27f78909aafc11b2a7f7667bcd209d1a27fa431e4"),
        ("CREDITS.XFM", 3, 9414, 22282, "f9ef9a4741c09e1032b76d971ac99f798e272510dcb9a6e83f5da0d2b68ff64f"),
        ("CREDITS.XMI", 1, 3285, 7446, "2aa757bf3f76dbb6f26cc4ecd72debae82025ff37d632c2f186fb1d7fa6ba048"),
        ("CREDITS.XMI", 2, 6475, 14864, "f023e2d15d61df0f0974580d67823540d99a9085f06370afd6f08868e4093330"),
        ("CREDITS.XMI", 3, 9665, 22282, "c766a274986828bfaebeb45335e809683ddaa8cc11a0653cb720f69142817317"),
        ("DUNGEON1.XFM", 1, 541, 7002, "5d8146f17e479cb78642493a6289459e689bf7d74291b43f507325fc7f472e4e"),
        ("DUNGEON1.XFM", 2, 1032, 13882, "2ec660f696eea13779d78be0d48fb641e48fb985195243343d26e2997940f7b0"),
        ("DUNGEON1.XFM", 3, 1523, 20762, "85ee3fcf32d79c203c3fe1fe54fee1b3f8d09484732d163fb2c20656c0de4ba9"),
        ("DUNGEON1.XMI", 1, 1462, 14055, "5ed5885a2c99863c608358588619011846d66321031a0b8ebce8cb13fec6b0a1"),
        ("DUNGEON1.XMI", 2, 2868, 28096, "835ca9fa3b4cb52764094fe61b939732fa7cfa8066f03cc640664e54643387db"),
        ("DUNGEON1.XMI", 3, 4274, 42137, "b074bb42c84dd414b3ebf5c59a63705c78a27ef6399b1e32774efb68d2807503"),
        ("DUNGEON2.XFM", 1, 698, 14114, "9d599f0ae91bfe771ae075aff798b073591e555d5a01c8e1abd0a0512006fb72"),
        ("DUNGEON2.XFM", 2, 1342, 28214, "ba0214e06cb058c15d6b590482df5ec59aece1be1c7a6aa6cffe0c5416ff7d88"),
        ("DUNGEON2.XFM", 3, 1986, 42314, "e0eadacc94048898dd716350351aebb87566dadb25dcdcb04e643be42aca7010"),
        ("DUNGEON2.XMI", 1, 711, 14114, "ebae40665a6a5b1442fc77d77f19721fdd2a6436658974a2e0384c06c8d6d3c7"),
        ("DUNGEON2.XMI", 2, 1352, 28214, "1f3927dc8e79504c0b43e22d7c7f17b5dd4b138992731452b287d19746e53410"),
        ("DUNGEON2.XMI", 3, 1993, 42314, "a0cce60974d55fb6ba4f78eb05930fa9a7717e0ebc1e56dd4544fd3c6e229403"),
        ("DUNGEON3.XFM", 1, 602, 14414, "188f2f44de4b8852a358ee04212d8280aacd3308f19e1943c60d0cc55ebf11f7"),
        ("DUNGEON3.XFM", 2, 1160, 28814, "8c84c7d49e0254cf2441deb735227e427a4acc527d1a04eb2e8cf2b806ab05bb"),
        ("DUNGEON3.XFM", 3, 1718, 43214, "490840bc6ffb2ef30f6f4861b2601991bf908b835024e8d383598d4e317b0cdf"),
        ("DUNGEON3.XMI", 1, 627, 14414, "fc8a53ce71c982f39f9e6c435d282f561ef7670aef6d2a4052d04247551a5d00"),
        ("DUNGEON3.XMI", 2, 1202, 28814, "e7e07446790d414602ac29d04348042fcf366385f25fbb45d25e358d37dc1e9c"),
        ("DUNGEON3.XMI", 3, 1777, 43214, "86d168d2c2daf1f1153f7c51f0947868fcac0e797eca257216bf32aff3c281d9"),
        ("DUNGEON4.XFM", 1, 510, 16814, "acf858eb343d885d5037dde7f38383ee1b3d0302d849a0d8fcf3e43e8f957ece"),
        ("DUNGEON4.XFM", 2, 982, 33614, "c88386c88c66b5b25c7f5124cf6bf628800a74361fd5ce2d9074df1495551db4"),
        ("DUNGEON4.XFM", 3, 1454, 50414, "35899d9e278cdbed857e986e1545b0eb7016ae7bdfa6aed76aa4de4272f61ac2"),
        ("DUNGEON4.XMI", 1, 519, 16814, "aebf60e26626bd5bdddc197afbe5a91ea9ae811f532c7b491ce2ff0ec614cf80"),
        ("DUNGEON4.XMI", 2, 991, 33614, "c7f813ac389258eb8855e64babb8169c4c99f0e1f4dba7288d868929bea8191f"),
        ("DUNGEON4.XMI", 3, 1463, 50414, "f5726d2cfe9ab48f7edd4e71eb205f26f16b2a2df4aca900e12d83b82492ce79"),
        ("DUNGEON5.XFM", 1, 762, 14055, "581cb65a26840f1370ce0178b38e8f0fd1b45b079df7e683e031a66381be87ec"),
        ("DUNGEON5.XFM", 2, 1478, 28096, "c78f99e4e014220573b97c0bfb05fec13763e638e2ed9ed42801864eee2d7f03"),
        ("DUNGEON5.XFM", 3, 2194, 42137, "6fe4677a2f864bb188aad58ba8c7e544c26de8277e65679889c5ef0766f3076a"),
        ("DUNGEON5.XMI", 1, 1462, 14055, "5ed5885a2c99863c608358588619011846d66321031a0b8ebce8cb13fec6b0a1"),
        ("DUNGEON5.XMI", 2, 2868, 28096, "835ca9fa3b4cb52764094fe61b939732fa7cfa8066f03cc640664e54643387db"),
        ("DUNGEON5.XMI", 3, 4274, 42137, "b074bb42c84dd414b3ebf5c59a63705c78a27ef6399b1e32774efb68d2807503"),
        ("EQUIPMNT.XFM", 1, 759, 3973, "8dafe52fc809888e68d4a799f9de043d4348075857e6642ca287f1b895b804e1"),
        ("EQUIPMNT.XFM", 2, 1477, 7897, "55a9a268ebf12fef3ebb597cd006f8deba2692ca6b834e49ae40312f14858bba"),
        ("EQUIPMNT.XFM", 3, 2195, 11821, "4933269feeeab9d8e34dcf8252d696aa484d34c4f64e6b20b13af2b33b8b3246"),
        ("EQUIPMNT.XMI", 1, 870, 3973, "55edaa6033c70a306956324c1d20469ce231c10514abb5a8cf7768b93fdd63a3"),
        ("EQUIPMNT.XMI", 2, 1682, 7897, "b39e53a9200588ab1eb866a91285ce200656be3e9a6ad1ad22d189b7f39be03a"),
        ("EQUIPMNT.XMI", 3, 2494, 11821, "e7cb825221c96b5733e22245e2b2ecc2be2f2d2071e00feef21c0226412c2df7"),
        ("EVIL.XFM", 1, 2530, 5487, "ce7c055f1411ce78da4983192938bab98b110caeefc2ac7ac5eb7b0023371b64"),
        ("EVIL.XFM", 2, 5022, 10946, "dc5742898e10bfd885523a1a9c6670351409fcd94f02519a0d68a1171c9da388"),
        ("EVIL.XFM", 3, 7514, 16405, "e2f4aadcaaa9d43d26e5babba7f37635bb35bd66a3ea85622ac3af8eec35795a"),
        ("EVIL.XMI", 1, 3728, 5487, "3d1b2fe5160b1dc4f99b7286cc0d6b3b6430863b283115dd9179b88080d5a83a"),
        ("EVIL.XMI", 2, 7389, 10946, "1ee9aca47c0ec440f671f9be2b856ac99e1ed3ed42198ca15c898eb45551e58c"),
        ("EVIL.XMI", 3, 11050, 16405, "6e51e318cd71662d953c6a3e63d66e556f398da0518dcb9984e093f7d37bc90a"),
        ("EVLINTRO.XFM", 1, 987, 8020, "fe20f806db1360242e88d1e046cb0d6b52b849f385857a80a432bae96f265858"),
        ("EVLINTRO.XFM", 2, 1917, 15985, "65fdca834b21ca973c4c08ac64069568532364a9872792a1d5c235a0ae3335f2"),
        ("EVLINTRO.XFM", 3, 2847, 23950, "1b3c45862100925cec5089a65c0b087cb4d0f989b71542824be4e1891e59e70b"),
        ("EVLINTRO.XMI", 1, 1002, 8020, "fb283ed135d6c83ff90d61064940d2f80aa4d46fe94e16803c9f9e73746f1998"),
        ("EVLINTRO.XMI", 2, 1932, 15985, "46bcc2f8a422884891f562a5c8bcdddb197b8745c9bf34b5a976b8aadae8eec6"),
        ("EVLINTRO.XMI", 3, 2862, 23950, "4ddd494e38d4d0acc83aebd928d83c7e2bb6e2fc19fb7d5ead3b36e69845bf86"),
        ("MAGIC_2.XFM", 1, 2913, 10238, "183fcc32c21b72c27967fa197935fb877f3eda1dab2ad8770c167d154a29dc3e"),
        ("MAGIC_2.XFM", 2, 5766, 20458, "7687f5ece2b57c03790e05fd7e0d84a0a2184e95dfb1f270742e0c315a734eb8"),
        ("MAGIC_2.XFM", 3, 8619, 30678, "f80f4800ca8d51c1f8ee76ab422e83ea9783b87294a6b089c9f0b6861313dbf2"),
        ("MAGIC_2.XMI", 1, 2935, 10238, "0b42e376dfc09400fedd2afa335a59a39c5107b535a992437f4516e764ed932d"),
        ("MAGIC_2.XMI", 2, 5794, 20458, "b18f3ce39790b1ee86e08cba665ef8dde6ee9b026e3a362906f1613c84242212"),
        ("MAGIC_2.XMI", 3, 8653, 30678, "5d25ed45ddeb392cbff69b4b8ef6ab5573f7925c3ce63aec63eaa1943a24347b"),
        ("NIGHT.XFM", 1, 2871, 14612, "c22bab324786b09969c61df754fde6a5e30b59808e678659398d2b040378b024"),
        ("NIGHT.XFM", 2, 5683, 29195, "786579705fa75bbbf7ed7bf58243ed5b16a97e11fbc7de02a379853afd2aadc3"),
        ("NIGHT.XFM", 3, 8495, 43778, "d90d7feb206a25f143c7bc933b67e3bf8283e26301848c670c1672decbc8b39d"),
        ("NIGHT.XMI", 1, 2887, 14604, "ce2066093e2551be5ab4cef5de6efd83e6785de0af010da8d431bf6581784763"),
        ("NIGHT.XMI", 2, 5715, 29179, "afb65dc76f2f444ca2dee2d19d54da5928fa977d85bd57e933d69ff7bc26fa12"),
        ("NIGHT.XMI", 3, 8543, 43754, "b31a6d223d1a4502181be31dec508ab023501d2445adfee1b50d5d3bdc689425"),
        ("OVERCAST.XFM", 1, 1905, 5487, "101f425bc987150d5e8846e212c5c690db3fc71abd55df4b0f2be9f3658e67bc"),
        ("OVERCAST.XFM", 2, 3769, 10946, "153b241e6aba360050f083121f46263b333b6c7ef4cdcd88e32b2a3fbdf7e2f1"),
        ("OVERCAST.XFM", 3, 5633, 16405, "5a9bf61fa94144162a3fe3cd010d8d2543d190a1c1fb691b7842735e7d8edc6a"),
        ("OVERCAST.XMI", 1, 1905, 5487, "0e37dc108480c7567a0d0f712f46799398936f108003293a617b753bf3eb805b"),
        ("OVERCAST.XMI", 2, 3766, 10946, "6655ab8d7ca29d0b9f639eaf0ebf28f55cbc3f76c9a803ec29cc805ae599e45a"),
        ("OVERCAST.XMI", 3, 5627, 16405, "07c09613f92e43a8b503fe9372b5e2be298971c4fb73aca4770d6b55a60b91e6"),
        ("OVERSNOW.XFM", 1, 2381, 9779, "5270390008b766ff0905a3a74064b5883c5857dee23374b6d150d11108646675"),
        ("OVERSNOW.XFM", 2, 4740, 19544, "5311e9e49f61f6ccf0e03fcf9ce9c40584e6b127c249e5aaa8a076dfc15a7784"),
        ("OVERSNOW.XFM", 3, 7099, 29309, "319ec193d700b1db24681f0c832d4d78fddca255384196f59cc589e3d729edde"),
        ("OVERSNOW.XMI", 1, 3069, 9792, "9c13685bab668dea024e4c535254305ac6ec5549135323b1a980d9b4b61e0597"),
        ("OVERSNOW.XMI", 2, 6109, 19557, "5e2a8f63084d4964b6b70633fe789c920f937a76a4ebf79796bdf7ebfc5e7648"),
        ("OVERSNOW.XMI", 3, 9149, 29322, "dce987e4b75999ea25c8d6ae9a15e022402d2c04601101fef229e2cd3754db81"),
        ("PALACE.XFM", 1, 1383, 3744, "4a9e92f2dae39b448e48c0134e96bb64b96b7036b6c3956bd1bdd3ec5819387f"),
        ("PALACE.XFM", 2, 2729, 7481, "bde68ca676c0762ea033278147cb14e712e6a15d2da7d2ad6544d4a5d1770fea"),
        ("PALACE.XFM", 3, 4075, 11218, "30469213aeba1d6b6c184298d71b66168fa991588f9997b92dc120c6dc9c6383"),
        ("PALACE.XMI", 1, 2186, 3773, "e40fe4fce3182dc077830563b4801f00496728eb2183e61a8e750c34cd36a040"),
        ("PALACE.XMI", 2, 4312, 7511, "d8af8822df130f483a12d1f361747c033af62842f0c224ec223b5b75cf21f067"),
        ("PALACE.XMI", 3, 6438, 11249, "566b67dbb6184fb6af9d1402891a38a3d4014dc826c5fb191407751c40609b8e"),
        ("PERCNTRO.XFM", 1, 566, 6779, "deaeedff92a921fa0f24c2dfb6c94770aa10d0eda2540f9f2ad685d592683839"),
        ("PERCNTRO.XFM", 2, 1094, 13499, "a28ffd2c5e9ef58507c95864af913e3d47d303f1c2e32d52813b20979d626e0a"),
        ("PERCNTRO.XFM", 3, 1622, 20219, "736add9a216b77fde638d766cf9338a8543547396fe6dc97dd0e56987332d1da"),
        ("PERCNTRO.XMI", 1, 570, 6779, "a709221c11c834a5f49444d9a93201da3ef7e98e007a27b37136f2f78b0b25b7"),
        ("PERCNTRO.XMI", 2, 1098, 13499, "e7cd14978bbd632ecd3f089ee1fc8556def397c7260cb6a632efde1b1d81bf4c"),
        ("PERCNTRO.XMI", 3, 1626, 20219, "382fdb6edb931c57cbf3ebdaf2eb8736521b7a3ea102435a404c655978dbb385"),
        ("RAINING.XFM", 1, 3274, 9010, "13e458c240f16a5b3e80a0809d175e1a0d23589f455bf6255d4bc5ec3d6d7e43"),
        ("RAINING.XFM", 2, 6489, 17989, "c21b366369b710721eca845e862b501ce96d79fcaf6ec98516d15d78f99430a1"),
        ("RAINING.XFM", 3, 9704, 26968, "8db12f281e7dfa404af3ed16af90eb850adf86959c49c029f7b8297b17d3f089"),
        ("RAINING.XMI", 1, 3291, 9010, "b8d721204448c56b5f0d3d4ada45585fdc0a20f9f681d34028d7aebce6b00ed7"),
        ("RAINING.XMI", 2, 6506, 17989, "11e873d02746eac0f1f3a58c05d26929630b9aabef16b4cfccff158257d84e52"),
        ("RAINING.XMI", 3, 9721, 26968, "2d08217f4cefadeaf8178e679f672983645c1f031a45f2ded8d19284d7a417c3"),
        ("SHEET.XFM", 1, 7799, 23371, "203f05a2dbd5869b6c9d20ecb2bed67fb05d759a9c64fc4ae0b44ea07068d643"),
        ("SHEET.XFM", 2, 15546, 46728, "1717698b49d905b6a304b3069857373a28816f2e167e9e3317d0708448f30f9c"),
        ("SHEET.XFM", 3, 23293, 70085, "a3a65b4f0df7527ed8b050a1d5dc6ea34ee171056cfda4db341693fc304bdae5"),
        ("SHEET.XMI", 1, 10229, 23371, "a8e6ac7384305aec309051c805f66a16533ca39495986725333e23f30795404a"),
        ("SHEET.XMI", 2, 20371, 46728, "62cdfc8f23791b00ec5e65bc555197f32a6522001c983dae1df0b61a0ac3a121"),
        ("SHEET.XMI", 3, 30513, 70085, "ed3324249c4083e99447c27a561440a32514b13287e7aa3617a448c563a944cd"),
        ("SNEAKING.XFM", 1, 1747, 8909, "759d959bac3fe8139bc918fbd214c04ffbe3f37e52832434395d9f955ecdfb30"),
        ("SNEAKING.XFM", 2, 3450, 17789, "9b5527f79e21fa0091e034b9d44df0275ae3aa73d658b180d12b8acf53003ec7"),
        ("SNEAKING.XFM", 3, 5153, 26669, "a1c77725f77cf1717e3af18fe5dfe2e1dcd445a1dabc4ac27bc51f9d25ad564e"),
        ("SNEAKING.XMI", 1, 1747, 8909, "a34c6c9ebcc76fd4edf5e670a10c74152a9e3cfe2b7307309c1f047596eeaf8b"),
        ("SNEAKING.XMI", 2, 3450, 17789, "7fa770f590dd8484bc07d8fca080d48e47e14d1e6e2370f98e255a40d535aa6d"),
        ("SNEAKING.XMI", 3, 5153, 26669, "02457fbd163fab9a2e826b5901056dae788da4b7f17e8d15133016e118dd4aec"),
        ("SNOWING.XFM", 1, 4116, 10200, "fc40a409bd853c9e7d54cca2874b8f8d4466bc65410a3c77828fdaf7abf8abdc"),
        ("SNOWING.XFM", 2, 8211, 20371, "78b35f2a00f85b865128c5ce9ed64463a39c14413d6036e609b8cf4309fbb672"),
        ("SNOWING.XFM", 3, 12306, 30542, "2368e60719e087f22eb930736a3e17660de4c4033b94be7748dba2d086df81cd"),
        ("SNOWING.XMI", 1, 4125, 10186, "90521c2d2d8668d14a00c709a10061b092882e9c91132dc7ed321b1ae92d5737"),
        ("SNOWING.XMI", 2, 8224, 20358, "03491c92648ddfe09a1738f533222b663e2fc5fbdb2d608230968c686c3e840c"),
        ("SNOWING.XMI", 3, 12323, 30530, "249c5559fcbaf1e3a2a29dffa7fc2f0ed132cf71e4c51886f37582f19dd42ed8"),
        ("SQUARE.XFM", 1, 982, 4068, "c8e7fd5033b02a5aa41f7b0bd6dc03692838ac14d19466926ec75db7de88bffb"),
        ("SQUARE.XFM", 2, 1910, 8118, "7c159b7c4a99cf82692d4067aded8ac9566251740b78a87c4db3cc55327dc950"),
        ("SQUARE.XFM", 3, 2838, 12168, "d1c1da0e63f6b7159f30a3a19eadf0ddcfef18124c69e9123bbd59fe76bc8d7c"),
        ("SQUARE.XMI", 1, 982, 4068, "2f0fcb417d9738079b7eea677164cef5001d00a4b9e7990f1a616b4c86c8b83d"),
        ("SQUARE.XMI", 2, 1910, 8118, "fe9b42518450a73c64a6a2d895a54ddb7f44ffced7ea7f280008407d2f4b961e"),
        ("SQUARE.XMI", 3, 2838, 12168, "bc95b7eff3604b217956bd714ba3006cde346ad0ebf6bab1f299b83d9de18ac8"),
        ("SUNNYDAY.XFM", 1, 2338, 5789, "eb2ba729b92614b200bcb5c4eafc3c569fa0d196f70536dcfa2ba604e6d5abc3"),
        ("SUNNYDAY.XFM", 2, 4627, 11549, "13a6ddba55e0a72601491767068c657e8b0eb5d65bc2deaeedaab410a826d7c4"),
        ("SUNNYDAY.XFM", 3, 6916, 17309, "7966e788bb096fb67dce9758d821c955a9414d08943fcaf7a799b938d2844b97"),
        ("SUNNYDAY.XMI", 1, 2423, 5789, "c139eec3088e7011bfbc34186ed9e72d36d5b498f80c1e2a66035cceb986f4f7"),
        ("SUNNYDAY.XMI", 2, 4793, 11549, "59e4bd95cd18330f761f325765e5312fda30c7df27ac991e0e5ca627f1c974b0"),
        ("SUNNYDAY.XMI", 3, 7163, 17309, "8a9ec3e3873b46a076f9f7e30ae81aba451e2ab4fb1f16f5712d77ab93c791e3"),
        ("SWIMMING.XFM", 1, 2902, 12900, "74f556828026526962d79ab789332d0c51dd8a98e6a7b8f2ff6296d021589190"),
        ("SWIMMING.XFM", 2, 5745, 25770, "2318c83852ba7752d97f59e41e44c3e00024a2e953aa34239dc81ee4fc1186c5"),
        ("SWIMMING.XFM", 3, 8588, 38640, "009848d667abe120a364c29a8235304da497dced06dad260fe386b3875d6b95d"),
        ("SWIMMING.XMI", 1, 2894, 12900, "0f6fdf13192368765ccc2798fdf8f42f4eb75a4c95c50c9d38ae242b6935c2b4"),
        ("SWIMMING.XMI", 2, 5729, 25770, "c9aa3f9a89e0067d65914e27775f996b8d17cadf3a629600b4ae91f4c838c958"),
        ("SWIMMING.XMI", 3, 8564, 38640, "fd52b2af3ca9bc9a9e0a42403c3d481b1c39509cd72c8d9e0cced9bcf928aac3"),
        ("TAVERN.XFM", 1, 1106, 3497, "e522d815309d75a7bb7e4a18015d70ba641b7046964f8d14b3fcf5a29bcdb2c9"),
        ("TAVERN.XFM", 2, 2166, 6976, "3577a9047bd5547b6a03d3f9773408a381da3a14a645ef684bec233e0b341fe2"),
        ("TAVERN.XFM", 3, 3226, 10455, "4e9b9826ea4859b8f93d44052aec76ae2356c7b25d2d17b62556bf8b857623e1"),
        ("TAVERN.XMI", 1, 1118, 3497, "b050be8b251ccb49527352428443f0b66607c13937f22b6c6be738434c1e74a6"),
        ("TAVERN.XMI", 2, 2178, 6976, "d1bb3efd51c144fa662cc05294531ce214da52a8aa1042a9374370fa6ef76555"),
        ("TAVERN.XMI", 3, 3238, 10455, "669504c7969ae5a5945999c9d1b6ca49baa5b1ef326d07f804a7f4a395d6d227"),
        ("TEMPLE.XFM", 1, 554, 3559, "0f33e5c2c8740bc4c33f7d34c0a33735189ab0a8dd270ea8b5d4e2b86a3fbda6"),
        ("TEMPLE.XFM", 2, 1078, 7079, "163ba9d9a9991d72cd7555e900dd71685b05b63cff63a26ff4bbe81f20ba23ad"),
        ("TEMPLE.XFM", 3, 1602, 10599, "e4d25fe7cdcd2cc71b1be2d4591d497637863412eafbbb3ffdc0ec231207434f"),
        ("TEMPLE.XMI", 1, 539, 3559, "86a237c123e10ccb5bf212a4e9afeef3602bd56fefcf40999573203370ac1805"),
        ("TEMPLE.XMI", 2, 1041, 7079, "ede7ac8e631c915d9ddb6356a861db28ee4c974beeef4a006936d6a3976e4099"),
        ("TEMPLE.XMI", 3, 1543, 10599, "d8a3bc483019e87896d6080893beb98e39d88216b4c69c5f7faeaf3b08aa85b8"),
        ("TOWN.XFM", 1, 59, 611, "64abc21006e727158e56e5b57da629eb8ca21ca45e91ad414f7f757dfd356293"),
        ("TOWN.XMI", 1, 59, 611, "0a95fc212ff214b31e1dbe3f2bd0e2d9211546d554a6f3039491d221ca797918"),
        ("VILLAGE.XFM", 1, 59, 611, "64abc21006e727158e56e5b57da629eb8ca21ca45e91ad414f7f757dfd356293"),
        ("VILLAGE.XMI", 1, 57, 322, "5aaf163117696f7634738c8c49e4f48e76a834cc02fa3ae41751a40a0c022720"),
        ("VISION.XFM", 1, 1307, 4064, "9fd5cd72d9fcc19aded698cd6a67cc738ec32a4e361491d0032d47a4a6affe6e"),
        ("VISION.XFM", 2, 2510, 7904, "810e2381b1de6934f35fb3363fad7b0eb76ddccb4c5f51b3daeb02946f6c2fc8"),
        ("VISION.XFM", 3, 3713, 11744, "7244a22ae95b22e095c101a71de3a9d3539358a4c0e6d90144bee60c6f477725"),
        ("VISION.XMI", 1, 1457, 4064, "409dfdbd419fd83a1fef5f79c52a8829d51eaffbc9fa8b50f1b90d03b4aa74c9"),
        ("VISION.XMI", 2, 2788, 7904, "b728c9b5afe15a4e76bb2cea32ade1692894b8d4e3c70a2106d9e7cdd6451d9e"),
        ("VISION.XMI", 3, 4119, 11744, "3bd2e28f70d74f59325777367774bea3f3e1721565916391b0c64bdefbc17b95"),
        ("WINGAME.XFM", 1, 2530, 5487, "ce7c055f1411ce78da4983192938bab98b110caeefc2ac7ac5eb7b0023371b64"),
        ("WINGAME.XFM", 2, 5022, 10946, "dc5742898e10bfd885523a1a9c6670351409fcd94f02519a0d68a1171c9da388"),
        ("WINGAME.XFM", 3, 7514, 16405, "e2f4aadcaaa9d43d26e5babba7f37635bb35bd66a3ea85622ac3af8eec35795a"),
        ("WINGAME.XFM[loose]", 1, 1743, 9100, "7dd38a8702f62ab0ab1a02bfb6fc1213bda26523d6879f76c71848d63fa7d78f"),
        ("WINGAME.XFM[loose]", 2, 2970, 16545, "e7727bddf9f352715d7a8d78974a90b85c960112a7da9ccc87f9aba8d2d5695b"),
        ("WINGAME.XFM[loose]", 3, 4197, 23990, "4ee363d02a1979acc2aeb50d3e2604e997d81004323afac99377d6a709a1dde3"),
        ("WINGAME.XMI", 1, 2119, 9100, "36b4dae081df911152e7d71ae10eab93ff2a5788b4eb5a247070af82a09b62b9"),
        ("WINGAME.XMI", 2, 3707, 16545, "9cb9a52139638be18dbe51bb46d52998a59e7e57cb3b9b2fe57276f335b06202"),
        ("WINGAME.XMI", 3, 5295, 23990, "8f190cfeeb79634f76b0efb5dd58b2bbd917f8030dad863dc09965af016580af"),
    ];

    [Fact]
    public void EveryArenaArrangement_MatchesTheVerifiedDriverChannelSchedule()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.Classics.Arena();
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("Arena"));
        var path = Path.Combine(root, "GLOBAL.BSA");
        var loose = Path.Combine(root, "WINGAME.XFM");
        Assert.SkipWhen(!File.Exists(path) || !File.Exists(loose),
            RealAssetPaths.SkipMessage("Arena GLOBAL.BSA and loose WINGAME.XFM"));
        Assert.Equal("345385c1565d9ca73e2d59d71a422498135485e2d01d4df66355ed804209042d",
            System.Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(path))));
        Assert.Equal("0f6eeff0c9f6808984b5a22e6dd739be5fe3d37bcc155cf0adf659e0fa176f35",
            System.Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(loose))));

        using var archive = ArchiveReader.Open(path);
        var sources = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in archive.ListFiles().Where(static entry => XmidiFile.IsXmidiFileName(entry.Name)))
        {
            var bytes = archive.ReadFile(entry.FullPath);
            Assert.NotNull(bytes);
            sources.Add(entry.Name, bytes);
        }

        sources.Add("WINGAME.XFM[loose]", File.ReadAllBytes(loose));
        Assert.Equal(67, sources.Count);
        Assert.Equal(177, Predictions.Length);
        var mismatches = new List<string>();
        var tickBytes = new byte[8];
        foreach (var expected in Predictions)
        {
            var file = XmidiFile.Parse(sources[expected.Name], expected.Name);
            var conversion = file.Convert(0, XmidiLoopExport.ForPasses(expected.Passes));
            // Read the serialized file, so missing/misordered/delayed writer output cannot hide behind playback.
            var track = XmidiTestFiles.ReadTrack(conversion.Bytes);
            using var digest = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            var messages = 0;
            foreach (var item in track.Where(static item => item.Event[0] < 0xF0))
            {
                BinaryPrimitives.WriteInt64LittleEndian(tickBytes, item.Tick);
                digest.AppendData(tickBytes);
                digest.AppendData(item.Event);
                messages++;
            }

            var actual = System.Convert.ToHexStringLower(digest.GetHashAndReset());
            if (actual != expected.Digest || messages != expected.Messages || track[^1].Tick != expected.End)
            {
                mismatches.Add($"{expected.Name} passes:{expected.Passes}: {messages} messages, end {track[^1].Tick}, {actual}");
            }

            Assert.Equal(0, conversion.Playback.QueueOverflows);
            Assert.Equal(new byte[] { 0xFF, 0x51, 3, 7, 0xA1, 0x20 },
                Assert.Single(track, static item => item.Event is [0xFF, 0x51, ..]).Event);
            Assert.Single(track, static item => item.Event is [0xFF, 0x2F, 0]);
        }

        Assert.Empty(mismatches);
    }

    /// <summary>
    ///     What the General MIDI renderer is sent for each of the 33 songs (<see cref="XmidiMusicPreview" />): after
    ///     the 16 volumes, the verified driver's channel messages of one pass, every one at its tick. 33 songs of one
    ///     sequence each.
    /// </summary>
    [Fact]
    public void EveryGeneralMidiSong_IsRenderedFromTheVerifiedDriverSchedule()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.Classics.Arena();
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("Arena"));
        using var archive = ArchiveReader.Open(Path.Combine(root, "GLOBAL.BSA"));
        var songs = Predictions.Where(static song => song.Passes == 1 &&
                                                     song.Name.EndsWith(".XMI", StringComparison.Ordinal)).ToList();
        var mismatches = new List<string>();
        var tickBytes = new byte[8];

        Assert.Equal(33, songs.Count);
        foreach (var expected in songs)
        {
            var file = XmidiFile.Parse(archive.ReadFile(expected.Name)!, expected.Name);
            var events = Assert.Single(file.Sequences).ReadEvents(file.Name);
            var sent = XmidiMusicPreview.MessagesOf(XmidiPlayer.Play(events, XmidiLoopExport.Once, file.Name));
            using var digest = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            foreach (var message in sent.Skip(16))
            {
                BinaryPrimitives.WriteInt64LittleEndian(tickBytes, message.Tick);
                digest.AppendData(tickBytes);
                digest.AppendData(message.Bytes);
            }

            if (sent.Count != 16 + expected.Messages ||
                System.Convert.ToHexStringLower(digest.GetHashAndReset()) != expected.Digest)
            {
                mismatches.Add(expected.Name);
            }
        }

        Assert.Empty(mismatches);
    }
}
