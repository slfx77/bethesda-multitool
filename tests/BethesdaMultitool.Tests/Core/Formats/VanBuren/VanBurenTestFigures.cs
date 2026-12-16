using System.Numerics;
using System.Text;
using BethesdaMultitool.Core.Formats.Granny;
using BethesdaMultitool.Core.Formats.VanBuren;

namespace BethesdaMultitool.Tests.Core.Formats.VanBuren;

/// <summary>
///     A synthetic install of creatures held in memory: templates, models, skeletons and clips by name, written in the
///     layouts that <see cref="VanBurenCreature" />, <see cref="VanBurenItem" />, <see cref="VanBurenEntityOverride" />
///     and <see cref="VanBurenB3DFile" /> state. No game data is copied.
/// </summary>
internal sealed class VanBurenTestFigures : IVanBurenFigureSource
{
    private readonly Dictionary<string, Gr2AnimationClip> _clips = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, VanBurenB3DFile> _models = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Gr2Skeleton> _skeletons = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, byte[]> _templates = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The clips asked for, in order.</summary>
    public List<string> Asked { get; } = [];

    /// <inheritdoc />
    public byte[]? FigureTemplate(string name)
    {
        return _templates.GetValueOrDefault(name);
    }

    /// <inheritdoc />
    public VanBurenB3DFile? FigureModel(string name)
    {
        return _models.GetValueOrDefault(name);
    }

    /// <inheritdoc />
    public Gr2Skeleton? FigureSkeleton(string model)
    {
        return _skeletons.GetValueOrDefault(model);
    }

    /// <inheritdoc />
    public Gr2AnimationClip? FigureClip(string name)
    {
        Asked.Add(name);
        return _clips.GetValueOrDefault(name);
    }

    /// <summary>Adds a template.</summary>
    /// <param name="name">Its name and kind.</param>
    /// <param name="bytes">Its bytes (<see cref="Template" />).</param>
    public VanBurenTestFigures Add(string name, byte[] bytes)
    {
        _templates.Add(name, bytes);
        return this;
    }

    /// <summary>Adds a model.</summary>
    /// <param name="name">Its name.</param>
    /// <param name="bones">The names its weights index.</param>
    /// <param name="regions">The regions of a body it covers.</param>
    /// <param name="groups">Its groups.</param>
    public VanBurenTestFigures AddModel(string name, string[] bones, string[] regions, params Group[] groups)
    {
        _models.Add(name, VanBurenB3DFile.Parse(Model(bones, regions, groups), name));
        return this;
    }

    /// <summary>Adds a skeleton whose bones are turned nowhere.</summary>
    /// <param name="model">The model it belongs to.</param>
    /// <param name="bones">Each bone's name, parent and place from its parent, in Granny's units.</param>
    public VanBurenTestFigures AddSkeleton(string model, params (string Name, int Parent, Vector3 Place)[] bones)
    {
        _skeletons.Add(model, Skeleton(bones));
        return this;
    }

    /// <summary>Adds a clip.</summary>
    /// <param name="name">Its name.</param>
    /// <param name="groups">Its track groups.</param>
    public VanBurenTestFigures AddClip(string name, params Gr2TransformTrack[][] groups)
    {
        _clips.Add(name, Clip(groups));
        return this;
    }

    /// <summary>A skeleton.</summary>
    /// <param name="bones">Each bone's name, parent and place from its parent.</param>
    public static Gr2Skeleton Skeleton(params (string Name, int Parent, Vector3 Place)[] bones)
    {
        return new Gr2Skeleton("Skeleton", [
            .. bones.Select(static bone => new Gr2Bone(bone.Name, bone.Parent, bone.Place, Quaternion.Identity,
                Matrix4x4.Identity, Matrix4x4.CreateTranslation(bone.Place), Matrix4x4.Identity))
        ]);
    }

