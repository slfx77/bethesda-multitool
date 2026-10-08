using System.Buffers.Binary;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using BethesdaMultitool.CLI.Rendering.Npc;
using BethesdaMultitool.Core.Formats.Bsa.Extraction;
using BethesdaMultitool.Core.Formats.Bsa.Models;
using BethesdaMultitool.Core.Formats.Esm.Plugin.AssetPacking;
using BethesdaMultitool.Core.Formats.FaceGen.Egm;
using BethesdaMultitool.Core.Formats.FaceGen.Tri;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.FaceGen;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.FaceGen.Egm;

/// <summary>
///     The retail New Vegas EGM corpus through the production read path (<see cref="MeshArchiveSet" />,
///     <see cref="EgmRenderSource" />, <see cref="EgmReader" />) and the production evaluators, against digests computed
///     independently of BMT.
/// </summary>
/// <remarks>
///     <para>
///         The census is every <c>.egm</c> entry in <c>Fallout - Meshes.bsa</c>: 275, all on basis key 2001060901 (the DLC
///         and update archives hold none). The paired corpus is every <c>meshes\characters\head\*.tri</c> with an
///         <c>.egm</c> sibling: 28 pairs with 50 symmetric and 30 asymmetric modes each, 2,240 modes in all, and no head
///         EGM without its TRI. These are the 28 pairs of <c>docs/formats/egm-domain-validation.md</c> (its three SHA-256
///         anchors are rows here). Until P71 this class read an external manifest named by <c>BMT_EGM_PAIR_ROOT</c> and
///         <c>BMT_EGM_PAIR_MANIFEST</c>; the corpus now comes from the retail archive itself.
///     </para>
///     <para>
///         Every expected value was produced by <c>TestOutput/egm-production-switch-20261008/scripts/egm_digests.py</c>,
///         which reads the archive with its own BSA reader and evaluates the retired legacy arithmetic in numpy float32,
///         one rounded multiply and add per component in source mode order, and was then checked digest for digest by a
///         numpy-free binary64-then-round evaluation (<c>crosscheck_pure.py</c>: 112 of 112 agree). A digest is the SHA-256
///         of the result as little-endian float32 bytes. No BMT code produced them. The archive file itself is not pinned:
///         the installed 1.4 archive and the staged 2022 Steam build give identical values.
///     </para>
///     <para>
///         Coefficients: dense symmetric <c>k * 7919 mod 2001</c> and dense asymmetric <c>k * 104729 mod 2001</c>, each
///         mapped to <c>(v - 1000) / 1000</c>, with 2^-24 at symmetric 3 and asymmetric 5 (below the 1e-7 cutoff, skipped)
///         and -2^-23 at symmetric 7 (above it, used); sparse is the previous corpus test's set. The in-place digest starts
///         from base coordinates <c>((i * 37) mod 1000) / 64 - 7.8125</c> over the TRI's V vertices, the attached-part
///         destination size. The four evaluations reject a reader or evaluator that reorders modes or families, sums
///         before adding (in place), applies the cutoff with the wrong comparison, or reads any mode payload differently.
///     </para>
/// </remarks>
[Trait("Category", TestCategories.BucketB)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class EgmCorpusTests
{
    private const string HeadFolder = @"meshes\characters\head\";
    private const uint FalloutNewVegasBasis = 2001060901;
    private const int CensusCount = 275;
    private const string CensusSha256 = "24DE4FFA8EC7180768A6F67AF472457A32049A1A5543A2F6CF90244D8AB3D224";

    private static readonly float[] DenseSymmetric = Dense(50, 7919, (3, 1f / 16777216f), (7, -1f / 8388608f));
    private static readonly float[] DenseAsymmetric = Dense(30, 104729, (5, -1f / 16777216f));
    private static readonly float[] SparseSymmetric = Sparse(50, 0.125f, -0.25f);
    private static readonly float[] SparseAsymmetric = Sparse(30, -0.5f, 0.25f);

    private static readonly PairExpectation[] Pairs =
    [
        new("eyelefthuman",
            "AB68E44B6227585116093E461562812A444466B1F648F192FA1612263A10019B",
            "2786DD9EE171CC50FF25714C02BEC4031AA81B18B0E2914A478A82C4F02D5915",
            49, 196, 245, 117984,
            "D607D40F7B2B562429E492791453CDCBEA1AC914B7B230DF8013532AD6592BA3",
            "CFC79209923618B3B6CBCED092764D7AB7DBADCC40D82907C206E4CDFAA6CA32",
            "EB44125A803B1542475870C7E904E18F0384483A0018457F2E47114110F31093",
            "4176A1381876F5300318AE0D930F40AF95D7DB63653646D049756CD1580E5CA2",
            "20B7DE637A1BE8DC241DB647381C083181629453BAE03A118791940D4EA9B2CE"),
        new("eyelefthumanchild",
            "1B19E5F241CB8B1315D970CC4226ADD7F75D1C88E59FB160190A5E1AAE516B59",
            "2786DD9EE171CC50FF25714C02BEC4031AA81B18B0E2914A478A82C4F02D5915",
            49, 196, 245, 117984,
            "D607D40F7B2B562429E492791453CDCBEA1AC914B7B230DF8013532AD6592BA3",
            "CFC79209923618B3B6CBCED092764D7AB7DBADCC40D82907C206E4CDFAA6CA32",
            "EB44125A803B1542475870C7E904E18F0384483A0018457F2E47114110F31093",
            "4176A1381876F5300318AE0D930F40AF95D7DB63653646D049756CD1580E5CA2",
            "20B7DE637A1BE8DC241DB647381C083181629453BAE03A118791940D4EA9B2CE"),
        new("eyelefthumanchildfemale",
            "7EEFC4D24777D21780C9F734F3AA7FE6F6C05A3348A88A8665CB67C49BA4FB0D",
            "22233DD14FC4904F29357203C371791774A37E18E2316A97983F48C2915C8460",
            49, 196, 245, 117984,
            "80D4CC83151BD53A4210A70234EB98F7BF4887F20D2FE882A7188124FC3BB7F8",
            "39708E2381A07A3E84EDDC792B455D60018B10F17D4518431F99641F3DD976D5",
            "8A5CE1C0B67F266C82DE6DEA937A7ADECB962267D7960C5F1E4D0708BFA90FCE",
            "ECE4F55D9549893ADD897A9FD29898608B9028B824D7467F87D9DF904E3A9286",
            "D19DEBC0A87AFE7BD530668284D174F66D41C8D3D14F73AD1E4A49F2C577D31B"),
        new("eyelefthumanfemale",
            "B3D058E0B0808081A87F07899086165D6A5498B882717E8040F2D9DF9B6D5B8B",
            "EF93F8C74E51BB4FC9DA6F707635E6CF8B6B89B3C6C42387360C37FB46DE2F98",
            49, 196, 245, 117984,
            "0AD2339DEC9DF84BC007C447A28A94736EAF59F51921B677EE253C61663E4395",
            "0B3CED5BA7BC2E490F636A985B179D0FF8ACB2920DBF0BDA198416EB4024FDCD",
            "1C8368825C9963AE899071E1A2E169B7A8569562ACEE6E3D45387A2BA640E3CD",
            "F36F903B55F59583D69B6E28B4D2F8BAE527FA574BC2F924FE61222DD2B5ABF6",
            "3811BFE7E384B8E8FDDE8BEBD3CC514BD54A39F9487D8F56CBCA13BF8A1C0D06"),
        new("eyerighthuman",
            "50AB3DF4C932DFC658C534B7C3C604C461237D07E7334BAC9020588404B92CD3",
            "10FE52FF3121E0C37D82B831C6AECFEBAC38D9E455CFBEA9C40CFFF90FE0C66D",
            49, 196, 245, 117984,
            "B576950E295E312309005EF783E441278AA74E689363F9A01265F6221C98EB55",
            "03EDE9B059EFE19EE6BA545DA98690A4FFCC000C760A76CB52FC54D127F81016",
            "FB4DF03EEEB05E012B7B22D0586E0E4B36087EB3A9D8B9B0BF4A6BFAC385EE9F",
            "36866BE0166A870E6B6C105F24DA4D29E40B791C0E8516999DD26DA077C8240B",
            "701E6AD745AFD1A66A88439A0E43B5877D6819D2E4341E1E01F3323BA0399284"),
        new("eyerighthumanchild",
            "188B897E5E53159F16FE0D676E3C22F24AC00E7BE1179EB2A0C7E989810E576A",
            "10FE52FF3121E0C37D82B831C6AECFEBAC38D9E455CFBEA9C40CFFF90FE0C66D",
            49, 196, 245, 117984,
            "B576950E295E312309005EF783E441278AA74E689363F9A01265F6221C98EB55",
            "03EDE9B059EFE19EE6BA545DA98690A4FFCC000C760A76CB52FC54D127F81016",
            "FB4DF03EEEB05E012B7B22D0586E0E4B36087EB3A9D8B9B0BF4A6BFAC385EE9F",
            "36866BE0166A870E6B6C105F24DA4D29E40B791C0E8516999DD26DA077C8240B",
            "701E6AD745AFD1A66A88439A0E43B5877D6819D2E4341E1E01F3323BA0399284"),
        new("eyerighthumanchildfemale",
            "AB117B1BA52B7F87288E4EE269BAC81D8AEE8E76B781CA028455C6CD4DD1B8F5",
            "1F1A8D7E109BCF1138C42769F806EDF22EB2EB58DC049BB21944A5DF0F6B2B55",
            49, 196, 245, 117984,
            "EFD1833C1C8E83CDAEDEF2816D3A70E9361B0C4C642E53A504BF5D81F92CDE20",
            "E3F42FC39B013EF059BA1BB0CE30FAA7A7B84240036D28CB4ABDEA252AEE9B8A",
            "F0E1F7AA7895F572229C5EF4AE43C277DA3191FCEE60E056479379040E4263EA",
            "0ACCBD26C714F86ED3FC20D4082FA6C8B011EC002144BD97643EDFCF75253261",
            "4B3AEE6D04F09A591C459EE4BD6C6B1537FF6AAFC988BEA190F333D7D4492EDA"),
        new("eyerighthumanfemale",
            "B3DAA92693986F0B8EE08538AB41173855AA89E93E45B3E2840DCBCA97F3BC82",
            "F7242258814E10BE96BA26EB424130EEA8B4E033042A0A0E118A90716BAB96E9",
            49, 196, 245, 117984,
            "560DDD4CD29262C2B206D4DEC1C024682D6BBF0EC0BB5D1CB96DC1EF439D7E75",
            "C1637825B6C9B3A4B44291FF711F05331A9A645C223F53B1A376FE8BB6ACC794",
            "A443B7F7794FA18578897E637395977FB4A165722372AC8ADDF395B5ECAE2E72",
            "CDCEE8AA518CDD25B35D10EC7E3206AC3C48BC1900343912A5932B7F2A7F8C1C",
            "6BC46FC8672DBEDF9DB891B8CE89E02802F5D16253E0F56B0E96620BB73EA304"),
        new("headchild",
            "3A3455DE5FFF3ADA77064199E5484A2EC8875F050CFDF54484CFA9702019D0D3",
            "C83A1BD794232EDCC77FE5A6E630B1BDA3FC16DEB83137323B8860734E71FCD0",
            1211, 238, 1449, 695904,
            "1FB09B4E0F6B670D6AF5C8469C2C8D97F733A0C216F9A36B5CC47B6CFF4EC054",
            "CCE01AC698BAF7DDF94825573A03E78E9B5E7548B6D4C8F7E723E37A750DAE3F",
            "7F73BFC31BD23543FF1F1B6D122376B381440DFE72A0A979D39C852BB9FFE4FA",
            "3FE453E5E9992CCE734468ED1CD70371FF6B5706A2EBC9E9D06A6E9F5667302D",
            "94724D13C80E55B627796FF096FDF81C2BE4115255B087B4AFA853B3833C0016"),
        new("headchildfemale",
            "155B444F9798D35B7329564F88F37D4433E52AE37281ABD907B4B230BACD4170",
            "796E512C82240BE529B5933C490F64862E432D3112A8C5E017BCB649A1AA0121",
            1211, 1078, 2289, 1099104,
            "3233BA59DB3885F74A9223C3F56F46C6850AD536875B0F39F221B23E79E6AA21",
            "900FBD3FADA73DDCD8D31FB68A54E5416F100AD39A04074369E6E87750FA9A34",
            "8B59CFE29ED2E70A78C022FBB306F6BA2E67B84BDCD99B289CAFA0BBC51A32B7",
            "8B297258C760D553903E515EAB9CDB1337F5B7B74E3A9DFC1272FB3C86B4E6D4",
            "A365C96FA7E7FDF527CDCBF28FB26CB58E5A871E36F2260C63B49E4F0A556E82"),
        new("headfemale",
            "399202686AE3341E5B2D02F8A50C9B918C72B03FECE0664503CE4179465C67B1",
            "796E512C82240BE529B5933C490F64862E432D3112A8C5E017BCB649A1AA0121",
            1211, 1078, 2289, 1099104,
            "3233BA59DB3885F74A9223C3F56F46C6850AD536875B0F39F221B23E79E6AA21",
            "900FBD3FADA73DDCD8D31FB68A54E5416F100AD39A04074369E6E87750FA9A34",
            "8B59CFE29ED2E70A78C022FBB306F6BA2E67B84BDCD99B289CAFA0BBC51A32B7",
            "8B297258C760D553903E515EAB9CDB1337F5B7B74E3A9DFC1272FB3C86B4E6D4",
            "A365C96FA7E7FDF527CDCBF28FB26CB58E5A871E36F2260C63B49E4F0A556E82"),
        new("headghoul",
            "8608659719B9533BCD0428FA525F2DD0091B39A6ABF2D8EEC459DFE899FBC3A4",
            "C83A1BD794232EDCC77FE5A6E630B1BDA3FC16DEB83137323B8860734E71FCD0",
            1211, 238, 1449, 695904,
            "1FB09B4E0F6B670D6AF5C8469C2C8D97F733A0C216F9A36B5CC47B6CFF4EC054",
            "CCE01AC698BAF7DDF94825573A03E78E9B5E7548B6D4C8F7E723E37A750DAE3F",
            "7F73BFC31BD23543FF1F1B6D122376B381440DFE72A0A979D39C852BB9FFE4FA",
            "3FE453E5E9992CCE734468ED1CD70371FF6B5706A2EBC9E9D06A6E9F5667302D",
            "94724D13C80E55B627796FF096FDF81C2BE4115255B087B4AFA853B3833C0016"),
        new("headghoulfemale",
            "274607BB63CCFB185BE211E390DDF8FCF9C4FA387800DC520E560929E78A8309",
            "796E512C82240BE529B5933C490F64862E432D3112A8C5E017BCB649A1AA0121",
            1211, 1078, 2289, 1099104,
            "3233BA59DB3885F74A9223C3F56F46C6850AD536875B0F39F221B23E79E6AA21",
            "900FBD3FADA73DDCD8D31FB68A54E5416F100AD39A04074369E6E87750FA9A34",
            "8B59CFE29ED2E70A78C022FBB306F6BA2E67B84BDCD99B289CAFA0BBC51A32B7",
            "8B297258C760D553903E515EAB9CDB1337F5B7B74E3A9DFC1272FB3C86B4E6D4",
            "A365C96FA7E7FDF527CDCBF28FB26CB58E5A871E36F2260C63B49E4F0A556E82"),
        new("headhuman",
            "6262171EC744CF58EE7CF4E1FBE18482A8D589B948E6C968FF6CAAA8712C227C",
            "C83A1BD794232EDCC77FE5A6E630B1BDA3FC16DEB83137323B8860734E71FCD0",
            1211, 238, 1449, 695904,
            "1FB09B4E0F6B670D6AF5C8469C2C8D97F733A0C216F9A36B5CC47B6CFF4EC054",
            "CCE01AC698BAF7DDF94825573A03E78E9B5E7548B6D4C8F7E723E37A750DAE3F",
            "7F73BFC31BD23543FF1F1B6D122376B381440DFE72A0A979D39C852BB9FFE4FA",
            "3FE453E5E9992CCE734468ED1CD70371FF6B5706A2EBC9E9D06A6E9F5667302D",
            "94724D13C80E55B627796FF096FDF81C2BE4115255B087B4AFA853B3833C0016"),
        new("headold",
            "28ABB17C8900022E879B49BAD4EFE1418B7C3D5397AE6D0B37DEA926E2354F1F",
            "C83A1BD794232EDCC77FE5A6E630B1BDA3FC16DEB83137323B8860734E71FCD0",
            1211, 238, 1449, 695904,
            "1FB09B4E0F6B670D6AF5C8469C2C8D97F733A0C216F9A36B5CC47B6CFF4EC054",
            "CCE01AC698BAF7DDF94825573A03E78E9B5E7548B6D4C8F7E723E37A750DAE3F",
            "7F73BFC31BD23543FF1F1B6D122376B381440DFE72A0A979D39C852BB9FFE4FA",
            "3FE453E5E9992CCE734468ED1CD70371FF6B5706A2EBC9E9D06A6E9F5667302D",
            "94724D13C80E55B627796FF096FDF81C2BE4115255B087B4AFA853B3833C0016"),
        new("headoldfemale",
            "FFBF4DFE51A577A8305F3B23F25585627C97C2687C0FF0E392D799C603D1F9DF",
            "796E512C82240BE529B5933C490F64862E432D3112A8C5E017BCB649A1AA0121",
            1211, 1078, 2289, 1099104,
            "3233BA59DB3885F74A9223C3F56F46C6850AD536875B0F39F221B23E79E6AA21",
            "900FBD3FADA73DDCD8D31FB68A54E5416F100AD39A04074369E6E87750FA9A34",
            "8B59CFE29ED2E70A78C022FBB306F6BA2E67B84BDCD99B289CAFA0BBC51A32B7",
            "8B297258C760D553903E515EAB9CDB1337F5B7B74E3A9DFC1272FB3C86B4E6D4",
            "A365C96FA7E7FDF527CDCBF28FB26CB58E5A871E36F2260C63B49E4F0A556E82"),
        new("mouthhuman",
            "898B57ABB60A4706DA6C706B3950BFCECF91F5D6597CCC612CCED158C67CD744",
            "C8F73339135D454623170B2FE684FFBEDB7C4861D45777E2285B696205C78CD6",
            27, 0, 27, 13344,
            "3B008294D2CB416E43472BFCECC9830426782B8FCAB6EE57E7D96BACBC72D364",
            "AF482F974F983A4664ABF7FCBFF9857C63B9660407827AB70CF33C99E8556597",
            "6502EDF557C11BB25E17F3FEB4141FCCFCC11BA97ECD6345F02E6AD7A2E7C54E",
            "F6D35C9111ED548AA05586622813C9339F8469743A99AE207575E54540A0FC4C",
            "4BC825D11C82E67DCD2C224A4AAB6406B946AF48A8AC5D29063DE03057AAFB4C"),
        new("mouthhumanchild",
            "898B57ABB60A4706DA6C706B3950BFCECF91F5D6597CCC612CCED158C67CD744",
            "C8F73339135D454623170B2FE684FFBEDB7C4861D45777E2285B696205C78CD6",
            27, 0, 27, 13344,
            "3B008294D2CB416E43472BFCECC9830426782B8FCAB6EE57E7D96BACBC72D364",
            "AF482F974F983A4664ABF7FCBFF9857C63B9660407827AB70CF33C99E8556597",
            "6502EDF557C11BB25E17F3FEB4141FCCFCC11BA97ECD6345F02E6AD7A2E7C54E",
            "F6D35C9111ED548AA05586622813C9339F8469743A99AE207575E54540A0FC4C",
            "4BC825D11C82E67DCD2C224A4AAB6406B946AF48A8AC5D29063DE03057AAFB4C"),
        new("mouthhumanchildfemale",
            "898B57ABB60A4706DA6C706B3950BFCECF91F5D6597CCC612CCED158C67CD744",
            "E0F32AC13E3367F79618A600D05CD35F341EF52757B9D150E0983E213ABCBEA9",
            27, 0, 27, 13344,
            "AA39F09E099E4E6F27A73FD6AA850B33EC80742E3006922634EA86239597D90C",
            "C983E7AA72CD5883B0E15102951B28582FA640E45A78F0221FB9A6CEDDC3F299",
            "9CC6D6E1D751D7ED71E23E88FFD8DCF043C30C2A2A0A6CA0790ED885930FBE86",
            "9D960A35C6C13911DD85510FF2B68586BE376CCA15920F6832247C5F7F05C302",
            "081BFCF2A37AA85189A857C2FC61B96D58690CCD226F21859CD7CA07FE50B77B"),
        new("teethlowerhuman",
            "0336DF3EEF0F45841186712D29D3235F2DFB1C8D00F731C1A7D999D57CB46E76",
            "A00F4513472BB92C1D05A62A176262385E808988D4839714C20AB0B42CB5DF57",
            14, 0, 14, 7104,
            "92477602746D81A0E3B6C86CF5BE5E8777E22C489D0ADA4D4D090C0EE32B0D04",
            "CB64DAFBFA681BED77CDE164BEB3C059093BD839034DE5DE6115E779ED35E6CE",
            "60931DF6BE06C3609238B486EBE0CE1C46F4A7B04B1C6E5EF565254EF44FD3D2",
            "7364C0E2632DF0B0E6AC0DABDB1A3458A66C746E56264CE093B042EA4BE6610E",
            "EEC5807A60463909C72A0FDA1CE7C14EAB121366FB71C75DD8942EDE279A4B40"),
        new("teethlowerhumanchild",
            "B5FAFD532645A32FD353EF9234E46F976E372CC515AC908747E463AEB53F8753",
            "A00F4513472BB92C1D05A62A176262385E808988D4839714C20AB0B42CB5DF57",
            14, 0, 14, 7104,
            "92477602746D81A0E3B6C86CF5BE5E8777E22C489D0ADA4D4D090C0EE32B0D04",
            "CB64DAFBFA681BED77CDE164BEB3C059093BD839034DE5DE6115E779ED35E6CE",
            "60931DF6BE06C3609238B486EBE0CE1C46F4A7B04B1C6E5EF565254EF44FD3D2",
            "7364C0E2632DF0B0E6AC0DABDB1A3458A66C746E56264CE093B042EA4BE6610E",
            "EEC5807A60463909C72A0FDA1CE7C14EAB121366FB71C75DD8942EDE279A4B40"),
        new("teethlowerhumanchildfemale",
            "B5FAFD532645A32FD353EF9234E46F976E372CC515AC908747E463AEB53F8753",
            "05A3C9248983D4332967CF8021E27AB5A31F244122680493D638D828396AAC4E",
            14, 0, 14, 7104,
            "BE69ABC87A8A36F039BFAAA6D10B95AF61D6AD833F337F5C57F53D4CDA713B83",
            "27B435B930584ADD61A96AF9ADC2413A6DF7719123D2AC57F56857179EDA7345",
            "3627F7CAE03687CED033330F941E5AB417B138A7AB6CD716EE12A3811C8A9375",
            "FFFA88C8D8B6FFC44503638A678AB19CD85B0A573DAFF3EE1C3E82827A93B4AB",
            "1271C9E4D6BC8396BFB15887B73F25460950206B98AA07C64136A5A59AA4414E"),
        new("teethupperhuman",
            "328D3D6C53D1D01D376AED350FCC627206770E1CFB1142A963DE0A3F42986574",
            "560DE301BE012DF6A9A46D7F7746E5522121C4722DC30DEBAF0D5364E91525E6",
            14, 0, 14, 7104,
            "574FE2867A68423621273E09CB30FCF5695F36BB7BC147930D38AE405CA65E4D",
            "38CD571D1E63266244EC515480E78A71621107F917571AE7C4BE787CBBF4887F",
            "C9A579A6207133CECF297B77CFB40A7258B30FA1CFF63CB218E6B5AEE7920132",
            "B99BFC97542C968E7F17A13F629462BE0838CD52FA13190B5E4DF6BD75CB1A11",
            "94189D3C2C7FCD6ADD17F6DB782854ADC2F72F856D80BE1DD15DA2A362536F94"),
        new("teethupperhumanchild",
            "328D3D6C53D1D01D376AED350FCC627206770E1CFB1142A963DE0A3F42986574",
            "560DE301BE012DF6A9A46D7F7746E5522121C4722DC30DEBAF0D5364E91525E6",
            14, 0, 14, 7104,
            "574FE2867A68423621273E09CB30FCF5695F36BB7BC147930D38AE405CA65E4D",
            "38CD571D1E63266244EC515480E78A71621107F917571AE7C4BE787CBBF4887F",
            "C9A579A6207133CECF297B77CFB40A7258B30FA1CFF63CB218E6B5AEE7920132",
            "B99BFC97542C968E7F17A13F629462BE0838CD52FA13190B5E4DF6BD75CB1A11",
            "94189D3C2C7FCD6ADD17F6DB782854ADC2F72F856D80BE1DD15DA2A362536F94"),
        new("teethupperhumanchildfemale",
            "328D3D6C53D1D01D376AED350FCC627206770E1CFB1142A963DE0A3F42986574",
            "45712AF5C6F0D7609CE444FD621F223DCFC3DA9CABB2E54F81163C5B09819511",
            14, 0, 14, 7104,
            "E8789683A2BDD52C2E1A21D84DFA203CE0E9D6E470DE72351DE08662251281ED",
            "493D2BC41E5966A7A677782EA5A5E5CB78C6C374366CAE29B31023DB36D8D924",
            "4CD3237D77B551926DA925D34E1C47F6788F8470EF4A387852DDB900CD0D09C0",
            "93B7161ECD6B3984A85A4102CC36A81BF1FB9D30ED2541511F58C43F7CD7FFE1",
            "D1DB71D33D540864D9896EF937B93CC038CE08A9F48C464A6EC6C802C5D21790"),
        new("tonguehuman",
            "8C5105369F0EFB1D9E009B1CC7D5C8CCA6E44254FAAF26B941527A476780E38C",
            "41C94B60C2FFCAD7B33AE3229A2DC083544CF0EE1CA921AA4F73E87EC3EFBA8B",
            27, 0, 27, 13344,
            "11CCF0D621457273817630A5293380C80FDE342E8E76930044DC0653FD5A3AA2",
            "928C98CF2D17682F570FB253135534EE7D6A41EA7E6A82284FF5D97E744776B1",
            "74E7F023E152861AB762A427C891F7B8FD49607ADAAEF48F27A87B16655D13B1",
            "AE80A7F083C48614F75FE1771E432BD7BA2F6C9A8BAA1328621B6C07CB3FC4AD",
            "02740AAEFEA616CDFB2FE660A806033FB0D04E3B934079807901BE3EA990B8F9"),
        new("tonguehumanchild",
            "8C5105369F0EFB1D9E009B1CC7D5C8CCA6E44254FAAF26B941527A476780E38C",
            "41C94B60C2FFCAD7B33AE3229A2DC083544CF0EE1CA921AA4F73E87EC3EFBA8B",
            27, 0, 27, 13344,
            "11CCF0D621457273817630A5293380C80FDE342E8E76930044DC0653FD5A3AA2",
            "928C98CF2D17682F570FB253135534EE7D6A41EA7E6A82284FF5D97E744776B1",
            "74E7F023E152861AB762A427C891F7B8FD49607ADAAEF48F27A87B16655D13B1",
            "AE80A7F083C48614F75FE1771E432BD7BA2F6C9A8BAA1328621B6C07CB3FC4AD",
            "02740AAEFEA616CDFB2FE660A806033FB0D04E3B934079807901BE3EA990B8F9"),
        new("tonguehumanchildfemale",
            "8C5105369F0EFB1D9E009B1CC7D5C8CCA6E44254FAAF26B941527A476780E38C",
            "62A647C20F0B3CCB24884A89A204081516112BC3FD365E778E98E1B08E96C292",
            27, 0, 27, 13344,
            "490047499AEAC10AFA0B506C55BB24DA067D3411EAFDBF981EA1B4E95BEC50CE",
            "2DF68F2BA0721DF024B7E57092BE2D6E5A34E4157F47C788C2F8FD2658F63C05",
            "9420D58CC3FCB27FA996D894447F3E9E8580FDB03BB752C6DCEFACEC6C87BC03",
            "FD40E12D7F5F72A418D3ED9FA325E0ABD0DE4E0D1A4334C2614B146C37A3357E",
            "2757736838E752D008B61E3608F37B58D42D97122B24BB9BD4F1A9B10C3D0A24"),
    ];

    /// <summary>Requires the explicit real-asset opt-in.</summary>
    public EgmCorpusTests() => BucketBTestGuard.SkipUnlessEnabled();

    /// <summary>The 28 pair names, one theory case each.</summary>
    public static TheoryData<string> PairNames
    {
        get
        {
            var data = new TheoryData<string>();
            foreach (var pair in Pairs)
            {
                data.Add(pair.Name);
            }

            return data;
        }
    }

    /// <summary>
    ///     Every EGM in the archive passes the strict reader with the one basis key, and the archive holds exactly the
    ///     independent census (275 paths and their content hashes). Rejects a strict profile that would refuse a retail
    ///     file, which after P71 would fail that actor's render instead of morphing it.
    /// </summary>
    [Fact]
    public void EveryArchiveEgmPassesTheStrictReader()
    {
        using var extractor = new BsaExtractor(RequireArchive());
        var lines = new StringBuilder();
        var count = 0;
        foreach (var record in extractor.Archive.AllFiles
                     .Where(static file => file.FullPath.EndsWith(".egm", StringComparison.OrdinalIgnoreCase))
                     .OrderBy(static file => file.FullPath.ToLowerInvariant(), StringComparer.Ordinal))
        {
            var document = EgmReader.Read(extractor.ExtractFile(record), TestContext.Current.CancellationToken);
            Assert.Equal(FalloutNewVegasBasis, document.BasisKey);
            lines.Append(record.FullPath.ToLowerInvariant()).Append('\t').Append(document.SourceHash).Append('\n');
            count++;
        }

        Assert.Equal(CensusCount, count);
        Assert.Equal(CensusSha256, Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(lines.ToString()))));
    }

    /// <summary>
    ///     The head folder pairs exactly the 28 expected names, holds no unpaired EGM, and their strict documents carry
    ///     2,240 modes. Rejects a census that silently drops or adds a pair.
    /// </summary>
    [Fact]
    public void HeadFolderHoldsTheTwentyEightPairsAndTheirModes()
    {
        using var extractor = new BsaExtractor(RequireArchive());
        var head = extractor.Archive.AllFiles.Select(static file => file.FullPath.ToLowerInvariant())
            .Where(static path => path.StartsWith(HeadFolder, StringComparison.Ordinal) &&
                                  path.IndexOf('\\', HeadFolder.Length) < 0)
            .ToHashSet(StringComparer.Ordinal);
        var paired = head.Where(static path => path.EndsWith(".tri", StringComparison.Ordinal))
            .Select(static path => path[..^4])
            .Where(stem => head.Contains(stem + ".egm"))
            .Select(static stem => stem[HeadFolder.Length..])
            .Order(StringComparer.Ordinal)
            .ToArray();
        Assert.Equal(Pairs.Select(static pair => pair.Name).Order(StringComparer.Ordinal), paired);
        Assert.DoesNotContain(head, path => path.EndsWith(".egm", StringComparison.Ordinal) &&
                                            !head.Contains(path[..^4] + ".tri"));
        var modes = 0;
        foreach (var name in paired)
        {
            var record = Assert.IsType<BsaFileRecord>(extractor.Archive.FindFile(HeadFolder + name + ".egm"));
            var document = EgmReader.Read(extractor.ExtractFile(record), TestContext.Current.CancellationToken);
            modes += document.SymmetricModes.Count + document.AsymmetricModes.Count;
        }

        Assert.Equal(2240, modes);
    }

    /// <summary>
    ///     One pair through the production path: the strict document from <see cref="NpcMeshHelpers.LoadAndCacheEgm" />
    ///     reproduces the source and mode payload hashes; the pre-skin evaluator gives the independent dense,
    ///     symmetric-only and sparse digests; <see cref="FaceGenMeshMorpher.Apply" /> gives the independent in-place
    ///     digest; the frozen C# oracle agrees bit for bit; and the diagnostic shape domain still agrees with the pre-skin
    ///     result on the sparse coefficients, as the previous corpus test required.
    /// </summary>
    /// <param name="name">The pair's file stem in the head folder.</param>
    [Theory]
    [MemberData(nameof(PairNames))]
    public void PairMatchesIndependentDigestsThroughTheProductionPath(string name)
    {
        var expected = Pairs.Single(pair => pair.Name == name);
        var archive = RequireArchive();
        var egmPath = HeadFolder + name + ".egm";
        var cache = new Dictionary<string, EgmRenderSource>(StringComparer.OrdinalIgnoreCase);
        EgmDocument document;
        using (var archives = MeshArchiveSet.Open(archive, null))
        {
            document = Assert.IsType<EgmDocument>(NpcMeshHelpers.LoadAndCacheEgm(egmPath, archives, cache));
        }

        var source = cache[egmPath];
        Assert.Equal(EgmRenderSourceStatus.Loaded, source.Status);
        Assert.EndsWith("::" + egmPath, source.SourceLocator, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(expected.EgmSha256, document.SourceHash);
        Assert.Equal(expected.EncodedBytes, document.EncodedSize);
        Assert.Equal(FalloutNewVegasBasis, document.BasisKey);
        Assert.Equal(expected.EgmVertices, document.VertexCount);
        Assert.Equal(50, document.SymmetricModes.Count);
        Assert.Equal(30, document.AsymmetricModes.Count);
        Assert.Equal(expected.ModesSha256, ModePayloadHash(document));

        using var extractor = new BsaExtractor(archive);
        var egmBytes = extractor.ExtractFile(Assert.IsType<BsaFileRecord>(extractor.Archive.FindFile(egmPath)));
        var tri = TriReader.Read(
            extractor.ExtractFile(Assert.IsType<BsaFileRecord>(extractor.Archive.FindFile(HeadFolder + name + ".tri"))),
            TestContext.Current.CancellationToken);
        Assert.Equal(expected.TriSha256, tri.SourceHash);
        Assert.Equal(expected.TriV, tri.Header.VertexCount);
        Assert.Equal(expected.TriK, tri.Header.StatisticalVertexCount);
        Assert.Equal(document.VertexCount, tri.Header.VertexCount + tri.Header.StatisticalVertexCount);

        var token = TestContext.Current.CancellationToken;
        var dense = EgmLegacyRenderAdapter.ComputeAccumulatedDeltas(document, DenseSymmetric, DenseAsymmetric,
            document.VertexCount, token);
        Assert.True(expected.DenseSha256 == Digest(dense), $"{name} dense: {Describe(dense)}");
        var symmetricOnly = EgmLegacyRenderAdapter.ComputeAccumulatedDeltas(document, DenseSymmetric, null,
            document.VertexCount, token);
        Assert.True(expected.SymmetricOnlySha256 == Digest(symmetricOnly), $"{name} symmetric only: {Describe(symmetricOnly)}");
        var sparse = EgmLegacyRenderAdapter.ComputeAccumulatedDeltas(document, SparseSymmetric, SparseAsymmetric,
            document.VertexCount, token);
        Assert.True(expected.SparseSha256 == Digest(sparse), $"{name} sparse: {Describe(sparse)}");

        var model = new NifRenderableModel();
        var submesh = new RenderableSubmesh { Positions = BasePositions(expected.TriV), Triangles = [] };
        model.Submeshes.Add(submesh);
        FaceGenMeshMorpher.Apply(model, document, DenseSymmetric, DenseAsymmetric, recalculateNormals: false);
        Assert.True(expected.InPlaceSha256 == Digest(submesh.Positions), $"{name} in place: {Describe(submesh.Positions)}");

        var legacy = Assert.IsType<LegacyEgmRenderOracle.Document>(LegacyEgmRenderOracle.Parse(egmBytes));
        Assert.Equal(Bits(LegacyEgmRenderOracle.ComputeAccumulatedDeltas(legacy, DenseSymmetric, DenseAsymmetric,
            legacy.VertexCount)), Bits(dense));
        var legacyPositions = BasePositions(expected.TriV);
        LegacyEgmRenderOracle.ApplyInPlace(legacyPositions, legacy, DenseSymmetric, DenseAsymmetric, expected.TriV);
        Assert.Equal(Bits(legacyPositions), Bits(submesh.Positions));

        Assert.NotNull(sparse);
        var domain = EgmShapeDomain.Create(tri, document, FalloutNewVegasBasis, SparseSymmetric, SparseAsymmetric, token);
        for (var vertex = 0; vertex < document.VertexCount; vertex++)
        {
            Assert.Equal(new Vector3(sparse[vertex * 3], sparse[vertex * 3 + 1], sparse[vertex * 3 + 2]),
                domain.Displacements.Span[vertex]);
        }
    }

    /// <summary>Resolves the retail meshes archive through the shared probe, or skips.</summary>
    /// <returns>The archive path.</returns>
    private static string RequireArchive()
    {
        var archive = RealAssetPaths.SteamGameFile("Fallout New Vegas", @"Data\Fallout - Meshes.bsa",
            @"Sample\Builds\Fallout - New Vegas (2022-5-24, Steam - Final)\Data\Fallout - Meshes.bsa");
        Assert.SkipUnless(archive is not null, RealAssetPaths.SkipMessage("Fallout - Meshes.bsa"));
        return archive;
    }

    /// <summary>The dense coefficient formula of the independent script, with exact overrides.</summary>
    private static float[] Dense(int count, int multiplier, params (int Index, float Value)[] overrides)
    {
        var values = new float[count];
        for (var k = 0; k < count; k++)
        {
            values[k] = (float)((((k * multiplier) % 2001) - 1000) / 1000.0);
        }

        foreach (var (index, value) in overrides)
        {
            values[index] = value;
        }

        return values;
    }

    /// <summary>Zero except the first and last entries.</summary>
    private static float[] Sparse(int count, float first, float last)
    {
        var values = new float[count];
        values[0] = first;
        values[^1] = last;
        return values;
    }

    /// <summary>Exact base coordinates <c>((i * 37) mod 1000) / 64 - 7.8125</c> for every component.</summary>
    private static float[] BasePositions(int vertexCount)
    {
        var values = new float[vertexCount * 3];
        for (var index = 0; index < values.Length; index++)
        {
            values[index] = (float)((((index * 37) % 1000) / 64.0) - 7.8125);
        }

        return values;
    }

    /// <summary>SHA-256 of every mode's float32 scale and packed int16 XYZ values, little-endian, in source order.</summary>
    private static string ModePayloadHash(EgmDocument document)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        Span<byte> scale = stackalloc byte[4];
        foreach (var mode in document.SymmetricModes.Concat(document.AsymmetricModes))
        {
            BinaryPrimitives.WriteSingleLittleEndian(scale, mode.Scale);
            hash.AppendData(scale);
            var packed = mode.PackedDeltas.Span;
            var bytes = new byte[packed.Length * 2];
            for (var index = 0; index < packed.Length; index++)
            {
                BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(index * 2), packed[index]);
            }

            hash.AppendData(bytes);
        }

        return Convert.ToHexString(hash.GetHashAndReset());
    }

    /// <summary>The independent script's digest: SHA-256 of little-endian float32 bytes, or "null".</summary>
    private static string Digest(float[]? values)
    {
        if (values is null)
        {
            return "null";
        }

        var bytes = new byte[values.Length * 4];
        for (var index = 0; index < values.Length; index++)
        {
            BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(index * 4), values[index]);
        }

        return Convert.ToHexString(SHA256.HashData(bytes));
    }

    /// <summary>The digest, length and first six bit patterns, for a readable failure.</summary>
    private static string Describe(float[]? values) => values is null
        ? "null"
        : $"{Digest(values)} over {values.Length} components, first "
          + string.Join(' ', values.Take(6).Select(static value => BitConverter.SingleToUInt32Bits(value).ToString("X8")));

    /// <summary>IEEE bit patterns, so a parity check also sees the sign of zero.</summary>
    private static uint[]? Bits(float[]? values) => values?.Select(BitConverter.SingleToUInt32Bits).ToArray();

    /// <summary>One pair's independently computed expectations.</summary>
    private sealed record PairExpectation(
        string Name,
        string TriSha256,
        string EgmSha256,
        int TriV,
        int TriK,
        int EgmVertices,
        int EncodedBytes,
        string ModesSha256,
        string DenseSha256,
        string SymmetricOnlySha256,
        string SparseSha256,
        string InPlaceSha256);
}
