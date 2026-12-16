using System.Numerics;

namespace BethesdaMultitool.Core.Formats.VanBuren;

/// <summary>A rectangle of the joined picture, in texture coordinates.</summary>
/// <param name="Part">The part whose picture fills it, or null for the skin.</param>
/// <param name="Minimum">Its low corner.</param>
/// <param name="Maximum">Its high corner.</param>
internal sealed record VanBurenPictureCell(VanBurenBodyPart? Part, Vector2 Minimum, Vector2 Maximum)
{
    /// <summary>A coordinate of the joined picture as one of the part's own picture.</summary>
    /// <param name="joined">The coordinate.</param>
    public Vector2 ToOwn(Vector2 joined)
    {
        return (joined - Minimum) / (Maximum - Minimum);
    }
}

/// <summary>
///     The one picture that the game puts together for a person, out of the skin and the pictures of everything worn:
///     the texture coordinates of the people's models address it, not the picture the model names.
/// </summary>
/// <remarks>
///     <para>
///         Read in <c>F3.exe</c> on December 15, 2026: 0x564F90 stretches each picture over its cell, the cells stand
///         at 0x6FB128 as four doubles each, and 0x466920 decides who gets one, a creature whose model's name opens,
///         with case, with <c>HumM</c> or <c>HumF</c>. Weapons and other items keep their own picture.
///     </para>
///     <para>
///         ⚑ The cells do not overlap, so a group's coordinates alone say which cell it uses. Every group of 432
///         of the 434 people's models and parts lies in exactly one; the two skeletons (<c>HumMSkl</c>,
///         <c>HumFSkl</c>) use the whole of their own picture. ⚠ Near miss: taking the cell from the part's
///         name sends the bare arms and the chest inside a suit's model to the suit's cell; they show the skin.
///     </para>
/// </remarks>
internal static class VanBurenJoinedPicture
{
    /// <summary>How far outside its cell a coordinate may lie: rounding alone; none of the build's does.</summary>
    private const float Tolerance = 0.00001f;

    /// <summary>The cells, the skin's first.</summary>
    public static IReadOnlyList<VanBurenPictureCell> Cells { get; } =
    [
        new(null, new Vector2(0, 0), new Vector2(0.5f, 0.5f)),
        new(VanBurenBodyPart.Body, new Vector2(0, 0.5f), new Vector2(0.5f, 1)),
        new(VanBurenBodyPart.Shoulders, new Vector2(0.5f, 0), new Vector2(0.75f, 0.25f)),
        new(VanBurenBodyPart.Head, new Vector2(0.75f, 0), new Vector2(1, 0.25f)),
        new(VanBurenBodyPart.Back, new Vector2(0.5f, 0.5f), new Vector2(0.75f, 0.75f)),
        new(VanBurenBodyPart.Hands, new Vector2(0.75f, 0.25f), new Vector2(1, 0.5f)),
        new(VanBurenBodyPart.Feet, new Vector2(0.75f, 0.5f), new Vector2(1, 0.75f)),
        new(VanBurenBodyPart.Hair, new Vector2(0.5f, 0.25f), new Vector2(0.625f, 0.375f)),
        new(VanBurenBodyPart.Beard, new Vector2(0.5f, 0.375f), new Vector2(0.5625f, 0.4375f)),
        new(VanBurenBodyPart.Mustache, new Vector2(0.5f, 0.4375f), new Vector2(0.5625f, 0.5f)),
        new(VanBurenBodyPart.Ponytail, new Vector2(0.5625f, 0.4375f), new Vector2(0.625f, 0.5f)),
        new(VanBurenBodyPart.Eyes, new Vector2(0.625f, 0.375f), new Vector2(0.75f, 0.5f)),
        new(VanBurenBodyPart.Vanity, new Vector2(0.625f, 0.25f), new Vector2(0.75f, 0.375f))
    ];

    /// <summary>Whether a model is a person's body or a part made for one.</summary>
    /// <param name="model">The model's name as <c>resource.rht</c> lists it.</param>
    public static bool IsPerson(string model)
    {
        ArgumentNullException.ThrowIfNull(model);
        return model.StartsWith("HumM", StringComparison.Ordinal) || model.StartsWith("HumF", StringComparison.Ordinal);
    }

