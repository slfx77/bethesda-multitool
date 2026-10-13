using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;

namespace BethesdaMultitool.Core.Modeling.Scene.BrotherhoodOfSteel;

/// <summary>What one ground record became in the collision layer (<see cref="BosLevelSceneGround" />).</summary>
internal sealed class BosLevelSceneGroundRecord
{
    /// <summary>The record, as stored.</summary>
    public required BosGroundRecord Record { get; init; }

    /// <summary>The outcome.</summary>
    public required BosLevelSceneGroundRecordKind Kind { get; init; }

    /// <summary>The record's node in the ground document, or null when it is not drawn.</summary>
    public int? Node { get; init; }

    /// <summary>How many ground cell lists name the record (the point query tries it only in those cells).</summary>
    public required int Lists { get; init; }

    /// <summary>
    ///     The determinant of the node's local (u, v) to world (x, y) map: 1 / (c^2 + s^2) with c, s the stored cosine and
    ///     sine over 32767, negative for a mirrored record (flag bit 0); 0 when the frame is degenerate.
    /// </summary>
    public required double Determinant { get; init; }

    /// <summary>The length of the stored (cosine, sine) over 32767: 1 for a unit frame.</summary>
    public required double FrameScale { get; init; }

    /// <summary>
    ///     How far the drawn patch's footprint (its samples' cells, mapped to the world) reaches past the record's
    ///     rectangle on any side, world units; 0 inside it. The point query never answers outside the rectangle.
    /// </summary>
    public double ExtentPastRectangle { get; init; }

    /// <summary>The drawn samples whose cell centre maps outside the record's rectangle.</summary>
    public int SamplesOutsideRectangle { get; init; }

    /// <summary>Why the record is not drawn, or null.</summary>
    public string? Reason { get; init; }

    /// <summary>True when the record places its patch's mesh.</summary>
    public bool IsDrawn => Kind == BosLevelSceneGroundRecordKind.Drawn;
}
