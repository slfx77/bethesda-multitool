using System.Numerics;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Lighting;

/// <summary>Nearest-first ordering, used only when a placed-light cap is exceeded.</summary>
internal static class PlacedLightDistanceOrder
{
    /// <summary>
    ///     Keeps the camera-capturing comparison out of the common empty/within-budget paths.
    ///     A lambda in either caller allocates its closure even when that caller never sorts.
    /// </summary>
    internal static void Sort(List<PlacedLight> lights, Vector3 cameraPosition)
    {
        lights.Sort((left, right) =>
        {
            var distanceOrder = Vector3.DistanceSquared(left.Position, cameraPosition)
                .CompareTo(Vector3.DistanceSquared(right.Position, cameraPosition));
            return distanceOrder != 0 ? distanceOrder : left.FormId.CompareTo(right.FormId);
        });
    }
}
