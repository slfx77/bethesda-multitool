using System.Numerics;
using BethesdaMultitool.Core.Formats.VanBuren;
using Xunit;
using static BethesdaMultitool.Tests.Core.Formats.VanBuren.VanBurenTestFigures;

namespace BethesdaMultitool.Tests.Core.Formats.VanBuren;

/// <summary>
///     Van Buren's creatures as a map places them, over a synthetic install: what they wear, what their clothes hide,
///     which picture each surface shows, what they hold and how they stand. Every expected value is worked out by hand.
/// </summary>
public sealed class VanBurenFigureBuilderTests
{
    private const string Body = "HumMTest";
    private const string Person = "Person.CRT";

    /// <summary>Coordinates inside the skin's quarter of the joined picture, and the same in the skin's own.</summary>
    private static readonly Vector2[] SkinCell = [new(0, 0), new(0.25f, 0), new(0.5f, 0.5f)];

    private static readonly Vector2[] Own = [new(0, 0), new(0.5f, 0), new(1, 1)];

    /// <summary>
    ///     The template's own parts go on first and the items follow in their order: the helmet takes the hair off, the
    ///     second suit replaces the first, and what names no model of this body is worn without being drawn.
    /// </summary>
    [Fact]
    public void Items_GoOnInTheirOrder()
    {
        var install = People().Add(Person, Template(Body, string.Empty, Creature([
                (VanBurenBodyPart.Hair, "HaiBob", string.Empty), (VanBurenBodyPart.Beard, "BeaLong", string.Empty)
            ], ["Suit.ARM", "Helmet.ARM", "Robe.ARM", "Missing.ARM", "Wrench.ITM"])))
            .Add("Suit.ARM", Template("GD", string.Empty, Item([
                (VanBurenBodyPart.Body, "BodSuit", string.Empty), (VanBurenBodyPart.Feet, "FeeSuit", string.Empty)
            ], [])))
            .Add("Helmet.ARM", Template("GD", string.Empty,
                Item([(VanBurenBodyPart.Head, "HeaCap", string.Empty)], [VanBurenBodyPart.Hair])))
            .Add("Robe.ARM", Template("GD", string.Empty,
                Item([(VanBurenBodyPart.Body, "BodRobe", "Robe.tga")], [])))
            .Add("Wrench.ITM", Template("GD", string.Empty,
                Item([(VanBurenBodyPart.Hands, "HanNone", string.Empty)], [])));

        var figure = VanBurenFigureBuilder.Build(Person, install)!;

        Assert.Equal([
                (VanBurenBodyPart.Head, "HeaCap"), (VanBurenBodyPart.Beard, "BeaLong"),
                (VanBurenBodyPart.Body, "BodRobe"), (VanBurenBodyPart.Feet, "FeeSuit")
            ], figure.Worn.OrderBy(static pair => pair.Key).Select(static pair => (pair.Key, pair.Value.Name)));
        Assert.Equal(["Head", "Chest", "Robe"], Groups(figure));
    }

    /// <summary>
    ///     A suit hides the regions of the body that its model lists, and only those. Each surface shows the picture
    ///     that fills its cell of the joined one: the suit's cloth the picture its template names, the bare arms in the
    ///     suit's model the skin of the person. ⚠ Near miss: by the model's name the arms would show the cloth.
    /// </summary>
    [Fact]
    public void Clothes_HideTheBodyAndShowTheSkin()
    {
        var install = People().Add(Person, Template(Body, "Skin_Pale.tga",
                Creature([(VanBurenBodyPart.Body, "BodSuit", "Suit_Red.tga")], [])))
            .AddModel(Body + "_BodSuit", [], ["chest"],
                new Group("Suit", "Suit.tga", Corners(3), [new(0, 0.5f), new(0.25f, 0.5f), new(0.5f, 1)]),
                new Group("UpperArms", "Skin.tga", Corners(4), SkinCell));

        var figure = VanBurenFigureBuilder.Build(Person, install)!;

        Assert.Equal(["Head", "Suit", "UpperArms"], Groups(figure));
        Assert.Equal(["Skin_Pale.tga", "Suit_Red.tga", "Skin_Pale.tga"], Pictures(figure));
        Assert.Equal([.. Own, .. Own, .. Own], Drawn(figure).Select(static vertex => vertex.TexCoord));
    }

