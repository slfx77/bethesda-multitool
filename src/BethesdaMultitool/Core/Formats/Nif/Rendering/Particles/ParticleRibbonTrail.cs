// SPDX-License-Identifier: 0BSD
using System.Numerics;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Particles;

/// <summary>
///     The growing ribbon of one particle, as BSStripPSysData::UpdatePoints moves it (TESV.exe EB4140): the newest point follows
///     the particle, a new one starts each sixtieth of a second, and the oldest slides along until its time is over. A dead
///     particle adds nothing more; it goes when one point is left (BSStripPSysData::RemoveParticle, EB4040).
/// </summary>
/// <param name="ribbon">The stored values of the system.</param>
internal sealed class ParticleRibbonTrail(ParticleRibbonDefinition ribbon)
{
    private const float Tolerance = 1e-4f;

    private readonly List<Stop> _stops = [];
    private float _lastUpdate = float.NegativeInfinity;
    private float _lastStop = float.NegativeInfinity;
    private float _slide;
    private int _most;

    /// <summary>Whether a dead particle can go.</summary>
    internal bool IsSpent => _stops.Count <= 1;

    /// <summary>Moves the ribbon on.</summary>
    /// <param name="time">The clock of the system in seconds.</param>
    /// <param name="place">The place of the particle.</param>
    /// <param name="width">The size of the particle, which is the whole width of the ribbon.</param>
    /// <param name="color">The color of the particle.</param>
    /// <param name="alive">Whether the particle still lives.</param>
    internal void Advance(float time, Vector3 place, float width, Vector4 color, bool alive)
    {
        if (time - _lastUpdate < ribbon.UpdateInterval - Tolerance)
        {
            return;
        }

        _lastUpdate = time;
        if (alive)
        {
            Follow(time, place, width * 0.5f, color);
        }

        Shorten(time - ribbon.Duration);
    }

    /// <summary>The ribbon as it stands.</summary>
    /// <returns>The ribbon; null with fewer than two points.</returns>
    internal ParticleRibbon? Shape()
    {
        if (_stops.Count < 2)
        {
            return null;
        }

        var points = new ParticleRibbonPoint[_stops.Count];
        for (var i = 0; i < points.Length; i++)
        {
            points[i] = _stops[i].Point;
        }

        points[0] = points[0].Towards(points[1], _slide);
        return new ParticleRibbon(points, 1f / (_most - 1));
    }

    private void Follow(float time, Vector3 place, float halfWidth, Vector4 color)
    {
        if ((time - _lastStop > ParticleRibbonDefinition.PointInterval || _stops.Count < 2) && _stops.Count < ribbon.RingLength - 1)
        {
            _lastStop = time;
        }
        else
        {
            _stops.RemoveAt(_stops.Count - 1);
        }

        ParticleRibbonFrame? frame = null;
        if (_stops.Count > 0)
        {
            // The way on from the point before shows only now.
            var last = _stops[^1];
            frame = ParticleRibbonFrame.At(_stops.Count > 1 ? _stops[^2].Frame : null, last.Place, place);
            _stops[^1] = last with { Frame = frame };
        }

        _stops.Add(new Stop(time, place, halfWidth, color, frame));
        _most = Math.Max(_most, _stops.Count);
    }

    private void Shorten(float oldest)
    {
        _slide = 0f;
        while (_stops.Count > 0 && _stops[0].Time < oldest)
        {
            if (_stops.Count > 1 && _stops[1].Time >= oldest)
            {
                _slide = (oldest - _stops[0].Time) / (_stops[1].Time - _stops[0].Time);
                return;
            }

            _stops.RemoveAt(0);
        }
    }

    private readonly record struct Stop(float Time, Vector3 Place, float HalfWidth, Vector4 Color, ParticleRibbonFrame? Frame)
    {
        internal ParticleRibbonPoint Point => new(Place, (Frame?.First ?? Vector3.Zero) * HalfWidth,
            (Frame?.Second ?? Vector3.Zero) * HalfWidth, Color);
    }
}
