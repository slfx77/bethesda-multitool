namespace BethesdaMultitool.Core.Actors.Preview;

/// <summary>One animation as a sprite actor's catalog lists it, before any of its frames is read.</summary>
/// <param name="Key">A stable key for tests and file names: <c>aa</c>, <c>da</c>, <c>records-05</c>.</param>
/// <param name="Label">What the animation picker shows: "Walk (ab)", "Records 5 to 9".</param>
/// <param name="Detail">One short line naming what the clip is read from: "HMWARRAB.FRM", "TEXTURE.255".</param>
/// <param name="Variant">The clip's index in <see cref="ActorSpriteCatalog.Variants" />; 0 when there is one.</param>
internal sealed record ActorSpriteClipEntry(string Key, string Label, string Detail, int Variant);