    /// <summary>A clip.</summary>
    /// <param name="groups">Its track groups.</param>
    public static Gr2AnimationClip Clip(params Gr2TransformTrack[][] groups)
    {
        return new Gr2AnimationClip("Clip", 1, 0.1f, 1, [
            .. groups.Select(static (tracks, index) => new Gr2TrackGroup("Group" + index, tracks))
        ]);
    }

    /// <summary>A bone's track of two knots, of which the first counts.</summary>
    /// <param name="bone">The bone.</param>
    /// <param name="place">Its place from its parent at the first knot, or null for a curve without knots.</param>
    /// <param name="turn">Its turn at the first knot, or null for a curve without knots.</param>
    public static Gr2TransformTrack Track(string bone, Vector3? place, Quaternion? turn)
    {
        return new Gr2TransformTrack(bone,
            place is { } at ? new Gr2Curve(1, [0, 1], [at.X, at.Y, at.Z, 90, 91, 92]) : Empty(),
            turn is { } q ? new Gr2Curve(1, [0, 1], [q.X, q.Y, q.Z, q.W, 0, 1, 0, 0]) : Empty(), Empty());

        static Gr2Curve Empty()
        {
            return new Gr2Curve(0, [], []);
        }
    }

    /// <summary>A template: <c>EEN2</c>, its model and its chunks, with an empty <c>GENT</c> after the first.</summary>
    /// <param name="model">The model.</param>
    /// <param name="skin">The skin's picture that its <c>EEOV</c> states, or empty.</param>
    /// <param name="chunks">The chunks that follow.</param>
    public static byte[] Template(string model, string skin, params byte[][] chunks)
    {
        var first = Chunk(VanBurenEntityOverride.Tag, 2, writer =>
        {
            Text(writer, string.Empty);
            writer.Write(new byte[11]);
            Text(writer, string.Empty);
            Text(writer, string.Empty);
            writer.Write(0u);
            writer.Write(new byte[5]);
            Text(writer, skin);
            writer.Write(new byte[3]);
            writer.Write(0u);
        });
        return Bytes(writer =>
        {
            writer.Write("EEN2"u8);
            writer.Write(0u);
            writer.Write((uint)(12 + 2 + model.Length + 4 + 5 + first.Length));
            Text(writer, model);
            Text(writer, string.Empty);
            Text(writer, string.Empty);
            writer.Write((byte)1);
            writer.Write(1u);
            writer.Write(first);
            writer.Write(Chunk(VanBurenEntityTemplate.StringChunkTag, 1, static body => body.Write(new byte[32])));
            foreach (var chunk in chunks)
            {
                writer.Write(chunk);
            }
        });
    }

    /// <summary>A creature's chunk. Each list that the reader passes over has an entry: a wrong size shows.</summary>
    /// <param name="parts">The parts it wears.</param>
    /// <param name="items">The templates of its items.</param>
    /// <param name="composed">Whether only some groups of its model show.</param>
    /// <param name="groups">Which.</param>
    /// <param name="tail">What follows the items inside the chunk.</param>
    /// <param name="version">The chunk's version.</param>
    public static byte[] Creature((VanBurenBodyPart Part, string Name, string Texture)[] parts, string[] items,
        bool composed = false, string[]? groups = null, byte[]? tail = null, uint version = VanBurenCreature.Version)
    {
        return Chunk(VanBurenCreature.Tag, version, writer =>
        {
            writer.Write(new byte[60]);
            writer.Write(1u);
            writer.Write(new byte[8]);
            writer.Write(2u);
            writer.Write(new byte[16]);
            writer.Write(1u);
            writer.Write(7u);
            writer.Write(1u);
            writer.Write(8u);
            writer.Write(5u);
            Text(writer, "Portrait.tga");
            writer.Write(6u);
            Text(writer, "Second");
            writer.Write(7u);
            writer.Write(composed);
            for (var index = 0; index < 12; index++)
            {
                Text(writer, groups?.ElementAtOrDefault(index) ?? string.Empty);
            }

            for (var index = 1; index <= 13; index++)
            {
                var worn = parts.FirstOrDefault(part => (int)part.Part == index);
                Text(writer, worn.Name ?? string.Empty);
                Text(writer, worn.Texture ?? string.Empty);
            }

            writer.Write(new byte[92]);
            writer.Write((uint)items.Length);
            foreach (var item in items)
            {
                Text(writer, item);
            }

            writer.Write(tail ?? []);
        });
    }

