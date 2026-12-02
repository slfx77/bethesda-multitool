using System.Numerics;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;

/// <summary>The selected base head supplies a preview sphere when the original runtime FaceGen group is unavailable.</summary>
internal readonly record struct DialogueFaceFraming(Vector3 Center, float Radius)
{
    internal static DialogueFaceFraming? Measure(Func<IEnumerable<Vector3>> vertices)
    {
        var min = new Vector3(float.PositiveInfinity);
        var max = new Vector3(float.NegativeInfinity);
        foreach (var p in vertices())
        {
            if (!float.IsFinite(p.X) || !float.IsFinite(p.Y) || !float.IsFinite(p.Z)) return null;
            min = Vector3.Min(min, p);
            max = Vector3.Max(max, p);
        }
        if (!float.IsFinite(min.X)) return null;
        var center = (min + max) * 0.5f;
        var radiusSquared = 0f;
        foreach (var p in vertices()) radiusSquared = MathF.Max(radiusSquared, Vector3.DistanceSquared(center, p));
        return float.IsFinite(radiusSquared) && radiusSquared > 0f ? new(center, MathF.Sqrt(radiusSquared)) : null;
    }

    internal bool TryLens(BethesdaGame game, float eyeDistance, out Vector3 target, out float verticalFov)
    {
        target = Center;
        verticalFov = 0;
        if (game is not (BethesdaGame.Oblivion or BethesdaGame.FalloutNewVegas) ||
            !(eyeDistance > 0) || !float.IsFinite(eyeDistance) || !(Radius > 0) || !float.IsFinite(Radius)) return false;
        var vegas = game == BethesdaGame.FalloutNewVegas;
        if (vegas) target.Z -= 5;
        var nativeDegrees = MathF.Min(75, 100 * MathF.Atan((vegas ? 3.2f : 2.1f) * Radius / eyeDistance));
        verticalFov = 2 * MathF.Atan(0.75f * MathF.Tan(nativeDegrees * MathF.PI / 360));
        return float.IsFinite(verticalFov) && verticalFov > 0;
    }
}
