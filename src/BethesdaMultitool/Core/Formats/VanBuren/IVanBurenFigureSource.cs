using BethesdaMultitool.Core.Formats.Granny;

namespace BethesdaMultitool.Core.Formats.VanBuren;

/// <summary>
///     What <see cref="VanBurenFigureBuilder" /> reads of an install. Names are those of <c>resource.rht</c>, compared
///     without case; each method returns null for a name the build lacks and for a member that does not read.
/// </summary>
internal interface IVanBurenFigureSource
{
    /// <summary>The bytes of an entity template.</summary>
    /// <param name="name">Its name and kind, for example <c>ArmorLeather_Outfit.ARM</c>.</param>
    byte[]? FigureTemplate(string name);

    /// <summary>A model.</summary>
    /// <param name="name">Its name.</param>
    VanBurenB3DFile? FigureModel(string name);

    /// <summary>A model's skeleton.</summary>
    /// <param name="model">The model's name, which the skeleton shares.</param>
    Gr2Skeleton? FigureSkeleton(string model);

    /// <summary>An animation clip.</summary>
    /// <param name="name">Its name.</param>
    Gr2AnimationClip? FigureClip(string name);
}
