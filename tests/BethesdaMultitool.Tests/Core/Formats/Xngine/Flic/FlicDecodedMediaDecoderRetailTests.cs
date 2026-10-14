using System.Buffers.Binary;
using System.Security.Cryptography;
using BethesdaMultitool.Core.Formats.Xngine.Flic;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Media;
using Slfx77.Multitool.Media.Playback;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Xngine.Flic;

/// <summary>
///     Compares the strict decoded-media route with a separately captured, verified prior implementation, as the format
///     reads each file, and with Arena's player, as an Arena install's own FLICs play.
/// </summary>
/// <remarks>The format's full-frame hashes are legacy output parity, not an independent engine or codec oracle. Arena's
/// player hashes (<see cref="FlicPlayback.ArenaAcd" />) were computed 2026-10-13 by the arena-flic-pairfill-20261013
/// package's own Python decoder, written from ACD.EXE's fill rule; the same decoder reproduces the format's 105 of 105, the
/// control that it reads these files as this adapter does. Both rows together read 4,177,252 original bytes, including the
/// final source rechecks; no payload is written.</remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", BucketBTestGuard.Category)]
public sealed class FlicDecodedMediaDecoderRetailTests
{
    private const long MaximumOriginalReadBytes = 4L * 1024 * 1024;
    private const string OriginalBuild = "The Elder Scrolls - Arena (1994-10-18, PC - Final)";

