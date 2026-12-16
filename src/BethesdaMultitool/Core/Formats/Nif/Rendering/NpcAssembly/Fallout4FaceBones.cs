using System.Numerics;
using System.Text.Json;
using BethesdaMultitool.Core.Formats.Esm.Plugin.AssetPacking;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Export;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;

/// <summary>
///     Fits hats, glasses and masks to the face of a Fallout 4 or 76 person. Such a piece has a second model, named
///     "_faceBones", that hangs on the bones of the face; the stored head is already shaped by the same bones.
///     Fallout 4's rule (BipedAnim::LoadFaceBonesModel, TESNPC::MorphFaceBone, TransformMinMax::CalcWeightedTransform,
///     1.10.155): every region of the record adds its part of the race's largest or smallest change to each of its
///     bones, and the sum is laid over the bone's own placing in the model.
/// </summary>
internal sealed class Fallout4FaceBones
{
    private const string BonePrefix = "skin_";
    private readonly MeshArchiveSet _archives;
    private readonly IReadOnlyDictionary<string, Matrix4x4> _changes;

    private Fallout4FaceBones(IReadOnlyDictionary<string, Matrix4x4> changes, MeshArchiveSet archives)
    {
        _changes = changes;
        _archives = archives;
    }

    /// <summary>The standard model of every piece that was fitted, and the one that took its place.</summary>
    internal Dictionary<string, string> Fitted { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The fitting for a person; null when the record changes no bone or the race has no range file.</summary>
    /// <exception cref="InvalidDataException">The range file cannot be read.</exception>
    internal static Fallout4FaceBones? Create(NpcAppearance person, MeshArchiveSet archives) =>
        person.Fallout4Face is { } shape && person.Fallout4FaceRangePath is { } path &&
        archives.TryExtractFile(path, out var ranges, out _)
            ? new Fallout4FaceBones(Changes(shape, ranges, path), archives)
            : null;

    /// <summary>The range file of a race and sex, as the game names it.</summary>
    internal static string? RangePath(string? race, bool female) => string.IsNullOrWhiteSpace(race)
        ? null
        : $"meshes\\actors\\character\\characterassets\\{race}FacialBoneRegions{(female ? "Female" : "Male")}.txt";

    /// <summary>The name of the model on face bones beside a worn piece.</summary>
    internal static string FittedPath(string path) => Path.ChangeExtension(path, null) + "_faceBones.nif";

    /// <summary>The model to draw for a worn piece: the one on face bones where the files hold it.</summary>
    internal string ModelFor(string path)
    {
        var fitted = FittedPath(path);
        if (!_archives.TryResolvePath(fitted, out _, out _))
        {
            return path;
        }
        Fitted[path] = fitted;
        return fitted;
    }

    /// <summary>Places the face bones of a model as this person has them; the other bones stay.</summary>
    internal List<NifExportExtractor.ExtractedNode> Place(IReadOnlyList<NifExportExtractor.ExtractedNode> bones) =>
        bones.Select(bone => bone.LookupName is { } name && name.StartsWith(BonePrefix, StringComparison.OrdinalIgnoreCase) &&
                             _changes.TryGetValue(name[BonePrefix.Length..], out var change)
            ? bone with { LocalTransform = change * bone.LocalTransform }
            : bone).ToList();

    /// <summary>The change of every bone that the shape's regions hold.</summary>
    /// <param name="shape">The person's regions and their strength.</param>
    /// <param name="ranges">The range file: regions with the smallest and largest change of each of their bones.</param>
    /// <param name="path">The range file's name for the message.</param>
    /// <exception cref="InvalidDataException">The range file cannot be read.</exception>
    internal static IReadOnlyDictionary<string, Matrix4x4> Changes(Fallout4FaceShape shape, byte[] ranges, string path)
    {
        var sums = new Dictionary<string, (Vector3 Move, Vector3 Turn, Vector3 Size)>(StringComparer.OrdinalIgnoreCase);
        try
        {
            using var document = JsonDocument.Parse(ranges);
            foreach (var region in document.RootElement.EnumerateArray())
            {
                var id = region.GetProperty("ID").GetUInt32();
                foreach (var part in shape.Regions.Where(part => part.Id == id))
                {
                    foreach (var bone in region.GetProperty("BonesA").EnumerateArray())
                    {
                        var name = bone.GetProperty("Bone").GetString() ?? "";
                        var (least, most) = (bone.GetProperty("Minima"), bone.GetProperty("Maxima"));
                        var sum = sums.GetValueOrDefault(name);
                        sums[name] = (sum.Move + Weigh(part.Move, least, most, "Position"),
                            sum.Turn + Weigh(part.Turn, least, most, "Rotation"),
                            sum.Size + Weigh(new Vector3(part.Size), least, most, "Scale"));
                    }
                }
            }
        }
        catch (Exception exception) when (exception is JsonException or KeyNotFoundException or InvalidOperationException
                                              or FormatException)
        {
            throw new InvalidDataException($"The ranges of the face bones cannot be read: {path}", exception);
        }
        return sums.ToDictionary(static item => item.Key,
            item => Change(item.Value.Move * shape.Strength, item.Value.Turn * shape.Strength, item.Value.Size * shape.Strength),
            StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Each axis by itself: above zero a part of the largest change, below zero that part of the smallest.</summary>
    private static Vector3 Weigh(Vector3 part, JsonElement least, JsonElement most, string kind)
    {
        var (low, high) = (Axes(least.GetProperty(kind)), Axes(most.GetProperty(kind)));
        return new Vector3(Weigh(part.X, low.X, high.X), Weigh(part.Y, low.Y, high.Y), Weigh(part.Z, low.Z, high.Z));
    }

    private static float Weigh(float part, float least, float most) => part > 0 ? part * most : -part * least;

    private static Vector3 Axes(JsonElement value) => new(value.GetProperty("x").GetSingle(),
        value.GetProperty("y").GetSingle(), value.GetProperty("z").GetSingle());

    /// <summary>Size first, then the turn (degrees, against the mathematical sense, about z, x and y), then the move.</summary>
    private static Matrix4x4 Change(Vector3 move, Vector3 turn, Vector3 size)
    {
        var angles = -turn * (MathF.PI / 180f);
        return Matrix4x4.CreateScale(Vector3.One + size) * Matrix4x4.CreateRotationZ(angles.Z) *
               Matrix4x4.CreateRotationX(angles.X) * Matrix4x4.CreateRotationY(angles.Y) * Matrix4x4.CreateTranslation(move);
    }
}
