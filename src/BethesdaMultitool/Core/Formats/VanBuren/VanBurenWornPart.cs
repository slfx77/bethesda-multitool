namespace BethesdaMultitool.Core.Formats.VanBuren;

/// <summary>A part that somebody wears.</summary>
/// <param name="Name">The part's name; its model is the body model's name, an underscore and this.</param>
/// <param name="Texture">The picture the part is drawn with, or empty.</param>
internal readonly record struct VanBurenWornPart(string Name, string Texture);
