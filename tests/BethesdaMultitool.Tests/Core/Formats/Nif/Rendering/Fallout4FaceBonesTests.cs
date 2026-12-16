using System.Buffers.Binary;
using System.Collections.Immutable;
using System.Numerics;
using System.Text;
using BethesdaMultitool.Core.Assets;
using BethesdaMultitool.Core.Formats.Esm.Plugin.AssetPacking;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Export;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Appearance.Scanning;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Scene;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering;

/// <summary>Hats, glasses and masks of Fallout 4 and 76 people follow the bones of their faces.</summary>
public sealed class Fallout4FaceBonesTests
{
    private const string RangeFile = "meshes\\actors\\character\\characterassets\\HumanRaceFacialBoneRegionsMale.txt";

    /// <summary>Brow and forehead of an invented race: region 7 holds two bones, region 9 one of them again.</summary>
    private const string Ranges = """
        [
          { "ID": 7, "Name": "Brow", "BonesA": [
            { "Bone": "bone_Brow",
              "Minima": { "Position": { "x": -1, "y": -2, "z": -3 }, "Rotation": { "x": -10, "y": 0, "z": 0 }, "Scale": { "x": -0.5, "y": -0.5, "z": -0.5 } },
              "Maxima": { "Position": { "x": 4, "y": 5, "z": 6 }, "Rotation": { "x": 90, "y": 0, "z": 0 }, "Scale": { "x": 1, "y": 2, "z": 3 } } },
            { "Bone": "bone_Temple",
              "Minima": { "Position": { "x": 0, "y": 0, "z": 0 }, "Rotation": { "x": 0, "y": 0, "z": 0 }, "Scale": { "x": 0, "y": 0, "z": 0 } },
              "Maxima": { "Position": { "x": 1, "y": 0, "z": 0 }, "Rotation": { "x": 0, "y": 0, "z": 0 }, "Scale": { "x": 0, "y": 0, "z": 0 } } } ] },
          { "ID": 9, "Name": "Forehead", "BonesA": [
            { "Bone": "bone_Brow",
              "Minima": { "Position": { "x": 0, "y": 0, "z": -8 }, "Rotation": { "x": 0, "y": 0, "z": 0 }, "Scale": { "x": 0, "y": 0, "z": 0 } },
              "Maxima": { "Position": { "x": 0, "y": 0, "z": 8 }, "Rotation": { "x": 0, "y": 0, "z": 0 }, "Scale": { "x": 0, "y": 0, "z": 0 } } } ] }
        ]
        """;

    /// <summary>Above zero a value is a part of the largest change, below zero of the smallest; regions add up.</summary>
    [Fact]
    public void EveryRegionAddsItsPartOfTheLargestOrSmallestChange()
    {
        var shape = new Fallout4FaceShape(
            [new Fallout4FaceRegion(7, new Vector3(.5f, -.5f, 0), Vector3.Zero, 0), new Fallout4FaceRegion(9, new Vector3(0, 0, -.25f), Vector3.Zero, 0)], 1);
        var changes = Read(shape);
        Assert.Equal(new Vector3(2, -1, -2), changes["bone_brow"].Translation);
        Assert.Equal(new Vector3(.5f, 0, 0), changes["bone_Temple"].Translation);
    }

    /// <summary>FMIN makes every change larger or smaller.</summary>
    [Fact]
    public void TheStrengthOfTheRecordAppliesToEveryChange()
    {
        var shape = new Fallout4FaceShape([new Fallout4FaceRegion(7, new Vector3(.5f, 0, 0), Vector3.Zero, .25f)], 2);
        var change = Read(shape)["bone_Brow"];
        Assert.Equal(4f, change.Translation.X);
        Assert.Equal(new Vector3(1.5f, 2, 2.5f), new Vector3(change.M11, change.M22, change.M33));
    }

    /// <summary>A turn runs against the mathematical sense: a quarter about x brings y to minus z.</summary>
    [Fact]
    public void ATurnIsInDegreesAndRunsTheGamesWay()
    {
        var shape = new Fallout4FaceShape([new Fallout4FaceRegion(7, Vector3.Zero, new Vector3(1, 0, 0), 0)], 1);
        var turned = Vector3.Transform(Vector3.UnitY, Read(shape)["bone_Brow"]);
        Assert.True(Vector3.Distance(new Vector3(0, 0, -1), turned) < 1e-6f, turned.ToString());
    }

    /// <summary>A region that the race does not have changes nothing.</summary>
    [Fact]
    public void ARegionTheRaceDoesNotHaveIsPassedOver() =>
        Assert.Empty(Read(new Fallout4FaceShape([new Fallout4FaceRegion(1234, Vector3.One, Vector3.One, 1)], 1)));

    /// <summary>A damaged range file names itself.</summary>
    [Theory]
    [InlineData("[ {")]
    [InlineData("{}")]
    [InlineData("[ { \"ID\": 7 } ]")]
    public void ADamagedRangeFileIsNamed(string text)
    {
        var shape = new Fallout4FaceShape([new Fallout4FaceRegion(7, Vector3.One, Vector3.Zero, 0)], 1);
        var error = Assert.Throws<InvalidDataException>(() => Fallout4FaceBones.Changes(shape, Encoding.UTF8.GetBytes(text), RangeFile));
        Assert.Contains(RangeFile, error.Message, StringComparison.Ordinal);
    }