    /// <summary>An item's chunks: its looks, and for a weapon its class.</summary>
    /// <param name="parts">The parts it puts on.</param>
    /// <param name="takesOff">The parts that come off first.</param>
    /// <param name="held">The model somebody holds.</param>
    /// <param name="weaponClass">The weapon's class, or null for no weapon.</param>
    public static byte[][] Item((VanBurenBodyPart Part, string Name, string Texture)[] parts,
        VanBurenBodyPart[] takesOff, string held = "", uint? weaponClass = null)
    {
        var item = Chunk(VanBurenItem.Tag, VanBurenItem.Version, writer =>
        {
            writer.Write(new byte[8]);
            writer.Write(1u);
            writer.Write(9u);
            Pair(writer, VanBurenBodyPart.Head);
            TakesOff(writer, VanBurenBodyPart.Hair);
            TakesOff(writer, VanBurenBodyPart.Beard);
            TakesOff(writer, VanBurenBodyPart.Mustache);
            TakesOff(writer, VanBurenBodyPart.Eyes);
            TakesOff(writer, VanBurenBodyPart.Ponytail);
            foreach (var part in (VanBurenBodyPart[])
                     [
                         VanBurenBodyPart.Hair, VanBurenBodyPart.Beard, VanBurenBodyPart.Mustache,
                         VanBurenBodyPart.Eyes, VanBurenBodyPart.Ponytail
                     ])
            {
                Pair(writer, part);
                writer.Write((byte)1);
            }

            Pair(writer, VanBurenBodyPart.Body);
            Pair(writer, VanBurenBodyPart.Back);
            Pair(writer, VanBurenBodyPart.Hands);
            TakesOff(writer, VanBurenBodyPart.Vanity);
            Pair(writer, VanBurenBodyPart.Feet);
            Pair(writer, VanBurenBodyPart.Shoulders);
            Pair(writer, VanBurenBodyPart.Vanity);
            writer.Write((byte)1);
            Text(writer, held);
            Text(writer, "Last");
            writer.Write(3u);
        });
        return weaponClass is { } known
            ?
            [
                item, Chunk(VanBurenItem.WeaponTag, 1, writer =>
                {
                    writer.Write(known);
                    writer.Write(new byte[20]);
                })
            ]
            : [item];

        void Pair(BinaryWriter writer, VanBurenBodyPart which)
        {
            var worn = parts.FirstOrDefault(part => part.Part == which);
            Text(writer, worn.Name ?? string.Empty);
            Text(writer, worn.Texture ?? string.Empty);
        }

        void TakesOff(BinaryWriter writer, VanBurenBodyPart which)
        {
            writer.Write(takesOff.Contains(which));
        }
    }

    /// <summary>A chunk: its tag, its version, its length with this header and its body.</summary>
    /// <param name="tag">The tag.</param>
    /// <param name="version">The version.</param>
    /// <param name="body">Writes the body.</param>
    public static byte[] Chunk(string tag, uint version, Action<BinaryWriter> body)
    {
        var bytes = Bytes(body);
        return Bytes(writer =>
        {
            writer.Write(Encoding.ASCII.GetBytes(tag));
            writer.Write(version);
            writer.Write((uint)bytes.Length + 12);
            writer.Write(bytes);
        });
    }