    // Prior implementation receipt: TestOutput/flc-decoded-adapter-20260920/prior-legacy-baseline.json
    // SHA256 cba89af048b8fd6099030e25bba47756b2ca685eb89f2d27ced506bf00eeda2d; 105 displayed RGBA frames, legacy BMT output rather than an independent codec oracle.
    private static readonly string[] MageFrameHashes =
    [
        "31ac74ee14a37ef411b8e5a105dec25babdf1256b5bd1c1d756decb6783a9c50",
        "91a3a344b8aac62ea3d91186dbfe3e6e032f6d816f441881cc5b813398109aa6",
        "54bcf2b906a39ccf97aa49cb9d303f25acc72898ff085a1766a1f7ac14082bf9",
        "0f3b9e712ff0926adb040e49de02c709529199e8f834eb3293f1291b792dff1b",
        "e41b20028677ea7136fa56e3e1cd000c14a2de0a6cf7254941ce7144ddd59335",
        "7cbd8c2349028b6fe2d9a0a2ffc475452bdc6845140c0c81a49d7f2a002920c2",
        "cba0375437a855179c4114821c529790ef9fad03cdb293191a2c54f750451dcb",
        "d4c71dd7c32e70214ef72c72fff8157df6c43725756c0e68cec27db8978e6a2d",
        "9c971e013e03a269b62273dc5e46cbaca8b00607254e155392f2ee2881b9a3c4",
        "a60ae4581e92cabe883a07a74e306f86eeb4ed9f05dde7e49c55573ed11a7fad",
        "5f692fa965028bb5fe20e965c907f954142c8fe53ef6d17217c8f1362deb2209",
        "d25fc20ad73862b3f747d6a11a69ee117f337e99047afba4998a38aa653bfbd6",
        "9387eb751a1a7cf7c49d9a1e8f11467878e204ddce2b28e7634d6020897ceb76",
        "dce7d679057a00bf9ead6cdc0dc176bd0a9d09c20bf6bc40dc09f5d04f2c2999",
        "7fd6fb3f0cf05d82e9a50e59f6677a9c787cc774fc69ad947440ef90972849fe"
    ];
    private static readonly string[] KingFrameHashes =
    [
        "bb3f25b4cb5f06bd199ecb0a291f7c6a40faeba188705e583982c97e062c27cd",
        "bb3f25b4cb5f06bd199ecb0a291f7c6a40faeba188705e583982c97e062c27cd",
        "bb3f25b4cb5f06bd199ecb0a291f7c6a40faeba188705e583982c97e062c27cd",
        "bb3f25b4cb5f06bd199ecb0a291f7c6a40faeba188705e583982c97e062c27cd",
        "bb3f25b4cb5f06bd199ecb0a291f7c6a40faeba188705e583982c97e062c27cd",
        "bb3f25b4cb5f06bd199ecb0a291f7c6a40faeba188705e583982c97e062c27cd",
        "bb3f25b4cb5f06bd199ecb0a291f7c6a40faeba188705e583982c97e062c27cd",
        "bb3f25b4cb5f06bd199ecb0a291f7c6a40faeba188705e583982c97e062c27cd",
        "bb3f25b4cb5f06bd199ecb0a291f7c6a40faeba188705e583982c97e062c27cd",
        "8d7ddaf29d3509d26f8a3bffa4ed0a31c3f7ca0274025dbe3b7140a99943b872",
        "06f031a865b7df15d7225b121bb9caf96115e29349d975bbd8f67c5c34776fc7",
        "6a2ace4664bc2f9c7d062afeb71b803c539164d671dd2eeffa52a6d840a04236",
        "5a648382b9b7eb7c151b8a1ca9cbe8e51c9ddc1458489e9ecdb4fdf497c54903",
        "011934b7d11b065dfb5858c99277ef850a7b77879fee383207105b864c5d04e5",
        "7017678d0e119eb6a9a0d5b089f5218b2400d8db51edcd42e84dc691e48c4e06",
        "81ca9ac69ee975ef9c2de59ac70d2ec9a3be32d37b34e313619ed268381d4903",
        "e5ba1d7e226f9c7dc20c0e0329242a85d8f194b0a3a5582846af6ee6731595e1",
        "78755a92b93fad6ebd17d23077febeaf155aa4d95dde5f79812a205b470d6676",
        "4746f4531cbdcda9310fa8c2c8752c7331ab846ef06b1c7917ba54fdb010e35e",
        "c5009632b07bd092cf8013ea09e87a20bcd78d71a67db4a0cd70f21de34e4d7d",
        "c8075fefcbd8fc1f94d59d2362a5028978ddfea86063ce01d3bbc5e3ec6991f9",
        "47cb4f7ed658cf2162cf368aeabd7fcc2d921ae0360a8666348ba4ed16b2990f",
        "c9d27675637fb0bbaf783a8ab52f095489b6629bcd268bc224771f2b7300bc0b",
        "858f785eb374c84fd178703d7acbbc75dab9ef1d41cddd1f26747ba3900099f1",
        "24b1eac5cea83ef6f5f48cfeaa20284686defafebfce705d0a8171c9fb0e5b30",
        "2ef589853b5dcd06eeba2cbc8071619668f0471a77e31a2f61cdc3fc97beaf32",
        "ef510d3c1d6ee2e124f43136085c71934b9a3b514f05654503634398e9adc565",
        "e9b20fecf1d1c6428ed1655e948190bd1d4d478a5f77d2ae45014f22fa9d8ed3",
        "085c7e76510f6e229ec19fcf628d35839345b027150a821fde513e1fac75e9fe",
        "18468f7b1cf8b5f8d4e3ae8335b080a8b0a6298b9f116d406ee45eb3a5a23335",
        "a4783be80b98366294cb291668e1d90821dfc0a5c57e77e0f628dd413a087fa4",
        "db0ca39a26a7f35a6ee1a781897beda0bd8fd08439daf3ef3a591501ea80f2ca",
        "7cf705a9ac1bb9809c5fb1bc2c4dac6e805edac9ddd433135f846984391b3e12",
        "0f505380ab86b93c96c4164f415e6c604f1f8a792d95522d63c356d2075cb0a6",
        "27c88a192bd9b5ebaacde0598452cf527b3763450bf4bf3c1a5f70047be230d8",
        "27c82ace40a02308a21333a9569d63481ebbec6a49ec8c0d751eeaa5f14c83b6",
        "f2243e25b4f58c16e3675f4683935662461370f9bcc49c1e92e631f1d69f9790",
        "8bd52a17508c98052f300386f7119b546570f795ca8f2f0e6611f736a9adf346",
        "8f68f5eeda8a4a8a7429642e12e4665b235c6684acd1bff64ffe182fe79411d5",
        "4bf8976e77cc92dca93a30dc7a5250c34528d1c8e2eb4c237526ec541d4bd585",
        "265c1041b60c3b72d052fe55a09ba65af12f27010bece3f1d62f6f4240e1314b",
        "b52680bb2ab5f81f2533fc177e59bb758c249ef6cc644da9bab41767f6e95d23",
        "e034f04bc2d4efa5ba834e4d9bb02e6297b88639e8daee54425d29d8c4de20c7",
        "2030f9117a8c54b5655bad76e128e68d08df151ed6481b848972c03d881a8704",
        "723ca887e9e61b0ff5182e055a7d1156910c147bc3a2d35fc985cb2b41beca7c",
        "268bef9c462ad21ec4603ede180feefa59a55b200c967ececa8af95aea9223c1",
        "5a429d1e961246fcd3482174c345eca5080281d0082317ff1ef29eb54b1cecb2",
        "570ced697c2bbcd1e054c07f9f2a4c53519d6f8e474a82b1e7950b31317365c2",
        "94c7dc6ea9eeae0880682d0534a43353168d1dbf04841d72ae3415995c96f4a1",
        "ef95c16c067c0fb2163a0948b2b7817145b540548cde3dc4641bb087164f5846",
        "fa77cb9475b8aa821a7d143fabf1d1e63b07b178847d13e7d3c4af3ce5fea96c",
        "2e407b69870fa98f29ab98feccb69bdc0d94e4c9daec8bd2859d391dc018d611",
        "6998c85fb7e34c69359d775f102881f7ae3c6698147c0aaa707b18fb45dc08bc",
        "655aa28617a32f647f7d49cc585f65a02e0c6bb76a7fafec488ecf75e1d9d190",
        "f774360d98b6e417b5ade8a43988245110880ea1dd45f93afc7980eb6178e162",
        "f836e1c4c5806d7dd8de750dc9b316e2f631de7fc0b9d443ba17c2c4d0dec30e",
        "357771263c199a48bace66b7336d3009f7afc1a5c8db0c54b3741fc85e3fb624",
        "e2340e1374cf3536126243ceade72e740ce78801fd705d63e215c164e4c73993",
        "ccef54aa7bf44104387e77dad96d1beb0c1f99eff1b3c35b274902558320a9c3",
        "c0f10ccdb4b0df2269cd1254b8339cef9bcfc8a5ce961c8b21391a37c397aed0",
        "a180fcee5137358126a453e6a46c4318d6faa602d1b38804e38c350fcd00ae3c",
        "34d520bd57eb489223c3f4f2153f1ca49aeeeec7072e5fc5aa890e99f5d6c22a",
        "0a0b4c170036af3a6841f14b0d57e1a1e72752fe24373c14b1828d77d922a4fd",
        "34e5880f664b7a6daeeb2511834e1ba404626463c6e669a4ba775cc620c8e29c",
        "370da72ec01e354dc8d5e0ab9618d74aaf4a95a06971a03798c4eeb53dc2a764",
        "73c803b48fd08c39757a1ed138dcf79b3799241925164b244d0e5b89497cae68",
        "3ad86bb57a0e054c4728f012ce91f2f18e64f5c8e576b3815a294850568df1d4",
        "ab0fec2f103fd1e0294ffce4cd925087aa51948db73668f6025efe1afbaac560",
        "7ae99ea12402af76f7ed3f6f44dc797fca1537fea2d8e4520a28954c84318e99",
        "bce59d97c88ce3e836d17f6f6f39cb292ad450b0f269ba0d3760684464b250f6",
        "6b51fad10babefc3c8b670cc15412b71a75382d5dc8ac225ad6fb6c5b2022cb9",
        "c5fffaf0e472cef872b3ca2fbc5b86b721bd0780b5aaf215b002bf9080582910",
        "383e5d52c7b5c48fac73ff0b937b9b7042e61ba5f23117ec053bbde8189a1529",
        "a865a9d551e78edc1df2572a3345bcd5e9d933fd8999a9252f2a902c33d4dac1",
        "706a40e280285c9e236f682141385c547031eea0bb54a9c1efe5f0357837da93",
        "92af9826a558784edd8adc2d4f1fae8f7a1b6b63f863940218784dcb41860ea5",
        "32004ed1031f4923450c3144245e0d5b40bd6817d4c09e9530a4029701e08a64",
        "54d801eff5a21649549e1b10d4c44df6b4e52c62a9e03de006f68b976b85e9d0",
        "1a68624701189fad493966687f427be54a29a3c281ccfe077d7b6dccde635af6",
        "e68b4fb6f904a6d36c49d15053007d7ebd2a8a36819fc5574e452e5228463c8e",
        "b0ca6bac162d9b6d9422570393606ecd2ff02f99e16279405084b61e7441ad7c",
        "943a157b0cd3ccf602f596aff135f6e812e082cbb7a3f250771ac030b22bb113",
        "277d0113dafcd2201bb5d4bfdd9016c061b58ebd52ab6318b32cd093854589d6",
        "d815aac6c51725bf5b10c712c850ba2573e7b4ea7cb5b4fc0b404d1ea43cd5c2",
        "2a46b59c0e40bef3ef9309f78eb80ea3da8029935bc99b384037f5593492a465",
        "95c69d8bb138e51605913db398353c5c93f336c031ec17ff5d85025aea00035f",
        "cff213a6e65c4f90cab210c322820b379d1659108f1d7babfd5f9984302d194d",
        "b306b268c613494a7727410c0e8103bcd65929c0d4dd342cd7a7cd156b89cb37",
        "1420254d6c83cf18902cf1c76be190b6d40738e5fae8971c282096aafd7d5ce9",
        "fe691a7a2597888f357975ec1505a08dde857433004134a56cfe59723d7e1d54"
    ];