    /// <summary>The second model is worn where the files hold it, and only its face bones move, each in its own frame.</summary>
    [Fact]
    public void APieceWithASecondModelHangsOnTheFace()
    {
        var folder = Path.Combine(Path.GetTempPath(), "bmt-face-bones-" + Guid.NewGuid().ToString("N"));
        try
        {
            Write(folder, RangeFile, Encoding.UTF8.GetBytes(Ranges));
            Write(folder, "meshes\\clothes\\cap_faceBones.nif", [1]);
            using var archives = MeshArchiveSet.Open(AssetSourcePlan.FromPaths([folder]));
            var person = new NpcAppearance
            {
                Fallout4Face = new Fallout4FaceShape([new Fallout4FaceRegion(7, new Vector3(1, 0, 0), Vector3.Zero, 0)], 1),
                Fallout4FaceRangePath = Fallout4FaceBones.RangePath("HumanRace", female: false)
            };
            Assert.Equal(RangeFile, person.Fallout4FaceRangePath);
            var face = Assert.IsType<Fallout4FaceBones>(Fallout4FaceBones.Create(person, archives));
            Assert.Equal("meshes\\clothes\\coat.nif", face.ModelFor("meshes\\clothes\\coat.nif"));
            Assert.Equal("meshes\\clothes\\cap_faceBones.nif", face.ModelFor("meshes\\clothes\\cap.nif"));
            Assert.Equal("meshes\\clothes\\cap.nif", Assert.Single(face.Fitted).Key);

            var quarter = Matrix4x4.CreateRotationZ(MathF.PI / 2) * Matrix4x4.CreateTranslation(10, 0, 0);
            var placed = face.Place([Bone(1, "skin_bone_Brow", quarter), Bone(2, "HEAD", quarter), Bone(3, "skin_bone_Chin", quarter)]);
            Assert.True(Vector3.Distance(new Vector3(10, 4, 0), placed[0].LocalTransform.Translation) < 1e-5f);
            Assert.Equal(quarter, placed[1].LocalTransform);
            Assert.Equal(quarter, placed[2].LocalTransform);

            Assert.Null(Fallout4FaceBones.Create(new NpcAppearance { Fallout4FaceRangePath = RangeFile }, archives));
            Assert.Null(Fallout4FaceBones.Create(new NpcAppearance
            {
                Fallout4Face = person.Fallout4Face,
                Fallout4FaceRangePath = Fallout4FaceBones.RangePath("OtherRace", female: false)
            }, archives));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    /// <summary>The list of used files names the second model below the one that the record names.</summary>
    [Fact]
    public void TheSecondModelIsListedBelowTheFirst()
    {
        var graph = new AssetUseGraph([new AssetUseNode("use-1", null, "equipment-mesh", "MOD2", "Meshes/Clothes/Cap.nif", "record-field", [])],
            ImmutableArray<AssetUseBinding>.Empty);
        var uses = SceneAssetUses.WithFittedModels(graph, new Dictionary<string, string>
        {
            ["meshes\\clothes\\cap.nif"] = "meshes\\clothes\\cap_faceBones.nif",
            ["meshes\\clothes\\coat.nif"] = "meshes\\clothes\\coat_faceBones.nif"
        });
        Assert.Equal(2, uses.Nodes.Length);
        Assert.Equal("meshes\\clothes\\cap_faceBones.nif", uses.Nodes[1].RequestedPath);
        Assert.Equal("use-1", Assert.Single(uses.Nodes[1].Parents));
    }

    /// <summary>FMRI and FMRS come in pairs; damaged values are passed over and FMIN is 1 where it is missing.</summary>
    [Fact]
    public void TheRecordsRegionsAreReadInPairs()
    {
        var reader = new Fallout4FaceShapeReader();
        Assert.Null(reader.Shape);
        reader.Add("FMRS", Floats(1, 1, 1, 1, 1, 1, 1, 0, 0), false);
        Assert.Null(reader.Shape);
        reader.Add("FMRI", [7, 0, 0, 0], false);
        reader.Add("FMRS", Floats(.1f, .2f, .3f, .4f, .5f, .6f, .7f, 8, 9), false);
        reader.Add("FMRI", [8, 0, 0, 0], false);
        reader.Add("FMRS", Floats(float.NaN, 0, 0, 0, 0, 0, 0, 0, 0), false);
        var shape = Assert.IsType<Fallout4FaceShape>(reader.Shape);
        Assert.Equal(new Fallout4FaceRegion(7, new Vector3(.1f, .2f, .3f), new Vector3(.4f, .5f, .6f), .7f), Assert.Single(shape.Regions));
        Assert.Equal(1f, shape.Strength);
        reader.Add("FMIN", Floats(2), false);
        Assert.Equal(2f, reader.Shape!.Strength);
    }

    private static IReadOnlyDictionary<string, Matrix4x4> Read(Fallout4FaceShape shape) =>
        Fallout4FaceBones.Changes(shape, Encoding.UTF8.GetBytes(Ranges), RangeFile);

    private static NifExportExtractor.ExtractedNode Bone(int block, string name, Matrix4x4 placing) =>
        new(block, name, name, 0, placing, placing);

    private static void Write(string folder, string path, byte[] data)
    {
        var target = Path.Combine(folder, path.Replace('\\', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        File.WriteAllBytes(target, data);
    }

    private static byte[] Floats(params float[] values)
    {
        var data = new byte[values.Length * 4];
        for (var index = 0; index < values.Length; index++)
        {
            BinaryPrimitives.WriteSingleLittleEndian(data.AsSpan(index * 4), values[index]);
        }
        return data;
    }
}
