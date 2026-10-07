using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Modeling.Scene.Daggerfall;

/// <summary>
///     One flat sprite, a TEXTURE.nnn record, as the scene resolved it (<see cref="DaggerfallSceneFlats" />): the billboard
///     quad document of its frame 0 and the placement-shape copy the composer places, or why it is unresolved.
/// </summary>
/// <param name="Archive">The TEXTURE file number (the flat's texture bits &gt;&gt; 7).</param>
/// <param name="Record">The record (the flat's texture bits &amp; 0x7F).</param>
/// <param name="Name">The sprite's name, <c>TEXTURE.aaa#r</c>.</param>
/// <param name="Document">The quad document (native rows and diagnostics included), or null.</param>
/// <param name="Placement">The document without native rows and diagnostics, or null.</param>
/// <param name="Width">The record's width in pixels, or 0.</param>
/// <param name="Height">The record's height in pixels, or 0.</param>
/// <param name="ScaleX">
///     The record descriptor's raw +24 scale word (header +0x18), the one FALL.EXE sizes both axes by.
/// </param>
/// <param name="ScaleY">
///     The record descriptor's raw +26 word (header +0x1A), kept native: FALL.EXE never reads it; it equals ScaleX on
///     all 6,462 readable retail records.
/// </param>
/// <param name="IsFrame0">Whether the record holds more than frame 0, so the quad carries a frame-0 derivation.</param>
/// <param name="Reason">Why the sprite is unresolved (or, for a 16-bit factor of 0, drawn as nothing), or null.</param>
internal sealed record DaggerfallSceneFlat(
    int Archive,
    int Record,
    string Name,
    ModelDocument? Document,
    ModelDocument? Placement,
    int Width,
    int Height,
    short ScaleX,
    short ScaleY,
    bool IsFrame0,
    string? Reason)
{
    /// <summary>Whether the sprite resolved to a placeable document.</summary>
    public bool IsResolved => Placement is not null;

    /// <summary>Whether the sprite is an editor marker (TEXTURE.199, the set its header names "Editor Requred Flats").</summary>
    public bool IsEditor => Archive == DaggerfallSceneFlats.EditorArchive;
}
