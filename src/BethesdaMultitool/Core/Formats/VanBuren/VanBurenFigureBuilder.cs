using BethesdaMultitool.Core.Formats.Granny;

namespace BethesdaMultitool.Core.Formats.VanBuren;

/// <summary>Builds a creature from its template as the game does when a map places it.</summary>
/// <remarks>
///     <para>
///         Read in <c>F3.exe</c> on December 15, 2026. <b>Clothes</b>: the template's own parts go on first, then every
///         item of its list in that order (0x40A430): an armor takes off what it names and puts its own parts on. A
///         part's model is the body model's name, an underscore and the part's name. <b>Covering</b>: a part's model
///         lists the regions of the body it hides (<see cref="VanBurenB3DFile.CoveredRegions" />); the body's groups of
///         those names are not drawn. <b>Pictures</b>: see <see cref="VanBurenJoinedPicture" />; here each group gets
///         the picture that fills its cell and coordinates for that picture alone, which draws the same. <b>Weapon</b>:
///         its model hangs on the bone <see cref="HandBone" /> (0x469CF0). <b>Pose</b>: the first frame of the idle
///         clip (<see cref="VanBurenIdleClip" />).
///     </para>
///     <para>
///         ⚠ Near miss: a creature template without any part is not naked by mistake. The body's own picture then shows
///         the underwear that the developers drew on the skin.
///     </para>
/// </remarks>
internal static class VanBurenFigureBuilder
{
    /// <summary>The bone that a held weapon hangs on.</summary>
    public const string HandBone = "R Handle_1";

    private const string ArmorKind = ".ARM";

    /// <summary>The groups that a composed creature always shows (<see cref="VanBurenCreature.Composed" />).</summary>
    private static readonly HashSet<string> Regions = new(StringComparer.OrdinalIgnoreCase)
    {
        "Head", "Chest", "UpperArms", "Hands", "Legs", "Feet", "Waist", "ForeArms", "Shins"
    };

    /// <summary>Builds a creature.</summary>
    /// <param name="template">The creature's template, for example <c>CrittersCow.CRT</c>.</param>
    /// <param name="source">What reads the install.</param>
    /// <returns>The creature, or null when the build lacks the template, its model or a triangle in it.</returns>
    public static VanBurenFigure? Build(string template, IVanBurenFigureSource source)
    {
        ArgumentNullException.ThrowIfNull(template);
        ArgumentNullException.ThrowIfNull(source);
        if (Read(template, source) is not { Template: { Model.Length: > 0 } entity } read ||
            source.FigureModel(entity.Model) is not { } body)
        {
            return null;
        }

        var creature = Quietly(() => VanBurenCreature.Read(read.Bytes, entity));
        var skin = Quietly(() => VanBurenEntityOverride.Read(read.Bytes, entity))?.Skin ?? string.Empty;
        var (worn, weapon) = Dress(creature, source);
        var parts = worn.Select(pair => (Part: pair.Key, pair.Value.Texture,
                Model: source.FigureModel(entity.Model + "_" + pair.Value.Name)))
            .Where(static part => part.Model is not null)
            .Select(static part => new DrawnPart(part.Part, part.Texture, part.Model!)).ToArray();
        var hold = weapon?.Hold ?? VanBurenWeaponHold.Unarmed;
        var clip = VanBurenIdleClip.Names(entity.Model, hold)
            .Select(name => (Name: name, Clip: source.FigureClip(name)))
            .FirstOrDefault(static found => found.Clip is not null);
        var pose = clip.Clip is not null && source.FigureSkeleton(entity.Model) is { } skeleton
            ? Quietly(() => VanBurenPose.At(skeleton, clip.Clip))
            : null;

        var meshes = new List<VanBurenB3DMesh>();
        var wardrobe = VanBurenJoinedPicture.IsPerson(entity.Model) ? new Wardrobe(skin, body, parts) : null;
        var covered = parts.SelectMany(static part => part.Model.CoveredRegions)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        Draw(body, group => !covered.Contains(group.Name) && Shows(creature, group));
        foreach (var part in parts)
        {
            Draw(part.Model, static _ => true);
        }

        var held = pose?.Bone(HandBone) is { } hand && weapon is { HeldModel.Length: > 0 } &&
                   source.FigureModel(weapon.HeldModel) is { } carried
            ? carried.Meshes.Select(mesh => VanBurenPose.Move(mesh, hand)).ToArray()
            : null;
        meshes.AddRange(held ?? []);
        return meshes.Any(static mesh => mesh.TriangleCount > 0)
            ? new VanBurenFigure(entity.Model, meshes, worn, held is null ? null : weapon!.HeldModel,
                pose is null ? null : clip.Name)
            : null;

        void Draw(VanBurenB3DFile file, Func<VanBurenB3DGroup, bool> shows)
        {
            foreach (var mesh in file.Meshes)
            {
                var drawn = wardrobe?.Dress(mesh) ?? mesh;
                drawn = drawn.With(drawn.Vertices, [.. drawn.Groups.Where(shows)]);
                meshes.Add(pose?.Bend(drawn, file.Bones) ?? drawn);
            }
        }
    }