    /// <summary>Where a template names no picture, the one in the part's model or the body's shows.</summary>
    [Fact]
    public void WithoutANamedPicture_TheModelsOwnShows()
    {
        var install = People().Add(Person, Template(Body, string.Empty,
            Creature([(VanBurenBodyPart.Body, "BodRobe", string.Empty)], [])));

        Assert.Equal(["Skin.tga", "Skin.tga", "Robe_Model.tga"],
            Pictures(VanBurenFigureBuilder.Build(Person, install)!));
    }

    /// <summary>
    ///     A weapon hangs on the right hand where the clip's first frame puts it: the hand stands 2 to the right of a
    ///     chest that the clip lifts by 3, turned by a quarter about the vertical. Granny's units count ten.
    /// </summary>
    [Fact]
    public void AWeapon_FollowsTheHand()
    {
        var install = Armed(4).AddSkeleton(Body, ("Chest", -1, new Vector3(0, 0.1f, 0)),
                (VanBurenFigureBuilder.HandBone, 0, new Vector3(0.1f, 0, 0)))
            .AddModel("WP_Gun", [], [], new Group("Gun", "Gun.tga",
                [Vector3.Zero, new(0, 0, 1), new(0, 1, 0)], Own))
            .AddClip("HumMTest_Com_2HH_Idle_01", [
                Track("Chest", new Vector3(0, 0.3f, 0), null),
                Track(VanBurenFigureBuilder.HandBone, new Vector3(0.2f, 0, 0),
                    Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI / 2))
            ]);

        var figure = VanBurenFigureBuilder.Build(Person, install)!;

