using System.Numerics;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.VanBuren;
using BethesdaMultitool.Core.Worlds.VanBuren;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.VanBuren;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of the staged December 9, 2003 prototype's creatures as its maps place
///     them. The figures were measured on December 16, 2026 by a reader written apart from the app's, in Python
///     (<c>TestOutput/matrix-plan-20261116/VB-PEOPLE/oracle/pins.py</c>): its own template, model, skeleton and clip
///     readers, and its own arithmetic.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", BucketBTestGuard.Category)]
public sealed class VanBurenFigureRetailTests
{
    private static string Root()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.Classics.VanBuren();
        Assert.SkipWhen(root is null || !Directory.Exists(Path.Combine(root, "data")),
            RealAssetPaths.SkipMessage("Van Buren prototype"));
        return root;
    }

    /// <summary>
    ///     Fourteen creatures: the weapon in the hand, the idle clip, the triangles that are drawn, the middle of them
    ///     in space and in their pictures, and how many triangles show each picture. ⚠ Near misses that these figures
    ///     tell apart: the pose the model is stored in, a weapon at the model's origin, the body under the clothes left
    ///     in, the skin of the body instead of the template's, and coordinates of the joined picture.
    /// </summary>
    [Theory]
    [InlineData("Critters00_TMCommunist_Insugent_Gun", "WP_9mmAutoloader", "HumF_Def_1H_Idle_01", 2013,
        0.346, 3.440, 0.055, 0.5227, 0.4793,
        "bodleatheroutfit_default_lg:1018 feeleatheroutfit_default_lg:268 haichin_black_lg:106 " +
        "hanleatheroutfitgauntlet_default_lg:114 sholeatheroutfit_default_lg:103 " +
        "skin_humm_yellow01_lg:312 weaptex:92")]
    [InlineData("Critters00_TMCommunist_Insurgent_2", "WP_CombatKnife", "HumM_Def_1H_Idle_01", 2135,
        0.326, 3.322, 0.008, 0.4603, 0.4918,
        "bacleatheroutfit_dragon_lg:34 bodleatheroutfit_default_lg:1003 feeleatheroutfit_default_lg:268 " +
        "haimilitary_default_lg:76 hanleatheroutfit_default_lg:166 sholeatheroutfit_default_lg:103 " +
        "skin_humm_tan03_lg:406 weaptex:79")]
    [InlineData("Critters00_TMCommunist_Insurgent_F1", "WP_Flamethrower", "HumF_Def_2HH_Idle_01", 2183,
        0.318, 3.326, -0.161, 0.5050, 0.4408,
        "bodleatheroutfit_default_lg:1018 feeleatheroutfit_default_lg:268 haibob_white_lg:107 " +
        "hanleatheroutfitgauntlet_default_lg:114 sholeatheroutfit_default_lg:103 skin_humm_default_lg:312 " +
        "weaptex:261")]
    [InlineData("Critters00_TMCpl_Armstrong", "WP_223Minigun", "HumM_Def_2HH_Idle_01", 2682,
        0.321, 3.373, -0.146, 0.4588, 0.4083,
        "bodpowerarmor_default_lg:1028 feepowerarmor_default_lg:348 hanpowerarmor_default_lg:372 " +
        "heaarmingcap_default_lg:154 shopowerarmor_default_lg:180 skin_humm_black01_lg:280 weaptex:320")]
    [InlineData("Critters00_TMVault_Dweller_F_B", null, "HumF_Def_Una_Idle_01", 1508,
        0.111, 3.714, 0.298, 0.5695, 0.4054,
        "bodvaultsuitf_default_lg:880 feevaultsuit_default_lg:112 haiafrof_default_lg:90 skin_humf_black01_lg:426")]
    [InlineData("Critters00_TMVault_Dweller_M_B", null, "HumM_Def_Una_Idle_01", 1478,
        0.115, 3.583, 0.258, 0.4642, 0.4584,
        "bodvaultsuit_default_lg:876 feevaultsuit_default_lg:110 haiafro_default_lg:86 skin_humm_brown01_lg:406")]
    [InlineData("Critters04_BFHDFem_Kid", "WP_Rock", "HumF_Def_Una_Idle_01", 1460,
        0.163, 3.533, 0.281, 0.5529, 0.4316,
        "skin_humf_tan01_lg:1398 weaptex:62")]
    [InlineData("CrittersCow", null, "CR_Cow_Def_Una_Idle_01", 498,
        0.065, 2.401, -0.325, 0.4870, 0.5695,
        "cr_cow_default_lg:498")]
    [InlineData("CrittersCoyote", null, "CR_Dog_Def_Una_Idle_01", 896,
        -0.158, 1.696, 0.442, 0.5559, 0.5208,
        "cr_dog2_default:896")]
    [InlineData("CrittersFloatingEyeBot", null, null, 777,
        0.006, 4.391, 0.493, 0.5108, 0.4288,
        "cr_floatingeyebot_default_lg:777")]
    [InlineData("Default_PC", null, "HumM_Def_Una_Idle_01", 2034,
        0.034, 3.394, 0.253, 0.4963, 0.4671,
        "bacprisonsuit_13_lg:12 beastubble_default_lg:56 bodprisonsuit_default_lg:916 " +
        "feeprisonsuit_default_lg:276 haiafro_default_lg:46 musstubble_default_lg:17 " +
        "skin_humm_default_lg:598 vanpipboy3000_default_lg:113")]
    [InlineData("DS_PropsCity1Build05_Window_Brick", null, null, 24,
        0.000, 3.500, 0.000, 0.0000, 0.0000,
        "-:24")]
    [InlineData("PCFemale", null, "HumF_Def_Una_Idle_01", 1398,
        0.110, 3.556, 0.289, 0.5478, 0.4337,
        "skin_humf_default_lg:1398")]
    [InlineData("Useable_ObjectsExploding_Barrel", null, null, 241,
        -0.003, 2.189, -0.030, 0.1491, 0.2137,
        "ds_street:241")]
    public void ACreature_StandsAsTheGamePlacesIt(string template, string? held, string? clip, int triangles, double x,
        double y, double z, double u, double v, string pictures)
    {
        var figure = VanBurenFigureBuilder.Build(template + ".CRT", VanBurenWorldInstall.Open(Root()))!;

        Assert.Equal(held, figure.Held);
        Assert.Equal(clip, figure.Clip);
        var (middle, place) = Middle(figure);
        Assert.Equal(triangles, Triangles(figure));
        Assert.True(Vector3.Distance(middle, new Vector3((float)x, (float)y, (float)z)) < 0.002, $"{middle}");
        Assert.True(Vector2.Distance(place, new Vector2((float)u, (float)v)) < 0.0005, $"{place}");
        Assert.Equal(pictures, string.Join(' ', figure.Meshes.SelectMany(static mesh => mesh.Groups)
            .Where(static group => group.TriangleCount > 0)
            .GroupBy(static group => group.Textures.Count > 0
                ? Path.GetFileNameWithoutExtension(group.Textures[0]).ToLowerInvariant()
                : "-")
            .OrderBy(static group => group.Key, StringComparer.Ordinal)
            .Select(static group => group.Key + ":" + group.Sum(static item => item.TriangleCount))));
    }

    /// <summary>
    ///     Of the 108 creature templates 106 draw; two name no model. 83 stand in an idle clip's first frame, 8 hold a
    ///     weapon, and the sums of their triangles and of their middles are the other reader's.
    /// </summary>
    [Fact]
    public void EveryCreature_IsBuilt()
    {
        var root = Root();
        var install = VanBurenWorldInstall.Open(root);
        var templates = VanBurenRecordSource.ReadResourceIndex(root)!.Entries
            .Where(static entry => entry.Group.Equals("_CRT", StringComparison.OrdinalIgnoreCase))
            .Select(static entry => entry.Name).ToArray();

        var figures = templates
            .Select(name => (Name: name, Figure: VanBurenFigureBuilder.Build(name + ".CRT", install))).ToArray();

        Assert.Equal(108, templates.Length);
        Assert.Equal(["Critters04_BF", "CrittersCNPC_"], figures.Where(static item => item.Figure is null)
            .Select(static item => item.Name).Order(StringComparer.Ordinal));
        var built = figures.Select(static item => item.Figure).OfType<VanBurenFigure>().ToArray();
        Assert.Equal([118014, 83, 8, 72], [
            built.Sum(Triangles), built.Count(static figure => figure.Clip is not null),
            built.Count(static figure => figure.Held is not null), built.Sum(static figure => figure.Worn.Count)
        ]);
        var places = built.Aggregate(Vector3.Zero, static (sum, figure) => sum + Middle(figure).Place);
        var coordinates = built.Aggregate(Vector2.Zero, static (sum, figure) => sum + Middle(figure).Coordinates);
        Assert.True(Vector3.Distance(places, new Vector3(2.734f, 346.623f, 21.619f)) < 0.02, $"{places}");
        Assert.True(Vector2.Distance(coordinates, new Vector2(43.1038f, 39.8044f)) < 0.005, $"{coordinates}");
    }

    private static int Triangles(VanBurenFigure figure)
    {
        return figure.Meshes.Sum(static mesh => mesh.TriangleCount);
    }

    /// <summary>The middle of the corners of every triangle drawn, a corner once for each triangle.</summary>
    private static (Vector3 Place, Vector2 Coordinates) Middle(VanBurenFigure figure)
    {
        var (x, y, z, u, v) = (0.0, 0.0, 0.0, 0.0, 0.0);
        var count = 0;
        foreach (var mesh in figure.Meshes)
        {
            foreach (var vertex in mesh.Groups.SelectMany(static group => group.Indices)
                         .Select(index => mesh.Vertices[index]))
            {
                (x, y, z) = (x + vertex.Position.X, y + vertex.Position.Y, z + vertex.Position.Z);
                (u, v) = (u + vertex.TexCoord.X, v + vertex.TexCoord.Y);
                count++;
            }
        }

        return (new Vector3((float)(x / count), (float)(y / count), (float)(z / count)),
            new Vector2((float)(u / count), (float)(v / count)));
    }
}