    // Arena's player (FlicPlayback.ArenaAcd): computed 2026-10-13 by the arena-flic-pairfill-20261013 package's
    // own decoder (scripts/flic_pairfill.py, census_arena.py), which also reproduces both arrays above exactly.
    // MAGE.CEL frames 5 to 14 and 77 of KING.FLC's 90 differ from the format's reading.
    private static readonly string[] MageArenaFrameHashes =
    [
        "31ac74ee14a37ef411b8e5a105dec25babdf1256b5bd1c1d756decb6783a9c50",
        "91a3a344b8aac62ea3d91186dbfe3e6e032f6d816f441881cc5b813398109aa6",
        "54bcf2b906a39ccf97aa49cb9d303f25acc72898ff085a1766a1f7ac14082bf9",
        "0f3b9e712ff0926adb040e49de02c709529199e8f834eb3293f1291b792dff1b",
        "e41b20028677ea7136fa56e3e1cd000c14a2de0a6cf7254941ce7144ddd59335",
        "cba1d08e28b0ba812ac63aa88651bcfe98802170ed08dbacc928ea9b25a39e22",
        "ba91dfa2dfd1f0a85332bc3ec0da914423b82873e87dd6e4487602603e99fe59",
        "8dc09242626498dfe6d1394b5e68785005c8ac22925baccf67fd93eea9e656ba",
        "576bafc13fe135dd1969e73ef4d781c627b52a1a7f9f49f23beeba3f97342edd",
        "1dee508ac44c51a1a8a17d1d3f082c206284accea4c14c76f353bec0df7e3ba0",
        "41870188b9007486475e2a4b39f3f472c5fa9b6a24d20595d53b8c8d9bfc9490",
        "bbf2493b16c46f1d7a2dc243571980da53c00b749bdffb03632dffdcdd146a0b",
        "c67f49321f1b057ed29b707fe39ffd926a881abd01959ea5687db95975f60d9d",
        "eaf08656add276484b8e1b64b44d1781ad26066cc5fd701616b43701bd6f41d9",
        "adab5d1e59f8a5155b828223658fd099e5fa4e4e0fd7447b3bb7fc97d51fb2ed"
    ];
    private static readonly string[] KingArenaFrameHashes =
    [
        "bb3f25b4cb5f06bd199ecb0a291f7c6a40faeba188705e583982c97e062c27cd",
        "bb3f25b4cb5f06bd199ecb0a291f7c6a40faeba188705e583982c97e062c27cd",
        "bb3f25b4cb5f06bd199ecb0a291f7c6a40faeba188705e583982c97e062c27cd",
        "bb3f25b4cb5f06bd199ecb0a291f7c6a40faeba188705e583982c97e062c27cd",
        "bb3f25b4cb5f06bd199ecb0a291f7c6a40faeba188705e583982c97e062c27cd",
        "bb3f25b4cb5f06bd199ecb0a291f7c6a40faeba188705e583982c97e062c27cd",
        "bb3f25b4cb5f06bd199ecb0a291f7c6a40faeba188705e583982c97e062c27cd",
        "bb3f25b4cb5f06bd199ecb0a291f7c6a40faeba188705e583982c97e062c27cd",
        "bb3f25b4cb5f06bd199ecb0a291f7c6a40faeba188705e583982c97e062c27cd",
        "0e827d32e95bf15c81da06ae61cfaed0cc3e3ecd396a45ee91c292208f7dc5fa",
        "819bee736d38cd666fb8ade9a0768f45ffead26b6868829fe440762a79001c78",
        "49bb952d4baaa5c19372d7a76b0c07b2cb6b7ccff41f77b7f12fdd42fc6604d7",
        "d7a5cb894e81cdc93336dbfc5b9e4bb00121355b4fb888cc64893a827a13fff4",
        "011934b7d11b065dfb5858c99277ef850a7b77879fee383207105b864c5d04e5",
        "d786ebccb4489bccc501fc2333aa5a733762603cd614281767316ab4c04d1af2",
        "fe5f592b551a6e873a3632b536df1eb624a1e073083607ef018071660d56e831",
        "d7bf765aafefd2e11d8bde6eb2940921847732b66b29559ad0ae5573b5a82bc4",
        "de01c199a598c511f6bef80028f0ff92320bc21a060efbc8527d9e1f97d942f6",
        "568e6ce7eb0f7100da56f35a0d6059ea73ba9ff1761a05828ca9498b03127a67",
        "40140524dc6adab9daab05ba87f8052a871c6fdf8b266a984eb8c3a6e2744feb",
        "aa11c8e147d4fbd42a7ab22588c33358b6e06c3a0423613a56b15c883829fc4a",
        "e4fd67e4f4be692dba386d7e8c53d75fc49038f42dc960d4105b9c5e47c30875",
        "cb5acf75681be541ef30b9f0218ec36547a411d51e2be64177e6c54cc33ee85f",
        "aefd07ea51d4de3e506ce16ba72f9e0e51bd778764ba280375d1a7c4989c8f4b",
        "5f796ed8a8671bc2faf81b50fd27cba0c32c38dd11c2e1117aa7df83dd351ef9",
        "b5cdc3315d5fd25f9eb7d6c6ef9ebc592210a0a2e1e272ee38049bcfbad98772",
        "fd83a322db31262f80a54dc2908f113fd2458d7b1fd353ba77ab043c03766131",
        "7b13b0cef9f0a2c336870ffd395c0c7f2f3ebbae7c10a5a8cbc401e005b3910c",
        "ac78ef516037e415f3f71c790c4fb476be5b159a559f6bb9a2113641f781276c",
        "83cd140cccd48782ba130311bc5f255c2c76d9dfe7b4ed18f7cda00c9c394695",
        "b15c1d560ec3eef940eb9192ad5a33066977efc559757f5f0de007f9fb4984b7",
        "cfd2786ec016454f041e3e897a7e59c0f87ac69148ac28f0ace688a1a347c813",
        "7ad258f825855d009dba6d9010e500e3ed8aa071e83816265a648cbc317ddbb5",
        "fc7451a11de00f69fbac1c0630f2b54c2dce7373c49f0d0534c2ca36d9f7a556",
        "4798f319d1e38db2d7b2ffa9514d53d360f24c8968d3e3509fa3d041eff01118",
        "27c82ace40a02308a21333a9569d63481ebbec6a49ec8c0d751eeaa5f14c83b6",
        "799faf26b5b1d1dcca5dcc20a132fff295ea8bc1dc6b55b5c0aab43e2c08a02e",
        "02198f1fcf1bad3bffa495aba08c1e89e42fe8ef814a87fb01145c02ef584c06",
        "248a0b33c1f9306be6ac5123d176529ea78026a804415e9cac9aa036e1727f40",
        "d4ee9ebab8cfe9dcd2ef901622c90bf8e77bff52188530af5af461fb099d257d",
        "d79a5f8f5970ffd0156aaf27b9e99f509fe82543cbca44763385cc19722d9a70",
        "54b289ccb44086e7cc6d9c317fe65503a56d55e70fd7ffa665badbbeda349a41",
        "22d45d9282721c3009f5a4a49af75417d71044813ab86272b7123a7310da4439",
        "fa72bdcbeb02d356061a1879875e6866255ba34cb0bdc3b8c7e90e428a2f4481",
        "f71af12644bf6c2a3e50c39ae51076a7cb805b96a10c4a6ce4d2500e7ffdf6fa",
        "d05388d9d6cdfcd37d69afad9470e8a548fbbfe192c9039c9e625726d25b717f",
        "7a2640e0ff07d8be46b6446c06a87a2ba9d44f0f1b6cc9d1894643b2ddd42081",
        "0eff56865c0d1c6e713b54bc48f510818f755eb9cdc0f9f811b180d8074926d1",
        "351ae4ef764305c3b199f565751614e1f84bfb83b1e006845b386faa6ecbced8",
        "4c10d5dabfbc8aecaf05d25c396701c51ef3ec9a17cb6e44b91df8984c94e09d",
        "18c4294fa90a5e82e9c360632637f2be34f2a224318b7cdb4eac6b402b5e5fb1",
        "62b40779a92e9162c1810379f9f4b8569a2987bd1bdd2204f111f487c8c1bb3b",
        "54954d3664b86bfec30cff996dcba7ffdbd89e3932d6ce557d8c1683ad3a05e2",
        "c516682b0919c074244349167903950f0fb2033ef8ed1ec4ab4100eefe6a5a2e",
        "22f8d4f8593d764d7fbad16014819e2587ef73749bdf449c79e3992814fb7128",
        "be96aeb94d03b61024af91c7d52f278cca27d9fc374ecf84e84386d711f7fa3c",
        "208ef4fe041aa193be5127bf9b755d14867bbed2687aaaaf1857a7ea6351c474",
        "c9a5a9d056775d2cd5a263ca4b01a7f8452023362efd7e7610098403ca9d3816",
        "168e4380d1e8ca5de05e9e847ea241438cfe315a612eb765fa700a664fd76876",
        "3d00dbe0f58d824aad6bc9b76f0d73e8c2be905ed709f82b3c76c8b7424a6e97",
        "09af6768a20152dd7c01a61e03598730966f9eb84699c79b0970e1a4f8776830",
        "dd5eb3881cb4c0cea3efd93afce0b0d9af8481380db767f9446e740df37241be",
        "ec0154961471f82caad8966fbd4c2d627ff30960f7dc2eb510e576917c4bd25d",
        "cee78c96562d42059a172d90f15ba739d6665ea881041097852d97885d25974d",
        "0238d4f185d4441a9c06a0e71c3580772f7ebe32a53991845cc0215e7ed648ef",
        "dc112a7f01d89a2f6df3eeec8750c269239158d4e674f61aa32762e008539fd5",
        "81396469b870e7e98424c7ce3456003ffad862681f24c661df3c73db02cbb95d",
        "efd7cf61fdb640aee07155db6163fef9585879f7ea1d70abb2d0b3589b671eca",
        "a33f9ded797ddff251e3bbcca700801567b073e685134e602558f1173bb5a870",
        "bce59d97c88ce3e836d17f6f6f39cb292ad450b0f269ba0d3760684464b250f6",
        "d08d9f0234194078fb00eab37efff56e441bc5cdf4287970ae8f19f45cf5adcd",
        "c5fffaf0e472cef872b3ca2fbc5b86b721bd0780b5aaf215b002bf9080582910",
        "2e8162a492451e74287879d0f1df6810359558fec615366d24576982ff0ff46d",
        "0214d17862375e829c26711a07ecacf145dc463383f429c6140b64905399029d",
        "ce56dde3de04be2321bcd36c40e4492916ff884246517a76edbc8c23f40cc36c",
        "07bfa15170773527ef5472469231a2fb565b99f0effda7ab1db45dae1db49d8f",
        "79dc67c9d07301d8b6a6d170019e2dc7a3fbdc8bb5a407c10881176d5e7e60e9",
        "7afe2e5886d142fbcd1880b5cec7a9eed219f10a8d3709bbc32cdd741669a2a6",
        "b6eb23a3611ba137bd4d099473e24ac9b66c3d84878af28f0a4a06e2f2e29895",
        "d47604c672759078e2c898be723354f45e0ab4e364cf4ccc210ffe9db784585a",
        "d69aa07f05aec77fdc82e63ceab4ac8b94d715e3725a7c1ceea0479d58131297",
        "14a10dd6a191f830ba9be61164b92651c77978c944f85de5532ea72d606de5d1",
        "351923cde4c9a7a5dfc9f07db27bd66eb1f05fbf38a487c9d59c69cb5624f387",
        "48127fded126680653e74745d90e4837933a65b4c266f83688166f8d7c98a8d8",
        "192536a4841fd84ba212677436d9b1e374b1103e8299386ca4676825573464ad",
        "dc56635d1dd61e975501b0fbc859d0dfbcf8d1e14ac5f5127d516f926610ee4b",
        "8d8ce1bfb73ad955c4c5d32d8d55bbcd15d5c8b5be246e91ec5cdae385c8c82b",
        "8b4989ebcb5e7c770efd151fd6bbe6f5d798c2826513a20e62b234f54521ff71",
        "2bb175863ac59dcb414ec58f02583e705675e19dcf0f9ff52de66d91f3c9c6b3",
        "a47e65292b87fa85f8fdd96af5179696913ed552ad35ba008e6be86eb7f32dae"
    ];

