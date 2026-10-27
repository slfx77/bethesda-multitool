using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Formats.Travels.Shadowkey;
using BethesdaMultitool.Core.Modeling.Shadowkey;
using BethesdaMultitool.Core.Rendering.Level2D;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Assets;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;
using static BethesdaMultitool.Tests.Core.Modeling.Shadowkey.ShadowkeyModelTestSupport;

namespace BethesdaMultitool.Tests.Core.Modeling.Shadowkey;

/// <summary>
///     Bucket B for the zone textures (design 2026-10-26 with the review applied;
///     <c>docs/formats/shadowkey-6r51-zone-textures-20261026.md</c>): every retail zone read through the zone reader, its
///     terrain pinned face by face and triangle by triangle per node and kind (Table P1), the folds, the (texture, row)
///     variants, the order-independent terrain digest and the variant digest (Table P2, <see cref="ShadowkeyTerrainDigest" />),
///     and its floor plan's RGBA SHA-256 at 8 and 1 pixels a tile (grid row 0 at the top, before the world map's row flip).
/// </summary>
/// <remarks>
///     <para>
///         The pins were measured by the package's reference oracle, written from the design (review M2: only a zero-area
///         triangle is degenerate, a real triangle edge-on to its face's front axis is kept; M3: the floor plan's row in
///         exact integer arithmetic) and checked against the design's own pins: with the pre-review axis test it gives back
///         Table P2's terrain and variant digests on 21 of 21 zones, and with the float64 row Table P2's floor-plan digests
///         on 21 of 21 (S = 1 is unchanged on all 21). The gate-2 oracle (<c>tools/scripts/gate2/shadowkey_cover.py</c>
///         <c>terrain_expectation</c>) reproduces the terrain pins of the nine cover zones from the bytes alone.
///     </para>
///     <para>
///         Near misses each pin discriminates (Measured, <c>design/dz_controls.txt</c> of the design): the drawn cell's own
///         wall slots move 44,856 of 91,404 walls, swapped bands 58,662, band slots on floors and ceilings 472,570 of
///         700,410 horizontal faces, the other quad diagonal 33,359 non-planar floors and 14,892 non-planar ceiling faces,
///         no nudges 55,341 faces, no light-row offset k 38,385 faces. Pinned here directly: the pre-review axis test
///         (which dropped the 1,285 edge-on triangles of 11 zones) and the float64 floor-plan row (757 pixels one row dark in
///         16 zones), each a digest the pin must differ from.
///     </para>
/// </remarks>
[Trait("Category", TestCategories.BucketB)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class ShadowkeyZoneTexturesRetailTests
{
    /// <summary>
    ///     The C# floor plan's time budget per zone at 8 pixels a tile (design review S5): generous, so only a pathological
    ///     slowdown fails it; the elapsed time is in the message. Estimated from the operation count, not measured: at most
    ///     about 270 M texel reads and 3.3 M point tests on a 128 x 128 zone.
    /// </summary>
    private static readonly TimeSpan FloorPlanBudget = TimeSpan.FromSeconds(60);

    /// <summary>The pins per zone stem (as on disk), Tables P1 and P2 with the review applied.</summary>
    private static readonly Dictionary<string, Pin> Pins = new(StringComparer.Ordinal)
    {
        ["azra"] = new("main/downstand=4 main/floor=15659 main/riser=975",
            "main/downstand=8 main/floor=31276 main/riser=1912",
            33196, 2, "floor=20", 289, 78, 647, 4, 63,
            "fd426223ac5d609bf7eded24bd47e6a18a23776c14525013e0a18ee2995e3774",
            "ce8447bece42ba6023d46868a65dbbf865bf23ddd1f58b7e0dc2bed1d5caa136",
            "34c0c974c79e50fe7ca71a88874bd96db8b5ba6c651ba3c4deb7ca8fec6d5b99",
            "4cef5fbd49dceaba9d7f34fdfe4f3e97f28183d3799ed30d7222d0916d531f5e",
            "41683113f7b9a5a3f3ae9fceeaf5d5fe5fea536ea78fd9918aa09a6781d08403",
            "f7187fdee966a66067fa9aedcc58c78efc851ac1f3a8832b22423a220f902436"),
        ["broken1"] = new("main/downstand=2331 main/floor=11890 main/riser=4191 main/top=3986 main/underside=11890 roofs/top=11890",
            "main/downstand=4662 main/floor=23710 main/riser=8382 main/top=7942 main/underside=23711 roofs/top=23710",
            92117, 0, "", 0, 239, 485, 4, 49,
            "d965a3440f13ca9ee726a7e3e16ec96738d9e22a26436145f7525b3f2641b1ed",
            "28fdbc73ccbe2bc9b5ede29b4da951ced52764d96c7b58204d0da5adcda6079b",
            null,
            "b8f7225803be7f6ba0d3b9942a9f49d48e7873f57b225bbcb848a4ca49e73038",
            "9269eb3af781ce524548a66fef12cf862e9a48844cdae900e383c8c6b3acdd8c",
            "0892a2ba60cab4b89707546ae9df538b1bcee9f10121da509803637608742855"),
        ["broken2"] = new("main/downstand=1334 main/floor=8733 main/riser=3104 main/top=7143 main/underside=8733 roofs/top=8733",
            "main/downstand=2668 main/floor=17407 main/riser=6208 main/top=14171 main/underside=17442 roofs/top=17407",
            75303, 0, "", 0, 257, 440, 7, 44,
            "767ff16b40283e597cb14e1dcb63c956032860b92487640162b344e2c65a4334",
            "ac4c7d8aa9d87a86f624e6a970342d2392b4cb602281c17343f7056393d32f9a",
            null,
            "9d012825252e6106c0759d14ad2f0f31e581a479aeac0da5f5747acfed12b0b4",
            "27405460d9fcc1a6f3655aa14ec5ee77a0995310b06f523490ac2a16b9244519",
            "a75e57fed6592904c0cfc8eb0bef486f919c9f51f0a53b7f3b692a2d519cc524"),
        ["crypt1"] = new("main/downstand=343 main/floor=12610 main/riser=5579 main/top=3266 main/underside=12609 roofs/top=12609",
            "main/downstand=686 main/floor=24902 main/riser=11144 main/top=6532 main/underside=24898 roofs/top=24900",
            93062, 0, "", 0, 970, 661, 4, 63,
            "37d81282cd87b51877debfaa726e22b094c12b60e7448825bb8acdba8123302b",
            "1d3a5e29f6a30810fcc434b26a47edbf93a7bf94e401bdd9c9d5b41ff980534e",
            null,
            "af46dabbf4e822624a31dc05f0ad146277aa97ccfa708e40cbd4b40666c9d081",
            "f2395d7de248fe83518186d81109fc59154956a5d9f62d6e9bbb7f49c0ae9d44",
            "e00a8fe7d9cb872b5b6e0a1a4cde19a3b8f808fe824b0e1de566634e9a8125a6"),
        ["crypt2"] = new("main/downstand=592 main/floor=11009 main/riser=4242 main/top=4867 main/underside=11009 roofs/top=11009",
            "main/downstand=1184 main/floor=21985 main/riser=8484 main/top=9734 main/underside=21986 roofs/top=21985",
            85358, 0, "", 0, 98, 451, 4, 48,
            "e473334d74bc1cc22d3b623d307a4e5ac46e234dd9a880454f1c1abf2e4f1c41",
            "a94b535aceadb208edc4d468a23574229fa8b8367d77933a3de1c30892806022",
            null,
            "4ac576abebe14a2aef4782b9284a6a5adcf5c3ead3a15c857150897b6ccc8358",
            "775c90f58a692d8a05accf68d69b83da2a48db467d485f785bdc0dea8d0d4e0e",
            null),
        ["crypt3"] = new("main/downstand=455 main/floor=3299 main/riser=2007 main/top=12577 main/underside=3299 roofs/top=3299",
            "main/downstand=910 main/floor=6584 main/riser=4014 main/top=25154 main/underside=6584 roofs/top=6584",
            49830, 0, "", 0, 42, 474, 4, 51,
            "a22b4bb86fbe72b5a3421e647d14bd94ada25059e97be5095f2e38c2336cafa8",
            "ca453dacda538c064bc65b8142634000addcbc19b939cd7ac309ed7ba6680b39",
            null,
            "008f04c0e15a5492b93cf94fab27a51c8cafa25d279035bc17127f886cd4408f",
            "cc79810618fec209f8a1ebe1d276fc92a5386959b0885e74ddaea48921dc8dae",
            null),
        ["delfhide"] = new("main/downstand=1619 main/floor=10744 main/riser=4540 main/top=5132 main/underside=10744 roofs/top=10741",
            "main/downstand=3237 main/floor=21480 main/riser=9078 main/top=10260 main/underside=21481 roofs/top=21474",
            87010, 0, "", 0, 30, 581, 4, 49,
            "035c20e29079494ac496b172e54521488919dbd11a7e7449d5f2f731dff248db",
            "fbceb5bafc9127fe448cedbb8cbc4ecd3e4f0c1db5641112e854b9f525f60d20",
            null,
            "c2f39c42fc747448ea86596ff61082c7ef81752ea5e93f9c20c91232e6007f2b",
            "641a42c140dae21cda90c80a13e4143e864485b8f09021bfc1e6fcc2401dc203",
            null),
        ["drgnfld"] = new("main/floor=15426 main/riser=472 main/top=426 skyLids/top=15450",
            "main/floor=30852 main/riser=940 main/top=852 skyLids/top=30874",
            63518, 2, "floor=2", 24, 28, 209, 4, 46,
            "4800b56ce3f28c69efd337b2628c990cb997e3c17815282cdd0e1fa5aa196a30",
            "b4adfc25d6a85e03cb6677bbe0174830ce00dae63508d6394854bb025a5acc61",
            "7d1911f1753199f875bdba83b20e81dd609c14d21da660b0626a97f088694020",
            "183ef03bbc5a55b3af4f6b138862ba5addcde5bb4ef7a41430fa52f18654819e",
            "48819d3fcc9fa259c4caaab991bd9c17f5148405627244e838c4c655d0c6ccab",
            "826ffeb918d079e42545731a4969eb13c2fb7dc49c0de4a566bcad94d1ec1f60"),
        ["dstar_e"] = new("main/downstand=1854 main/floor=13319 main/riser=6405 main/top=2557 main/underside=9437 roofs/top=9225 skyLids/top=2305",
            "main/downstand=3705 main/floor=26636 main/riser=12803 main/top=5114 main/underside=18872 roofs/top=18448 skyLids/top=4610",
            90188, 1, "", 0, 15, 665, 4, 63,
            "7bfaa3a57fd9744e4d8a0df49a58cc8bb3856136d3b73a394e237093ae8c8579",
            "facf92fe5985e76907196c6b774f50b75bc0a0b522da1dc70e28d726972a1914",
            null,
            "69c93e1cced0fdf49a7aa625283ed31798f8e8354a9aed0357f6007b6ec416d8",
            "d86b874a37683fb8b7459fee937bff32594fd7523c6f05cd16e267841225f437",
            null),
        ["dstar_w"] = new("main/downstand=4836 main/floor=13196 main/riser=6323 main/top=2548 main/underside=10454 roofs/top=10069 skyLids/top=2577",
            "main/downstand=9670 main/floor=26353 main/riser=12626 main/top=5096 main/underside=20907 roofs/top=20135 skyLids/top=5118",
            99905, 2, "", 4, 99, 896, 4, 63,
            "9a451229e6e2aac4aed779d0ca4b23d5824c00609fbf1e918c72f72b74504a5d",
            "fe1997406c107d5a15ffbe35583abe55b4d0fe981c252ce30228e4fd6203d38f",
            "6055a84fb4dafccfe9c4eaf69dd1fe7cecb94cde9671c9402042ccc3185f0e67",
            "3bfa5aff7fbf154724d20610294145a4916b25ff6ea9c0ec9476cd8fa6efb05b",
            "50708e56b2dae0aeddd3b475309ab9b725e429136b25a7a24ade62ed3badfe59",
            "b3338f521b0ce69744a91850e3899e9b777e8859db194a268c42fc9d9784a8a2"),
        ["erthcave"] = new("main/downstand=319 main/floor=8144 main/riser=3677 main/top=7732 main/underside=8140 roofs/top=8140",
            "main/downstand=502 main/floor=16120 main/riser=7241 main/top=15103 main/underside=16077 roofs/top=16083",
            71126, 24, "downstand=2 riser=4", 173, 1154, 649, 4, 63,
            "4661e228e08c9368b22ce91a4dc8fbaf4331b12b2d45045614378c4d6c3d694e",
            "adf7b3b91b820fcc1125719c2dc4ee3773f010c53c2aa3121d5649dbcd2f238e",
            "05cd860ea33a0b80c6bf66ca5a9828c63cc293350fe436dda65297cceb334818",
            "e8da365be3e1e240762d73da9ad8f9e22161864d6fce5c599590711e53972582",
            "b09df2b4adef90b604426a29c37ba612e650c6e4b8196982cf0d7a1cc553d090",
            "7bd475e38e0298fd61d81ed5767ea4e629dc4280f16878f961d7c345ce16c45b"),
        ["fearfrst"] = new("main/downstand=529 main/floor=15465 main/riser=4128 main/top=404 main/underside=15472 roofs/top=15460",
            "main/downstand=1051 main/floor=30297 main/riser=8207 main/top=803 main/underside=30697 roofs/top=30575",
            101630, 120, "", 531, 1166, 346, 4, 58,
            "4f9d15fd10abaa299249f522b5d0cab2dcd0b6d86943a46dbf510de7173b5a40",
            "7697947b478a4fe3976843ce56f784d439977c1ef221455d3fa0f7bb4ee61753",
            "c594fafe308b934673d8364ad78dd271b99fa0c89f6fc7e7088938d77393deee",
            "a97dd735ccce4d0ff06b5bda96127a5205ecf9171879b28ed4960186433bfdeb",
            "fb43ec4cc20e0b7fab0f367f5849fd9ea04e0d5e66fdbeaa7bd7fd3d5c6aec06",
            "ee9372db79f51d9116fcb83cd99b629d33a165b115a11e26d2ce957b2a01aabc"),
        ["ffarena"] = new("main/downstand=514 main/floor=1876 main/riser=1124 main/top=1968 main/underside=1876 roofs/top=1876",
            "main/downstand=1022 main/floor=3724 main/riser=2242 main/top=3918 main/underside=3726 roofs/top=3738",
            18370, 16, "", 43, 82, 231, 4, 63,
            "5a57dc8b73daff7910bcfe08036656bd019a51041cd6637d25fa88deb53b72c4",
            "92a423bab2dcebecfe603444c22d33dcd983a0f1dc757583cd01e4cc0140bd66",
            "20ed6eab52167d7664aa7b5d0c6654ebde4b65b6859dd784d5b9f9b39e965a72",
            "1fea98a329ebbe23ec5a066d2d7e1b720ff4d0174d0cb756a3be93b5f51dd3fe",
            "ebb019227bcba342f0846fecd13bdda13580a4df551091daf32fad15128cf309",
            "4305133543e2d4552b8722f673813c37ebf0d13306f825db4f78715d0f582724"),
        ["ghstpass"] = new("main/downstand=61 main/floor=15320 main/riser=487 main/top=552 main/underside=44 roofs/top=44 skyLids/top=15279",
            "main/downstand=122 main/floor=30629 main/riser=962 main/top=1104 main/underside=88 roofs/top=88 skyLids/top=30516",
            63509, 8, "", 31, 57, 549, 4, 55,
            "24daec97b1c1983bd6d99f65f2d8abe95359ac6795cf7b25978f59b564625fe4",
            "bf6963a27d22dcf08939f1597bc6fc5b17e0fbab3a3b2ef73b95feb31e617a3b",
            "5a4e14a21b79bbac5cdf701b9b809d39db8a2fc5b1f123a573aba949311fac63",
            "fcda3937fd3f5bf27d34059ee6addfe0320b36e62e7aafa7b9815f2bec8296ea",
            "1a260a91ed16805d7d6aacebeb8b1700b365102d79ba161105cd9ae1473f9f8e",
            "a42e06f928a624f76373238f6462f9836d849cfcff35133507ffd0d82461e58f"),
        ["glaciercrawl"] = new("main/downstand=112 main/floor=15049 main/riser=3051 main/top=827 main/underside=118 roofs/top=118 skyLids/top=14931",
            "main/downstand=224 main/floor=29423 main/riser=5994 main/top=1654 main/underside=236 roofs/top=236 skyLids/top=29183",
            66950, 13, "", 8, 1449, 200, 4, 57,
            "cf42e75652267f5e713d283227419b85549d3818792ad0b3c2c01438a6ad0c81",
            "60e1938fe9430ebcce68f8a1463d00caacdd5f49bac65818c65cc336bd9a82f5",
            "340aef7c1802a37c2da7592a5a9740c8522f5b66abe9d6efc472d448048e33da",
            "7acc6c7534aa21cf639d986d5b1fabca51965982b07d1b75aa8c484d46cc196d",
            "7b0e8ec00eb4ad941e35b97b777e88746d5da80a4867337bd0ce7dc28fe6e4e9",
            "1771c4d5988775cd8b186e76f5a2e186688b15ec807b89ae0790e61b64578f97"),
        ["lakvan"] = new("main/downstand=3034 main/floor=12971 main/riser=5620 main/top=2905 main/underside=12971 roofs/top=12971",
            "main/downstand=6052 main/floor=25833 main/riser=11202 main/top=5701 main/underside=25891 roofs/top=25833",
            100512, 3, "", 0, 429, 403, 4, 63,
            "9de84d9bbcd3cbf8a15862238ec2a23b8dd918c362e73eb3112089eee4ed9fb6",
            "f36cbeeadc0574aab7b06f6ab3b878022f2ea7e784188dc1f2b14e93b0f7c64a",
            null,
            "bc37adf9d118c0c5bfd22c9eb9003d4bd8a6523edfe52cf1c79942a06a9b6461",
            "4d2ff2687c8a78f79e1684b9cf6f4540570aa9a5dbdd592089f09912183a4fbf",
            "436c9183beacb5664fa8761dc742593e6533884c4cd00749723877b785469e82"),
        ["lothcav"] = new("main/downstand=234 main/floor=11776 main/riser=4909 main/top=4035 main/underside=11776 roofs/top=11776",
            "main/downstand=468 main/floor=23277 main/riser=9784 main/top=8066 main/underside=23356 roofs/top=23342",
            88293, 77, "", 127, 642, 356, 4, 62,
            "28ba74dcdeb166eb2f1b054c72925ff8e4cc23cd5e2b676246109305e0709041",
            "cb9857edfb2a49d9a7c5f877a517a80993a399baabbdff9823a03af1de6945aa",
            "75b6730ab4c145e9c98c5be2c118158bdbe3279f895faa24909b94f33775abce",
            "af82ed73d3d3840d4b3cbb5d35f14e6883f2d81519cac12f92b717fe9f1f3ee5",
            "71dc3865c8a98ec6beb5679c4e5314b5174b68d01f2fb387d544b6e6ad083049",
            "912d645b0f177c5363a81b0e79156528c3651d5bd33ce00c0ea8cef3ec523a86"),
        ["raiders"] = new("main/downstand=781 main/floor=12445 main/riser=5676 main/top=3431 main/underside=12445 roofs/top=12444",
            "main/downstand=1562 main/floor=24890 main/riser=11352 main/top=6862 main/underside=24890 roofs/top=24888",
            94444, 0, "", 0, 0, 361, 4, 48,
            "2f26a12d91e1e895ea7ed7004e87980fe8a03f796c40e0f3d521318801bca284",
            "77b8f338cf3448eeabfdb90f3088b9c8a2b6aed931464b6bf1260c59e5decdb5",
            null,
            "02d4dc0d3e8e93c9a15423cff7bea3fb69fd044e164232902b2f11fababb12ff",
            "967e6a0ed32c077b462167cc9598ecf962aa5ab1d41b970f50d1736a190153ac",
            null),
        ["snowline"] = new("main/downstand=24 main/floor=15346 main/riser=2055 main/top=530 main/underside=6 roofs/top=6 skyLids/top=15340",
            "main/downstand=48 main/floor=30535 main/riser=3957 main/top=1060 main/underside=12 roofs/top=12 skyLids/top=30471",
            66095, 20, "", 54, 499, 477, 4, 60,
            "c4f15126f5720750c66bb8bccee6cf8f1ceb54322cd9f12a994823a61f0bcf9b",
            "bfdf87c5d36349e98b12071f69860e1faf2e9bd9dacd4f919eee9c24893896de",
            "f724f4852a0a018687faa5300fe58a1d697d73b93b209fb545ab1ff8ce87ec7a",
            "8fa197fdc5e8573ee6653333054e4dea93234bec6074bb4a7d32260f9c90ac6e",
            "57cf2890620c9e3ce5d2b055345e89c0cc9d1e0a499d3360b936c6a797c2a46a",
            "8e608dc2695b0bde20a3e7252ae5fe84a305847ed22ea520ccd7b36fda6e0b2e"),
        ["stouttp"] = new("main/downstand=26 main/floor=15296 main/riser=285 main/top=580 main/underside=116 roofs/top=116 skyLids/top=15180",
            "main/downstand=52 main/floor=30592 main/riser=549 main/top=1160 main/underside=232 roofs/top=232 skyLids/top=30359",
            63176, 16, "", 1, 6, 154, 4, 55,
            "9f312ae6147f7f8717ae256ea8495915e11f0b3d62f8fcedca1fa35dbf7716f7",
            "448750afe67ea4ac7a4dced8c25df29e45b00710cc8092a9677d83d514b32e0e",
            "2d443fdafb21474c5ad49d6230a3468e7101c501286e31b04909ebb7a80493ff",
            "1df6326addbf1bbaf57ea5b16b3f1e9aeeeb77f13308ada57110ca96c77a5e83",
            "a6a54d71800847a8422310b3515b0f9912b23629881f719103b54e0dfa926b8b",
            "d062f5eb11a420872b5e1dff43a2b7aad17449da69222e2ef65da4ac5335d994"),
        ["twilite"] = new("main/downstand=376 main/floor=8384 main/riser=3176 main/top=7492 main/underside=8384 roofs/top=8384",
            "main/downstand=752 main/floor=16678 main/riser=6352 main/top=14883 main/underside=16681 roofs/top=16678",
            72024, 0, "", 0, 368, 536, 4, 53,
            "4fb91883c7690819d7c9e22c28e1dfb3aad67dd278fc8aa376e9cdc20e8d3878",
            "0f785691f20721d7a257094a3dc64a0c0dacec9490729eb5e364a1ad03189c4f",
            null,
            "562496e42825e9aa637b6ef3558d89afd82f2cb40ad63e83192328458b98f1aa",
            "3cea1f77f41da56289d7faf9a97f8655f113f89e253773697d6fdd3adf117962",
            "7cd1077f035908dd3fab5fd645f0ea2d61899e362319f9fe6afdb932cc32d2d3")
    };

    public static TheoryData<string> Zones()
    {
        var data = new TheoryData<string>();
        foreach (var stem in Pins.Keys.Order(StringComparer.Ordinal))
        {
            data.Add(stem);
        }

        return data;
    }

    /// <summary>
    ///     The terrain of one zone: drawn faces per node and kind (the terrain native row), drawn triangles per node and kind
    ///     (read back from the document), the folds and zero-area triangles, the variants and their rows, the terrain and
    ///     variant digests, and, where the review moved it, the pre-review digest the pin must differ from.
    /// </summary>
    [Theory]
    [MemberData(nameof(Zones))]
    public void TheTerrain_IsTheFaceRuleTexturedAndLit_AsPinned(string stem)
    {
        var root = Root();
        var pin = Pins[stem];

        var document = ReadRetailZone(root, stem).Document;

        var records = ShadowkeyTerrainDigest.Records(document, stem);
        var row = JsonNode.Parse(document.NativeStates
            .Single(static s => s.Kind == ShadowkeyModelNativeState.ZoneTerrainKind).PayloadJson)!;
        var variants = ShadowkeyTerrainDigest.Variants(document, stem);
        Assert.Equal(pin.Faces, NodeCounts(row["faces"]!.AsObject()));
        Assert.Equal(pin.Triangles, Counts(ShadowkeyTerrainDigest.Triangles(records)));
        Assert.Equal(pin.Kept, records.Count);
        Assert.Equal(pin.Kept, row["kept"]!.GetValue<int>());
        Assert.Equal(pin.InvertedDropped, row["invertedDropped"]!.GetValue<int>());
        Assert.Equal(pin.InvertedKept, Counts(row["invertedKept"]!.AsObject()
            .Select(static p => KeyValuePair.Create(p.Key, p.Value!.GetValue<int>()))));
        Assert.Equal(pin.EdgeOn, row["edgeOn"]!.GetValue<int>());
        Assert.Equal(pin.Degenerate, row["degenerate"]!.GetValue<int>());
        Assert.Equal(pin.Variants, variants.Count);
        Assert.Equal((pin.FirstRow, pin.LastRow), (variants.Min(static v => v.Row), variants.Max(static v => v.Row)));
        Assert.Equal(pin.Terrain, ShadowkeyTerrainDigest.Digest(records));
        Assert.Equal(pin.Variant, ShadowkeyTerrainDigest.VariantDigest(variants));
        if (pin.AxisTestTerrain is { } axisTest)
        {
            Assert.NotEqual(axisTest, pin.Terrain);
            Assert.True(pin.EdgeOn > 0, stem + ": only a zone with an edge-on triangle can move under review M2.");
        }
    }

    /// <summary>
    ///     The floor plan of one zone at 8 and 1 pixels a tile, within <see cref="FloorPlanBudget" /> at 8; where the review
    ///     moved the 8-pixel digest, the float64 row's digest the pin must differ from.
    /// </summary>
    [Theory]
    [MemberData(nameof(Zones))]
    public void TheFloorPlan_IsPinnedAtEightAndOnePixelsATile(string stem)
    {
        var root = Root();
        var pin = Pins[stem];
        var (map, prototypes, input) = FloorPlanInput(root, stem);

        var clock = Stopwatch.StartNew();
        var eight = ShadowkeyZoneFloorPlan.Render(map, prototypes, input.Surfaces, input.StoredTextures, input.LightTable, 8,
            TestContext.Current.CancellationToken);
        clock.Stop();
        var one = ShadowkeyZoneFloorPlan.Render(map, prototypes, input.Surfaces, input.StoredTextures, input.LightTable, 1,
            TestContext.Current.CancellationToken);

        Assert.Equal((map.Width * 8, map.Height * 8), (eight.Width, eight.Height));
        Assert.Equal(pin.FloorPlan8, Convert.ToHexStringLower(SHA256.HashData(eight.Rgba)));
        Assert.Equal(pin.FloorPlan1, Convert.ToHexStringLower(SHA256.HashData(one.Rgba)));
        Assert.True(clock.Elapsed <= FloorPlanBudget, $"{stem}: the floor plan at 8 pixels a tile took {clock.Elapsed}.");
        if (pin.FloatRowFloorPlan8 is { } floatRow)
        {
            Assert.NotEqual(floatRow, pin.FloorPlan8);
        }
    }

    /// <summary>
    ///     Over the 21 zones: 1,575,616 drawn triangles, 304 inverted triangles dropped, 28 kept (the game also draws that
    ///     side), 1,285 edge-on triangles kept and 7,708 zero-area triangles dropped, through 9,771 variants (review M2; the
    ///     design's pre-review totals were 1,574,331 kept and 8,993 degenerate, 9,770 variants).
    /// </summary>
    [Fact]
    public void ThePins_SumToTheAllZoneTotals()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        Assert.Equal(21, Pins.Count);
        Assert.Equal(1_575_616, Pins.Values.Sum(static p => p.Kept));
        Assert.Equal(304, Pins.Values.Sum(static p => p.InvertedDropped));
        Assert.Equal(1_285, Pins.Values.Sum(static p => p.EdgeOn));
        Assert.Equal(7_708, Pins.Values.Sum(static p => p.Degenerate));
        Assert.Equal(9_771, Pins.Values.Sum(static p => p.Variants));
        Assert.Equal(1_574_331 + 1_285, Pins.Values.Sum(static p => p.Kept));
    }

    private static string Root()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.Travels.ShadowkeyRoot();
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("Shadowkey (system/apps/6R51)"));
        return root;
    }

    /// <summary>Reads a retail zone through the real directory, as the shell reads a loose <c>.zmp</c>.</summary>
    private static ModelReadResult ReadRetailZone(string root, string stem)
    {
        var source = new FolderAssetSource(root);
        var path = Path.Combine(root, stem + ".zmp");
        var item = new ModelSourceItem(source,
            new AssetEntry(new AssetReference(source.Id, stem + ".zmp"), new FileInfo(path).Length, Provenance: path));
        using var input = File.OpenRead(path);
        var context = new ModelReadContext(item, input, new NoCacheScope());
        return new ShadowkeyZoneModelReader().Read(item, context, CancellationToken.None);
    }

    /// <summary>The grid, its prototypes and the floor plan's inputs, read from the zone's files.</summary>
    private static (ShadowkeyZoneMap Map, ShadowkeyCellPrototypes Prototypes, ShadowkeyFloorPlanInput Input) FloorPlanInput(
        string root, string stem)
    {
        byte[] Bytes(string extension)
        {
            return File.ReadAllBytes(Path.Combine(root, stem + extension));
        }

        var map = ShadowkeyZoneMap.Parse(ShadowkeyCompressedFile.Inflate(Bytes(".zmp"), stem + ".zmp"), stem + ".zmp");
        var prototypes = ShadowkeyCellPrototypes.Parse(ShadowkeyCompressedFile.Inflate(Bytes(".zcp"), stem + ".zcp"),
            stem + ".zcp");
        var surfaces = ShadowkeyZoneFiles.ParseSur(Bytes(".sur"), stem + ".sur");
        return (map, prototypes,
            ShadowkeyFloorPlanInput.Read(surfaces, Bytes(".ztx"), stem + ".ztx", Bytes(".zlu"), stem + ".zlu"));
    }

    /// <summary>A node-keyed count object of the terrain row as <c>node/kind=n</c>, sorted ordinally, space separated.</summary>
    private static string NodeCounts(JsonObject nodes)
    {
        return Counts(nodes.SelectMany(static node => node.Value!.AsObject()
            .Select(kind => KeyValuePair.Create(node.Key + "/" + kind.Key, kind.Value!.GetValue<int>()))));
    }

    private static string Counts(IEnumerable<KeyValuePair<string, int>> counts)
    {
        return string.Join(' ', counts.OrderBy(static pair => pair.Key, StringComparer.Ordinal)
            .Select(static pair => pair.Key + "=" + pair.Value.ToString(System.Globalization.CultureInfo.InvariantCulture)));
    }

    /// <summary>One zone's pins (see the type remarks); the two near-miss digests are null where the review moved nothing.</summary>
    private sealed record Pin(
        string Faces,
        string Triangles,
        int Kept,
        int InvertedDropped,
        string InvertedKept,
        int EdgeOn,
        int Degenerate,
        int Variants,
        int FirstRow,
        int LastRow,
        string Terrain,
        string Variant,
        string? AxisTestTerrain,
        string FloorPlan8,
        string FloorPlan1,
        string? FloatRowFloorPlan8);
}