    /// <summary>Puts on what a creature starts with.</summary>
    /// <param name="creature">The creature, or null for a template that reads as none.</param>
    /// <param name="source">What reads the items.</param>
    /// <returns>The parts worn, and the weapon in hand or null.</returns>
    private static (SortedDictionary<VanBurenBodyPart, VanBurenWornPart> Worn, VanBurenItem? Weapon) Dress(
        VanBurenCreature? creature, IVanBurenFigureSource source)
    {
        var worn = new SortedDictionary<VanBurenBodyPart, VanBurenWornPart>();
        VanBurenItem? weapon = null;
        foreach (var (part, value) in creature?.Parts ?? new Dictionary<VanBurenBodyPart, VanBurenWornPart>())
        {
            worn.Add(part, value);
        }

        foreach (var name in creature?.Items ?? [])
        {
            if (Read(name, source) is not { } read ||
                Quietly(() => VanBurenItem.Read(read.Bytes, read.Template)) is not { } item)
            {
                continue;
            }

            if (item.Hold is not null)
            {
                weapon = item;
            }

            if (!name.EndsWith(ArmorKind, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            foreach (var part in item.TakesOff)
            {
                worn.Remove(part);
            }

            foreach (var (part, value) in item.Parts)
            {
                worn[part] = value;
            }
        }

        return (worn, weapon);
    }

    private static bool Shows(VanBurenCreature? creature, VanBurenB3DGroup group)
    {
        return creature is not { Composed: true } || Regions.Contains(group.Name) ||
               creature.Groups.Contains(group.Name, StringComparer.OrdinalIgnoreCase);
    }

    private static (byte[] Bytes, VanBurenEntityTemplate Template)? Read(string name, IVanBurenFigureSource source)
    {
        return source.FigureTemplate(name) is { } bytes &&
               VanBurenEntityTemplate.TryParse(bytes, name, out var template, out _)
            ? (bytes, template)
            : null;
    }

    /// <summary>What a chunk or a skeleton says, or null when it does not read, and nothing uses it.</summary>
    private static T? Quietly<T>(Func<T?> read) where T : class
    {
        try
        {
            return read();
        }
        catch (InvalidDataException)
        {
            return null;
        }
    }

    private sealed record DrawnPart(VanBurenBodyPart Part, string Texture, VanBurenB3DFile Model);

    /// <summary>The pictures that fill the cells of one person's joined picture.</summary>
    private sealed class Wardrobe
    {
        private readonly Dictionary<VanBurenBodyPart, string> _pictures = [];
        private readonly string? _skin;

        public Wardrobe(string skin, VanBurenB3DFile body, IReadOnlyList<DrawnPart> parts)
        {
            _skin = skin.Length > 0 ? skin : OwnPicture(body, null);
            foreach (var part in parts)
            {
                if ((part.Texture.Length > 0 ? part.Texture : OwnPicture(part.Model, part.Part)) is { } picture)
                {
                    _pictures[part.Part] = picture;
                }
            }
        }

        /// <summary>The mesh with each group's picture and the coordinates for it.</summary>
        public VanBurenB3DMesh Dress(VanBurenB3DMesh mesh)
        {
            if (VanBurenJoinedPicture.CellsOf(mesh) is not { } cells)
            {
                return mesh;
            }

            return mesh.With(VanBurenJoinedPicture.ToOwn(mesh, cells), [
                .. mesh.Groups.Select((group, index) => PictureOf(cells[index]) is { } picture
                    ? group with { Textures = [picture] }
                    : group)
            ]);
        }

        private string? PictureOf(VanBurenPictureCell? cell)
        {
            return cell switch
            {
                null => null,
                { Part: { } part } => _pictures.GetValueOrDefault(part),
                _ => _skin
            };
        }

        /// <summary>The picture that a model names for the groups in one cell.</summary>
        private static string? OwnPicture(VanBurenB3DFile model, VanBurenBodyPart? part)
        {
            foreach (var mesh in model.Meshes)
            {
                if (VanBurenJoinedPicture.CellsOf(mesh) is not { } cells)
                {
                    continue;
                }

                for (var group = 0; group < cells.Length; group++)
                {
                    if (cells[group] is { } cell && cell.Part == part && mesh.Groups[group].Textures.Count > 0)
                    {
                        return mesh.Groups[group].Textures[0];
                    }
                }
            }

            return null;
        }
    }
}