    private static readonly (string Name, int Bytes, string SourceHash, int Width, int Height,
        int Frames, int Milliseconds, string[] FrameHashes, string[] ArenaFrameHashes, int ArenaDiffering)[] Fixtures =
    [
        ("MAGE.CEL", 27206, "47314ef76a02f0ed9461098b02807eedef5f4d9e1f7963e21dcb48a4f3898e90",
            110, 119, 15, 71, MageFrameHashes, MageArenaFrameHashes, 10),
        ("KING.FLC", 2061420, "849ef103ca47ed7fe935eb1a1870dbaf860c1dd84ec695aea668bca2889bf524",
            320, 200, 90, 114, KingFrameHashes, KingArenaFrameHashes, 77)
    ];

    /// <summary>
    ///     Checks every display frame, exact integer clock, reverse indexed seeking, EOF, replay and unchanged originals, as
    ///     the format reads the file and as Arena's player draws it; the two differ in exactly the pinned frame count.
    /// </summary>
    /// <param name="fileName">One exact original fixture whose source identity and legacy frame sequence are pinned.</param>
    [Theory]
    [InlineData("MAGE.CEL")]
    [InlineData("KING.FLC")]
    public async Task OriginalAnimationMatchesPriorImplementationWithoutChangingSource(string fileName)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var expected = Assert.Single(Fixtures, fixture => fixture.Name == fileName);
        Assert.Equal(expected.Frames, expected.FrameHashes.Length);
        Assert.Equal(expected.Frames, expected.ArenaFrameHashes.Length);
        Assert.Equal(expected.ArenaDiffering,
            expected.FrameHashes.Zip(expected.ArenaFrameHashes).Count(static pair => pair.First != pair.Second));
        Assert.InRange(2L * Fixtures.Sum(static fixture => fixture.Bytes), 1, MaximumOriginalReadBytes);
        var path = RealAssetPaths.SampleFile(Path.Combine("Builds", OriginalBuild, fileName));
        Assert.SkipWhen(path is null, RealAssetPaths.SkipMessage($"Arena 1994-10-18 {fileName}"));
        Assert.NotNull(path);
        var token = TestContext.Current.CancellationToken;
        await using var original = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read,
            64 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);
        Assert.Equal(expected.Bytes, original.Length);
        var bytes = new byte[expected.Bytes];
        await original.ReadExactlyAsync(bytes.AsMemory(), token);
        Assert.Equal(expected.Bytes, original.Length);
        Assert.Equal(expected.SourceHash, Hash(bytes));
        AssertHeader(bytes, expected.Bytes, expected.Width, expected.Height, expected.Frames, expected.Milliseconds);

        var trackId = $"Arena:1994-10-18:{fileName}:video:0";
        var frameTicks = (long)expected.Milliseconds * TimeSpan.TicksPerMillisecond;
        var durationTicks = frameTicks * expected.Frames;
        var playbacks = new[]
        {
            (Playback: FlicPlayback.Format, Hashes: expected.FrameHashes),
            (Playback: FlicPlayback.ArenaAcd, Hashes: expected.ArenaFrameHashes)
        };
        foreach (var (playback, hashes) in playbacks)
        {
            await using var session = await CreateSessionAsync(bytes, fileName, trackId, playback, token);
            Assert.Equal(TimeSpan.Zero, session.Description.TimelineOrigin);
            Assert.Equal(TimeSpan.FromTicks(durationTicks), session.Description.Duration);
            Assert.Equal(DecodedMediaSeekKind.Indexed, session.Description.SeekKind);
            var track = Assert.Single(session.Description.Tracks);
            Assert.Equal(trackId, track.Id);
            Assert.Equal(DecodedMediaKind.Video, track.Kind);
            Assert.Null(track.Audio);
            Assert.NotNull(track.Video);
            Assert.Equal((expected.Width, expected.Height, expected.Width, expected.Height),
                (track.Video.StoredWidth, track.Video.StoredHeight, track.Video.DisplayWidth, track.Video.DisplayHeight));
            Assert.Null(track.Video.PixelAspect);
            Assert.Equal(new DecodedMediaTrackSelection(trackId, null), session.Selection);
            Assert.Null(await session.ReadAudioAsync(1, token));

            await AssertSequenceAsync(session, hashes, expected.Width, expected.Height, frameTicks, token);
            Assert.Null(await session.ReadVideoAsync(token));
            Assert.Null(await session.ReadVideoAsync(token));

            // Reverse order proves each independently selected slot retains its original palette and exact floor boundary.
            for (var index = expected.Frames - 1; index >= 0; index--)
            {
                var previousGeneration = session.Generation;
                var seek = await session.SeekAsync(new DecodedMediaSeekRequest(
                    TimeSpan.FromTicks(index * frameTicks + frameTicks / 2), session.Selection), token);
                Assert.Equal(index * frameTicks, seek.Position.Ticks);
                Assert.Equal(session.Selection, seek.Selection);
                Assert.True(seek.Generation > previousGeneration);
                Assert.Equal(session.Generation, seek.Generation);
                await AssertFrameAsync(session, hashes[index], expected.Width, expected.Height,
                    index * frameTicks, frameTicks, token);
            }

            var endpoint = await session.SeekAsync(new DecodedMediaSeekRequest(TimeSpan.MaxValue, session.Selection), token);
            Assert.Equal(durationTicks, endpoint.Position.Ticks);
            Assert.Null(await session.ReadVideoAsync(token));
            var replay = await session.SeekAsync(new DecodedMediaSeekRequest(TimeSpan.Zero, session.Selection), token);
            Assert.Equal(TimeSpan.Zero, replay.Position);
            await AssertSequenceAsync(session, hashes, expected.Width, expected.Height, frameTicks, token);
            Assert.Null(await session.ReadVideoAsync(token));
        }

        Assert.Equal(expected.SourceHash, Hash(bytes));
        original.Position = 0;
        await original.ReadExactlyAsync(bytes.AsMemory(), token);
        Assert.Equal(expected.Bytes, original.Length);
        Assert.Equal(expected.SourceHash, Hash(bytes));
    }

    /// <summary>Checks raw source metadata without using either implementation to derive expected timing or geometry.</summary>
    /// <param name="bytes">The exact bounded original bytes.</param>
    /// <param name="length">Pinned encoded length.</param>
    /// <param name="width">Pinned stored width.</param>
    /// <param name="height">Pinned stored height.</param>
    /// <param name="frames">Pinned displayed-frame count, excluding the loop-back block.</param>
    /// <param name="milliseconds">Pinned unsigned header delay.</param>
    private static void AssertHeader(ReadOnlySpan<byte> bytes, int length, int width, int height, int frames, int milliseconds)
    {
        Assert.Equal((uint)length, BinaryPrimitives.ReadUInt32LittleEndian(bytes));
        Assert.Equal((ushort)0xAF12, BinaryPrimitives.ReadUInt16LittleEndian(bytes[4..]));
        Assert.Equal(frames, BinaryPrimitives.ReadUInt16LittleEndian(bytes[6..]));
        Assert.Equal(width, BinaryPrimitives.ReadUInt16LittleEndian(bytes[8..]));
        Assert.Equal(height, BinaryPrimitives.ReadUInt16LittleEndian(bytes[10..]));
        Assert.Equal((ushort)8, BinaryPrimitives.ReadUInt16LittleEndian(bytes[12..]));
        Assert.Equal((uint)milliseconds, BinaryPrimitives.ReadUInt32LittleEndian(bytes[16..]));
    }

    /// <summary>Transfers a strictly bounded adapter to Shared, releasing it if session construction refuses ownership.</summary>
    /// <param name="bytes">Borrowed original bytes, retained unchanged by the test.</param>
    /// <param name="name">The exact original filename.</param>
    /// <param name="trackId">The exact selected occurrence identity.</param>
    /// <param name="playback">Whose drawing the frames reproduce.</param>
    /// <param name="cancellationToken">Current test lifetime.</param>
    /// <returns>The owning decoded session, with at most one retained video sample.</returns>
    private static async Task<DecodedMediaSession> CreateSessionAsync(byte[] bytes, string name, string trackId,
        FlicPlayback playback, CancellationToken cancellationToken)
    {
        var decoder = new FlicDecodedMediaDecoder(bytes, name, trackId, new FlicDecodeLimits
        {
            MaximumEncodedBytes = 2 * 1024 * 1024,
            MaximumCanvasPixels = 320 * 200,
            MaximumFrameBlocks = 91,
            MaximumDecodedBytes = 8L * 1024 * 1024
        }, playback: playback, cancellationToken: cancellationToken);
        try
        {
            return new DecodedMediaSession(decoder, new DecodedMediaSessionLimits
            {
                MaximumRetainedVideoSamples = 1,
                MaximumVideoSampleBytes = 320 * 200 * 4
            });
        }
        catch
        {
            await decoder.DisposeAsync();
            throw;
        }
    }

    /// <summary>Checks the complete forward display sequence without retaining prior decoded samples.</summary>
    /// <param name="session">The owning decoded session aligned to its beginning.</param>
    /// <param name="hashes">Pinned prior-implementation RGBA digests in displayed order.</param>
    /// <param name="width">Pinned canvas width.</param>
    /// <param name="height">Pinned canvas height.</param>
    /// <param name="frameTicks">Exact unsigned header milliseconds converted to integer ticks.</param>
    /// <param name="cancellationToken">Current test lifetime.</param>
    /// <returns>Completion after every sample has been checked and released.</returns>
    private static async Task AssertSequenceAsync(DecodedMediaSession session, string[] hashes, int width, int height,
        long frameTicks, CancellationToken cancellationToken)
    {
        for (var index = 0; index < hashes.Length; index++)
        {
            await AssertFrameAsync(session, hashes[index], width, height, index * frameTicks, frameTicks, cancellationToken);
        }
    }

    /// <summary>Checks all RGBA bytes and exact timing before returning Shared's retained sample capacity.</summary>
    /// <param name="session">The owning decoded session aligned to the required frame.</param>
    /// <param name="expectedHash">The verified prior implementation's full RGBA digest.</param>
    /// <param name="width">Pinned canvas width.</param>
    /// <param name="height">Pinned canvas height.</param>
    /// <param name="timestampTicks">Exact expected frame timestamp.</param>
    /// <param name="durationTicks">Exact expected display duration.</param>
    /// <param name="cancellationToken">Current test lifetime.</param>
    /// <returns>Completion after assertions and unconditional sample retirement.</returns>
    private static async Task AssertFrameAsync(DecodedMediaSession session, string expectedHash, int width, int height,
        long timestampTicks, long durationTicks, CancellationToken cancellationToken)
    {
        await using var sample = Assert.IsType<DecodedVideoSample>(await session.ReadVideoAsync(cancellationToken));
        Assert.Equal((width, height), (sample.Image.Width, sample.Image.Height));
        Assert.Equal(width * height * 4, sample.Image.Pixels.Length);
        Assert.Equal(expectedHash, Hash(sample.Image.Pixels.Span));
        Assert.Equal(timestampTicks, sample.Timestamp.Ticks);
        Assert.Equal(durationTicks, sample.Duration.Ticks);
        Assert.Equal(session.Generation, sample.Generation);
    }

    /// <summary>Identifies complete source or decoded bytes without making another payload copy.</summary>
    /// <param name="bytes">The borrowed bytes to hash.</param>
    /// <returns>The lowercase SHA256 digest used by the accepted legacy baseline receipt.</returns>
    private static string Hash(ReadOnlySpan<byte> bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
}