    /// <summary>
    ///     A <c>B3D 1.1</c> model of one mesh in the exporter's form, whose vertices hold a tenth of the places given
    ///     here, as the prototype's do.
    /// </summary>
    /// <param name="bones">The names its weights index.</param>
    /// <param name="regions">The regions it covers (node token <c>1B</c>).</param>
    /// <param name="groups">The groups, three vertices each.</param>
    public static byte[] Model(string[] bones, string[] regions, params Group[] groups)
    {
        return Bytes(writer =>
        {
            writer.Write(Encoding.ASCII.GetBytes(VanBurenB3DFile.Signature));
            foreach (var bone in bones)
            {
                writer.Write((byte)0x0E);
                Text(writer, bone);
                Text(writer, string.Empty);
                writer.Write((byte)0);
            }

            foreach (var group in groups)
            {
                writer.Write((byte)0x07);
                Text(writer, "BASE_2X");
                Text(writer, group.Name);
                writer.Write(new byte[18 * 4]);
                Text(writer, "OPAQUE");
                Text(writer, "SILENT");
                writer.Write(0u);
                writer.Write(0u);
            }

            writer.Write((byte[])[0x0A, 0x0C]);
            Text(writer, "Scene Root");
            writer.Write((byte[])[0x0A, 0x0C]);
            Text(writer, "Model");
            writer.Write((byte)0x0F);
            Text(writer, string.Empty);
            writer.Write((uint)groups.Length * 3);
            foreach (var group in groups)
            {
                for (var corner = 0; corner < 3; corner++)
                {
                    Vector(writer, group.Corners[corner] / 10);
                    Vector(writer, Vector3.UnitZ);
                    Vector(writer, Vector3.One);
                    writer.Write(1f);
                    writer.Write(1u);
                    writer.Write(group.TexCoords[corner].X);
                    writer.Write(group.TexCoords[corner].Y);
                    writer.Write((uint)group.Weights.Length);
                    foreach (var (bone, weight) in group.Weights)
                    {
                        writer.Write((uint)bone);
                        writer.Write(weight);
                    }
                }
            }

            writer.Write((uint)groups.Length);
            for (var index = 0; index < groups.Length; index++)
            {
                writer.Write(0u);
                Text(writer, groups[index].Name);
                writer.Write(1u);
                Text(writer, groups[index].Texture);
                writer.Write(0u);
                writer.Write((byte)201);
                writer.Write(3u);
                writer.Write((uint)index * 3);
                writer.Write((uint)index * 3 + 1);
                writer.Write((uint)index * 3 + 2);
                writer.Write(new byte[3]);
            }

            if (regions.Length > 0)
            {
                writer.Write((byte)0x1B);
                writer.Write((uint)regions.Length);
                foreach (var region in regions)
                {
                    Text(writer, region);
                }
            }

            writer.Write((byte[])[0x0B, 0x0B, 0x01]);
        });
    }

    private static byte[] Bytes(Action<BinaryWriter> write)
    {
        using var stream = new MemoryStream();
        using (var writer = new BinaryWriter(stream, Encoding.ASCII, true))
        {
            write(writer);
        }

        return stream.ToArray();
    }

    /// <summary>Writes a text: a u16 length and its characters.</summary>
    /// <param name="writer">Where to.</param>
    /// <param name="text">The text.</param>
    public static void Text(BinaryWriter writer, string text)
    {
        writer.Write((ushort)text.Length);
        writer.Write(Encoding.ASCII.GetBytes(text));
    }

    private static void Vector(BinaryWriter writer, Vector3 value)
    {
        writer.Write(value.X);
        writer.Write(value.Y);
        writer.Write(value.Z);
    }

    /// <summary>One triangle of a model.</summary>
    /// <param name="Name">The group's name.</param>
    /// <param name="Texture">The picture it names.</param>
    /// <param name="Corners">The three corners.</param>
    /// <param name="TexCoords">Their texture coordinates.</param>
    /// <param name="Weights">What every corner follows: an index into the model's bones, and a weight.</param>
    internal sealed record Group(string Name, string Texture, Vector3[] Corners, Vector2[] TexCoords,
        params (int Bone, float Weight)[] Weights);
}