        Assert.Equal(("WP_Gun", "HumMTest_Com_2HH_Idle_01"), (figure.Held, figure.Clip));
        Assert.Equal(["Head", "Chest", "Gun"], Groups(figure));
        Assert.Equal("Gun.tga", Pictures(figure)[2]);
        AssertNear([new(2, 3, 0), new(3, 3, 0), new(2, 4, 0)], Drawn(figure).Skip(6));
        // The body's groups follow the chest, which the clip lifts from 1 to 3.
        AssertNear([.. Corners(0).Concat(Corners(1)).Select(static at => at + new Vector3(0, 2, 0))],
            Drawn(figure).Take(6));
        Assert.Equal(["HumMTest_Def_2HH_Idle_01", "HumMT_Def_2HH_Idle_01", "HumMTest_Com_2HH_Idle_01"],
            install.Asked);
    }

    /// <summary>
    ///     Nobody holds a weapon without a skeleton to say where the hand is, and the body keeps the pose it is stored
    ///     in: the clip alone moves nothing.
    /// </summary>
    [Fact]
    public void WithoutASkeleton_TheStoredPoseStays()
    {
        var install = Armed(1).AddModel("WP_Gun", [], [], new Group("Gun", "Gun.tga", Corners(0), Own))
            .AddClip("HumMTest_Def_1H_Idle_01", [Track("Chest", new Vector3(0, 9, 0), null)]);

        var figure = VanBurenFigureBuilder.Build(Person, install)!;

        Assert.Null(figure.Held);
        Assert.Null(figure.Clip);
        AssertNear([.. Corners(0), .. Corners(1)], Drawn(figure));
    }

    /// <summary>
    ///     A creature made of groups that exclude each other shows the body's regions and the groups its template
    ///     names; any other shows all. Its surfaces keep their own pictures: only people have a joined one.
    /// </summary>
    [Theory]
    [InlineData(true, new[] { "Chest", "ArmGun" })]
    [InlineData(false, new[] { "Chest", "ArmGun", "ArmSaw" })]
    public void AComposedCreature_ShowsTheGroupsItNames(bool composed, string[] shown)
    {
        var install = new VanBurenTestFigures()
            .Add("Robot.CRT", Template("CR_Robot", "Skin_Pale.tga", Creature([], [], composed, ["armgun"])))
            .AddModel("CR_Robot", [], [], new Group("Chest", "A.tga", Corners(0), SkinCell),
                new Group("ArmGun", "B.tga", Corners(1), SkinCell), new Group("ArmSaw", "C.tga", Corners(2), SkinCell));

        var figure = VanBurenFigureBuilder.Build("Robot.CRT", install)!;

        Assert.Equal(shown, Groups(figure));
        Assert.Equal(["A.tga", "B.tga"], Pictures(figure).Take(2));
        Assert.Equal(SkinCell, Drawn(figure).Take(3).Select(static vertex => vertex.TexCoord));
    }

    /// <summary>A template without a model, one whose model is missing and no template at all draw nothing.</summary>
    [Fact]
    public void WithoutABody_NobodyStandsThere()
    {
        var install = People().Add("Empty.CRT", Template(string.Empty, string.Empty, Creature([], [])))
            .Add("Cut.CRT", Template("CR_Cut", string.Empty, Creature([], [])));

        Assert.Null(VanBurenFigureBuilder.Build("Empty.CRT", install));
        Assert.Null(VanBurenFigureBuilder.Build("Cut.CRT", install));
        Assert.Null(VanBurenFigureBuilder.Build("Nobody.CRT", install));
    }

    /// <summary>
    ///     The clips the game looks for, in order: those of the hold, then what its table puts in their place, the
    ///     model's own before those of the shared name. A railgun falls back to the minigun's clip first.
    /// </summary>
    [Theory]
    [InlineData(VanBurenWeaponHold.Unarmed, new[] { "Def_Una", "Com_Una" })]
    [InlineData(VanBurenWeaponHold.OneHanded, new[] { "Def_1H", "Com_1H", "Com_Una" })]
    [InlineData(VanBurenWeaponHold.TwoHandedH, new[] { "Def_2HH", "Com_2HH", "Com_1H", "Com_Una" })]
    [InlineData(VanBurenWeaponHold.TwoHandedS, new[] { "Def_2HS", "Com_2HS", "Com_2HH", "Com_1H", "Com_Una" })]
    internal void TheIdleClip_FallsBackAsTheGameDoes(VanBurenWeaponHold hold, string[] motions)
    {
        Assert.Equal(motions.SelectMany(static motion =>
                (string[])[$"HumMNor_{motion}_Idle_01", $"HumM_{motion}_Idle_01"]),
            VanBurenIdleClip.Names("HumMNor", hold));
    }

    /// <summary>A person of a head and a chest, with three parts that a template can name.</summary>
    private static VanBurenTestFigures People()
    {
        return new VanBurenTestFigures()
            .AddModel(Body, ["Chest"], [], new Group("Head", "Skin.tga", Corners(0), SkinCell, (0, 1)),
                new Group("Chest", "Skin.tga", Corners(1), SkinCell, (0, 1)))
            .AddModel(Body + "_BodRobe", [], [], new Group("Robe", "Robe_Model.tga", Corners(2),
                [new(0, 0.5f), new(0.25f, 0.5f), new(0.5f, 1)]));
    }

    private static VanBurenTestFigures Armed(uint weaponClass)
    {
        return People().Add(Person, Template(Body, string.Empty, Creature([], ["Gun.WEA"])))
            .Add("Gun.WEA", Template("GD", string.Empty, Item([], [], "WP_Gun", weaponClass)));
    }

    private static Vector3[] Corners(int height)
    {
        return [new(0, height, 0), new(1, height, 0), new(0, height, 1)];
    }

    private static IEnumerable<VanBurenB3DGroup> Surfaces(VanBurenFigure figure)
    {
        return figure.Meshes.SelectMany(static mesh => mesh.Groups);
    }

    private static string[] Groups(VanBurenFigure figure)
    {
        return [.. Surfaces(figure).Select(static group => group.Name)];
    }

    private static string[] Pictures(VanBurenFigure figure)
    {
        return [.. Surfaces(figure).Select(static group => Assert.Single(group.Textures))];
    }

    private static VanBurenB3DVertex[] Drawn(VanBurenFigure figure)
    {
        return
        [
            .. figure.Meshes.SelectMany(static mesh => mesh.Groups.SelectMany(group =>
                group.Indices.Select(index => mesh.Vertices[index])))
        ];
    }

    private static void AssertNear(Vector3[] expected, IEnumerable<VanBurenB3DVertex> drawn)
    {
        var places = drawn.Select(static vertex => vertex.Position).ToArray();
        Assert.Equal(expected.Length, places.Length);
        for (var index = 0; index < places.Length; index++)
        {
            Assert.True(Vector3.Distance(expected[index], places[index]) < 1e-4,
                $"{places[index]} is not {expected[index]}");
        }
    }
}
