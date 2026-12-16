using System.Numerics;
using BethesdaMultitool.Core.Formats.Granny;

namespace BethesdaMultitool.Core.Formats.VanBuren;

/// <summary>
///     A creature's skeleton at the first frame of a clip, and its model's meshes bent to it. Skeletons and clips are
///     Granny files, the meshes <c>B3D</c>; the two meet in the names of the bones.
/// </summary>
/// <remarks>
///     <para>
///         A model's unit is a tenth of a Granny file's, on the same axes. A clip's tracks name their bones; a clip
///         can hold several track groups, and every one of them counts. A bone without a track keeps its place in the
///         skeleton; a track's curve without knots is the identity, not the skeleton's value. A vertex moves from each
///         of its bones' rest place to the posed one, by its weights.
///     </para>
///     <para>
///         ⚠ The bones stored in the <c>B3D</c> file itself serve only for their names: a weight indexes that list,
///         which has another order than the skeleton's.
///     </para>
/// </remarks>
internal sealed class VanBurenPose
{
    /// <summary>The model's units in one of a Granny file.</summary>
    public const float UnitsPerGrannyUnit = 10;

    private readonly Matrix4x4[] _bends;
    private readonly Dictionary<string, int> _bones = new(StringComparer.Ordinal);
    private readonly Matrix4x4[] _posed;

    private VanBurenPose(Gr2Skeleton skeleton, Matrix4x4[] rest, Matrix4x4[] posed)
    {
        _posed = posed;
        _bends = new Matrix4x4[posed.Length];
        for (var bone = 0; bone < posed.Length; bone++)
        {
            _bones.TryAdd(skeleton.Bones[bone].Name, bone);
            _bends[bone] = Matrix4x4.Invert(rest[bone], out var inverse)
                ? inverse * posed[bone]
                : throw new InvalidDataException($"The bone {skeleton.Bones[bone].Name} has no inverse.");
        }
    }

    /// <summary>Poses a skeleton.</summary>
    /// <param name="skeleton">The skeleton, whose bones follow their parents.</param>
    /// <param name="clip">The clip, or null for the pose the skeleton rests in.</param>
    /// <returns>The pose.</returns>
    /// <exception cref="InvalidDataException">A bone precedes its parent or cannot be inverted.</exception>
    public static VanBurenPose At(Gr2Skeleton skeleton, Gr2AnimationClip? clip)
    {
        ArgumentNullException.ThrowIfNull(skeleton);
        var tracks = new Dictionary<string, Gr2TransformTrack>(StringComparer.Ordinal);
        foreach (var track in clip?.TrackGroups.SelectMany(static group => group.TransformTracks) ?? [])
        {
            tracks.TryAdd(track.Name, track);
        }

        return new VanBurenPose(skeleton, Place(skeleton, static bone => Scaled(bone.LocalMatrix)),
            Place(skeleton, bone => Scaled(tracks.TryGetValue(bone.Name, out var track)
                ? First(track)
                : bone.LocalMatrix)));
    }

    /// <summary>Where a bone stands, or null when the skeleton has none of that name.</summary>
    /// <param name="bone">The bone's name.</param>
    public Matrix4x4? Bone(string bone)
    {
        return _bones.TryGetValue(bone, out var index) ? _posed[index] : null;
    }

    /// <summary>Bends a mesh.</summary>
    /// <param name="mesh">The mesh; one without skin comes back as it is.</param>
    /// <param name="names">The names its weights index: the bones of its file.</param>
    /// <returns>The mesh, no longer skinned. A vertex without weights stays, and so does what hangs on a bone that the
    /// skeleton lacks.</returns>
    public VanBurenB3DMesh Bend(VanBurenB3DMesh mesh, IReadOnlyList<VanBurenB3DBone> names)
    {
        ArgumentNullException.ThrowIfNull(mesh);
        ArgumentNullException.ThrowIfNull(names);
        if (mesh.BoneWeights is not { } weights)
        {
            return mesh;
        }

        var bends = names.Select(name => _bones.TryGetValue(name.Name, out var index)
            ? _bends[index]
            : Matrix4x4.Identity).ToArray();
        var vertices = mesh.Vertices.ToArray();
        for (var index = 0; index < vertices.Length; index++)
        {
            if (weights[index].Length == 0)
            {
                continue;
            }

            var position = Vector3.Zero;
            var normal = Vector3.Zero;
            foreach (var (bone, weight) in weights[index])
            {
                position += weight * Vector3.Transform(vertices[index].Position, bends[bone]);
                normal += weight * Vector3.TransformNormal(vertices[index].Normal, bends[bone]);
            }

            vertices[index] = vertices[index] with
            {
                Position = position,
                Normal = normal == Vector3.Zero ? vertices[index].Normal : Vector3.Normalize(normal)
            };
        }

        return mesh.WithoutSkin(vertices);
    }

    /// <summary>Moves a mesh as a whole.</summary>
    /// <param name="mesh">The mesh.</param>
    /// <param name="place">Where to.</param>
    /// <returns>The moved mesh, no longer skinned.</returns>
    public static VanBurenB3DMesh Move(VanBurenB3DMesh mesh, Matrix4x4 place)
    {
        ArgumentNullException.ThrowIfNull(mesh);
        return mesh.WithoutSkin([
            .. mesh.Vertices.Select(vertex => vertex with
            {
                Position = Vector3.Transform(vertex.Position, place),
                Normal = Vector3.Normalize(Vector3.TransformNormal(vertex.Normal, place))
            })
        ]);
    }

    private static Matrix4x4[] Place(Gr2Skeleton skeleton, Func<Gr2Bone, Matrix4x4> local)
    {
        var places = new Matrix4x4[skeleton.Bones.Count];
        for (var bone = 0; bone < places.Length; bone++)
        {
            var parent = skeleton.Bones[bone].ParentIndex;
            if (parent >= bone)
            {
                throw new InvalidDataException($"The bone {skeleton.Bones[bone].Name} precedes its parent.");
            }

            places[bone] = parent < 0
                ? local(skeleton.Bones[bone])
                : local(skeleton.Bones[bone]) * places[parent];
        }

        return places;
    }

    private static Matrix4x4 Scaled(Matrix4x4 local)
    {
        local.Translation *= UnitsPerGrannyUnit;
        return local;
    }

    private static Matrix4x4 First(Gr2TransformTrack track)
    {
        var turn = track.Orientation is { IsEmpty: false, Controls: [var x, var y, var z, var w, ..] }
            ? Quaternion.Normalize(new Quaternion(x, y, z, w))
            : Quaternion.Identity;
        var local = Matrix4x4.CreateFromQuaternion(turn);
        if (track.ScaleShear is { IsEmpty: false, Controls: { Length: >= 9 } values })
        {
            local = new Matrix4x4(values[0], values[1], values[2], 0, values[3], values[4], values[5], 0,
                values[6], values[7], values[8], 0, 0, 0, 0, 1) * local;
        }

        local.Translation = track.Position is { IsEmpty: false, Controls: [var right, var up, var front, ..] }
            ? new Vector3(right, up, front)
            : Vector3.Zero;
        return local;
    }
}