    /// <summary>The cell each group of a mesh uses.</summary>
    /// <param name="mesh">The mesh.</param>
    /// <returns>
    ///     The cells in the order of the groups, null for a group without triangles; or null when a group lies in no
    ///     cell, which makes the mesh none of those drawn with a joined picture.
    /// </returns>
    public static VanBurenPictureCell?[]? CellsOf(VanBurenB3DMesh mesh)
    {
        ArgumentNullException.ThrowIfNull(mesh);
        var cells = new VanBurenPictureCell?[mesh.Groups.Count];
        for (var group = 0; group < cells.Length; group++)
        {
            if (mesh.Groups[group].Indices is not { Length: > 0 } indices)
            {
                continue;
            }

            var minimum = new Vector2(float.MaxValue);
            var maximum = new Vector2(float.MinValue);
            foreach (var index in indices)
            {
                minimum = Vector2.Min(minimum, mesh.Vertices[index].TexCoord);
                maximum = Vector2.Max(maximum, mesh.Vertices[index].TexCoord);
            }

            cells[group] = Cells.FirstOrDefault(cell => Holds(cell, minimum, maximum));
            if (cells[group] is null)
            {
                return null;
            }
        }

        return cells;
    }

    /// <summary>
    ///     The meshes of a model with texture coordinates for the pictures their groups name, which is what a viewer
    ///     without the joined picture needs.
    /// </summary>
    /// <param name="file">
    ///     The model, parsed under the name <c>resource.rht</c> lists it by, with or without a folder and an extension.
    ///     ⚠ The name of its own node is another: <c>HumMNor_HaiMohawk</c> calls itself
    ///     <c>Male_Outfits{13}HaiMohawk</c>.
    /// </param>
    public static IReadOnlyList<VanBurenB3DMesh> MeshesOf(VanBurenB3DFile file)
    {
        ArgumentNullException.ThrowIfNull(file);
        var model = Path.GetFileNameWithoutExtension(file.Name);
        return IsPerson(model) ? [.. file.Meshes.Select(mesh => WithOwnPictures(model, mesh))] : file.Meshes;
    }

    /// <summary>One mesh of a model with texture coordinates for the pictures its groups name.</summary>
    /// <param name="model">The model's name.</param>
    /// <param name="mesh">The mesh.</param>
    /// <returns>The mesh itself, or for a person's model a copy with other coordinates.</returns>
    public static VanBurenB3DMesh WithOwnPictures(string model, VanBurenB3DMesh mesh)
    {
        ArgumentNullException.ThrowIfNull(mesh);
        return IsPerson(model) && CellsOf(mesh) is { } cells
            ? mesh.With(ToOwn(mesh, cells), mesh.Groups)
            : mesh;
    }

    /// <summary>The vertices of a mesh with coordinates in their own pictures.</summary>
    /// <param name="mesh">The mesh.</param>
    /// <param name="cells">The cells of its groups (<see cref="CellsOf" />).</param>
    internal static VanBurenB3DVertex[] ToOwn(VanBurenB3DMesh mesh, IReadOnlyList<VanBurenPictureCell?> cells)
    {
        var vertices = mesh.Vertices.ToArray();
        for (var group = 0; group < cells.Count; group++)
        {
            foreach (var index in mesh.Groups[group].Indices)
            {
                vertices[index] = mesh.Vertices[index] with
                {
                    TexCoord = cells[group]!.ToOwn(mesh.Vertices[index].TexCoord)
                };
            }
        }

        return vertices;
    }

    private static bool Holds(VanBurenPictureCell cell, Vector2 minimum, Vector2 maximum)
    {
        return minimum.X >= cell.Minimum.X - Tolerance && minimum.Y >= cell.Minimum.Y - Tolerance &&
               maximum.X <= cell.Maximum.X + Tolerance && maximum.Y <= cell.Maximum.Y + Tolerance;
    }
}
