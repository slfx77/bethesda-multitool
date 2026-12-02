using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Camera;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool;

/// <summary>Immutable camera values consumed by one native scene frame.</summary>
internal readonly record struct BethesdaSceneViewerCameraFrame(
    Matrix4x4 View,
    Matrix4x4 Projection,
    Matrix4x4 ViewProjection,
    Vector3 Position,
    Vector3 Target,
    Vector3 Forward,
    Vector3 Right,
    Vector3 Up,
    float NearPlane,
    float FarPlane);

/// <summary>
///     Small Z-up orbit camera for standalone assets and assembled actors. It is deliberately pure
///     model math: pointer ownership and frame invalidation stay in the WinUI control, while the
///     direct renderer receives a stable frame snapshot.
/// </summary>
internal sealed class BethesdaSceneViewerCamera
{
    private const float ZoomExponentPerWheelNotch = 0.16f;
    private const float FramingMargin = 1.2f;
    private const float MinimumElevationDegrees = -89f;
    private const float MaximumElevationDegrees = 89f;
    private bool _automaticProjectedFraming;
    private float? previousDialogueFov;

    private float _humanScale = 1f;
    private float _lastProjectedFramingAspect = float.NaN;
    private BethesdaViewerBounds? _projectedFramingBounds;
    private BethesdaViewerScenePurpose _scenePurpose;
    private float _sceneRadius = 100f;
    private float _framingRadius = 100f;

    internal BethesdaSceneViewerCamera()
    {
        var initialOrbit = BethesdaViewerPresentationPolicy.ResolveInitialOrbit(
            BethesdaViewerScenePurpose.Unspecified,
            dedicatedRawSky: false);
        AzimuthDegrees = initialOrbit.AzimuthDegrees;
        ElevationDegrees = initialOrbit.ElevationDegrees;
    }

    internal Vector3 Target { get; private set; }

    internal float Distance { get; private set; } = 300f;

    internal float AzimuthDegrees { get; private set; }

    internal float ElevationDegrees { get; private set; }

    internal float FieldOfViewRadians { get; set; } = MathF.PI / 3f;

    /// <summary>
    ///     The direction from the bounds' center toward the eye of every model tile whose source states no other: above,
    ///     from the northwest. A classic mesh tile states its own (<c>ClassicMeshThumbnailEye</c>, whose default is this).
    /// </summary>
    internal static Vector3 ModelThumbnailEyeDirection { get; } = new(-1, 1, 1);

    /// <summary>Fits complete model bounds with equal-axis orthographic foreshortening and a transparent-tile camera.</summary>
    /// <remarks>
    /// Bethesda uses Z up and conventional Y front. Looking from northwest and above projects +Y
    /// toward the lower left. Source geometry is not rotated and no actor pose or gaze is inferred.
    /// </remarks>
    internal static BethesdaSceneViewerCameraFrame CreateModelThumbnailFrame(BethesdaViewerBounds? bounds) =>
        CreateModelThumbnailFrame(bounds, ModelThumbnailEyeDirection);

    /// <summary>The same tile camera looking from a stated direction (a classic mesh tile's chosen octant).</summary>
    /// <remarks>
    /// The up hint stays +Z, so +Z is screen-up from a lower eye too: the camera looks up at the model, it does not
    /// roll it. Source geometry is not rotated.
    /// </remarks>
    /// <param name="bounds">Complete finite geometry bounds.</param>
    /// <param name="eyeDirection">Direction from the bounds' center toward the eye, finite, not parallel to Z.</param>
    /// <returns>The orthographic tile frame.</returns>
    /// <exception cref="ArgumentException">The bounds are missing or not finite.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The direction is not finite or has no horizontal part.</exception>
    internal static BethesdaSceneViewerCameraFrame CreateModelThumbnailFrame(BethesdaViewerBounds? bounds,
        Vector3 eyeDirection)
    {
        if (bounds is not { IsFinite: true } finite)
        {
            throw new ArgumentException("Model thumbnails require finite complete geometry bounds.", nameof(bounds));
        }

        if (!float.IsFinite(eyeDirection.X) || !float.IsFinite(eyeDirection.Y) || !float.IsFinite(eyeDirection.Z) ||
            (eyeDirection.X == 0f && eyeDirection.Y == 0f))
        {
            throw new ArgumentOutOfRangeException(nameof(eyeDirection), eyeDirection,
                "A model tile eye must be finite and not parallel to the +Z up hint.");
        }

        var sourceBounds = new Slfx77.Multitool.Core.Presentation.Bounds3(finite.Minimum, finite.Maximum);
        var frame = Slfx77.Multitool.Core.Presentation.CameraFraming.Orthographic(sourceBounds,
            eyeDirection, Vector3.UnitZ, 1f, minimumRadius: 0.001);
        var projection = frame.Projection * CameraState.ReverseZ;
        return new BethesdaSceneViewerCameraFrame(frame.View, projection, frame.View * projection,
            frame.Pose.Position, sourceBounds.Center, frame.Pose.Forward, frame.Pose.Right, frame.Pose.Up,
            frame.Lens.Near, frame.Lens.Far);
    }

    private float MinimumDistance => MathF.Max(_framingRadius * 0.05f, 0.01f * _humanScale);

    private float MaximumDistance => MathF.Max(_sceneRadius * 100f, MinimumDistance * 2f);

    /// <summary>Frames finite scene bounds and resets the scene-appropriate presentation view.</summary>
    internal void Frame(
        BethesdaViewerBounds? bounds,
        BethesdaGame game,
        BethesdaViewerScenePurpose purpose = BethesdaViewerScenePurpose.Unspecified,
        bool dedicatedRawSky = false)
    {
        if (previousDialogueFov is { } previous)
        {
            FieldOfViewRadians = previous;
            previousDialogueFov = null;
        }
        _scenePurpose = purpose;
        _humanScale = GameProfiles.HumanScaleFactor(game);
        if (!(_humanScale > 0f) || !float.IsFinite(_humanScale))
        {
            _humanScale = 1f;
        }

        var fallbackRadius = 100f * _humanScale;
        if (bounds is { IsFinite: true } finite &&
            finite.Maximum.X >= finite.Minimum.X &&
            finite.Maximum.Y >= finite.Minimum.Y &&
            finite.Maximum.Z >= finite.Minimum.Z)
        {
            Target = finite.Center;
            _sceneRadius = MathF.Max(finite.Size.Length() * 0.5f, fallbackRadius * 0.01f);
            _projectedFramingBounds = finite;
        }
        else
        {
            Target = Vector3.Zero;
            _sceneRadius = fallbackRadius;
            _projectedFramingBounds = null;
        }

        _framingRadius = _sceneRadius;
        _automaticProjectedFraming =
            _projectedFramingBounds.HasValue &&
            BethesdaViewerPerspectiveFramingPolicy.ShouldUseProjectedBoundsFit(purpose);
        _lastProjectedFramingAspect = float.NaN;

        // Actors use their established +Y front (native compass azimuth 0, horizon-level eye), while
        // arbitrary raw assets retain the useful three-quarter default. A camera-centred raw sky
        // keeps its inverse elevation so the FOV spans the authored horizon/upper hemisphere.
        var initialOrbit = BethesdaViewerPresentationPolicy.ResolveInitialOrbit(
            purpose,
            dedicatedRawSky);
        AzimuthDegrees = initialOrbit.AzimuthDegrees;
        ElevationDegrees = initialOrbit.ElevationDegrees;
        var halfFov = Math.Clamp(FieldOfViewRadians * 0.5f, 0.05f, 1.5f);
        Distance = MathF.Max(
            (_sceneRadius / MathF.Sin(halfFov)) * FramingMargin,
            MinimumDistance);
    }

    /// <summary>Stand at the actor viewer's established full-scene distance and aim at the selected base head.</summary>
    internal bool FrameDialogue(BethesdaViewerBounds scene, DialogueFaceFraming face, BethesdaGame game)
    {
        Frame(scene, game, BethesdaViewerScenePurpose.NpcAppearance);
        if (!face.TryLens(game, Distance, out var target, out var fov)) return false;
        previousDialogueFov = FieldOfViewRadians;
        FieldOfViewRadians = fov;
        Target = target;
        _framingRadius = face.Radius;
        _sceneRadius += Vector3.Distance(scene.Center, target);
        _automaticProjectedFraming = false;
        return true;
    }

    /// <summary>Fits a selected actor region while retaining the complete scene's depth range and geometry.</summary>
    /// <param name="sceneBounds">Complete posed bounds retained for the far depth range.</param>
    /// <param name="portraitBounds">The qualified regional camera fit.</param>
    /// <param name="game">The source game's established scale.</param>
    internal void FrameActorPortrait(BethesdaViewerBounds sceneBounds, BethesdaViewerBounds portraitBounds,
        BethesdaGame game)
    {
        Frame(sceneBounds, game, BethesdaViewerScenePurpose.NpcAppearance);
        if (!portraitBounds.IsFinite || portraitBounds.Size.X <= 0f || portraitBounds.Size.Z <= 0f)
        {
            return;
        }
        Target = portraitBounds.Center;
        // Moving the target must not put distant complete-actor geometry outside the depth range.
        _sceneRadius += Vector3.Distance(sceneBounds.Center, Target);
        _framingRadius = portraitBounds.Size.Length() * 0.5f;
        _projectedFramingBounds = portraitBounds;
        _automaticProjectedFraming = true;
        _lastProjectedFramingAspect = float.NaN;
        AzimuthDegrees = BethesdaActorPortraitPolicy.AzimuthDegrees;
        ElevationDegrees = 0f;
    }

    /// <summary>Frame a face-up rest pose using the standing portrait camera in the actor's own basis.</summary>
    internal static BethesdaSceneViewerCameraFrame CreateSupinePortraitFrame(BethesdaViewerBounds scene,
        BethesdaViewerBounds portrait, BethesdaGame game)
    {
        static BethesdaViewerBounds Upright(BethesdaViewerBounds bounds) => new(
            new Vector3(bounds.Minimum.X, bounds.Minimum.Z, -bounds.Maximum.Y),
            new Vector3(bounds.Maximum.X, bounds.Maximum.Z, -bounds.Minimum.Y));
        static Vector3 ToWorld(Vector3 v) => new(v.X, -v.Z, v.Y);

        var camera = new BethesdaSceneViewerCamera();
        camera.FrameActorPortrait(Upright(scene), Upright(portrait), game);
        var frame = camera.GetFrame(1f);
        var eye = ToWorld(frame.Position);
        var target = ToWorld(frame.Target);
        var up = ToWorld(frame.Up);
        var view = Matrix4x4.CreateLookAt(eye, target, up);
        return frame with
        {
            View = view,
            ViewProjection = view * frame.Projection,
            Position = eye,
            Target = target,
            Up = up,
            Forward = ToWorld(frame.Forward),
            Right = ToWorld(frame.Right)
        };
    }

    internal void Orbit(Vector2 pixelDelta)
    {
        var orbitDelta = BethesdaViewerPresentationPolicy.OrbitDegreesForPointerDelta(
            pixelDelta,
            _scenePurpose);
        if (orbitDelta == Vector2.Zero) return;

        AzimuthDegrees = NormalizeDegrees(AzimuthDegrees + orbitDelta.X);
        ElevationDegrees = Math.Clamp(
            ElevationDegrees + orbitDelta.Y,
            MinimumElevationDegrees,
            MaximumElevationDegrees);
        _automaticProjectedFraming = false;
    }

    internal void Pan(Vector2 pixelDelta, float viewportHeight)
    {
        if (!(viewportHeight > 0f) ||
            !float.IsFinite(pixelDelta.X) ||
            !float.IsFinite(pixelDelta.Y))
        {
            return;
        }

        var (_, _, right, up) = ResolveBasis();
        var worldPerPixel =
            2f * Distance * MathF.Tan(FieldOfViewRadians * 0.5f) / viewportHeight;
        Target += (-right * pixelDelta.X + up * pixelDelta.Y) * worldPerPixel;
        _automaticProjectedFraming = false;
    }

    internal void Zoom(float wheelDelta)
    {
        if (!float.IsFinite(wheelDelta) || MathF.Abs(wheelDelta) < float.Epsilon) return;

        var notches = wheelDelta / 120f;
        Distance = Math.Clamp(
            Distance * MathF.Exp(-notches * ZoomExponentPerWheelNotch),
            MinimumDistance,
            MaximumDistance);
        _automaticProjectedFraming = false;
    }

    internal BethesdaSceneViewerCameraFrame GetFrame(float aspectRatio)
    {
        var aspect = float.IsFinite(aspectRatio) && aspectRatio > 0f ? aspectRatio : 1f;
        var (eyeDirection, forward, right, up) = ResolveBasis();
        if (_automaticProjectedFraming &&
            _projectedFramingBounds is { } projectedBounds &&
            (!float.IsFinite(_lastProjectedFramingAspect) ||
             MathF.Abs(_lastProjectedFramingAspect - aspect) > 0.0001f) &&
            BethesdaViewerPerspectiveFramingPolicy.TryResolveProjectedBoundsDistance(
                projectedBounds,
                eyeDirection,
                right,
                up,
                FieldOfViewRadians,
                aspect,
                out var projectedDistance))
        {
            Distance = Math.Clamp(projectedDistance, MinimumDistance, MaximumDistance);
            _lastProjectedFramingAspect = aspect;
        }

        var position = Target + eyeDirection * Distance;
        var nearPlane = MathF.Max(_framingRadius * 0.0001f, 0.001f * _humanScale);
        nearPlane = MathF.Min(nearPlane, MathF.Max(Distance * 0.25f, 0.001f * _humanScale));
        var farPlane = MathF.Max(Distance + _sceneRadius * 4f, nearPlane * 1024f);
        var view = Matrix4x4.CreateLookAt(position, Target, Vector3.UnitZ);
        var projection = Matrix4x4.CreatePerspectiveFieldOfView(
                             FieldOfViewRadians,
                             aspect,
                             nearPlane,
                             farPlane) *
                         CameraState.ReverseZ;

        return new BethesdaSceneViewerCameraFrame(
            view,
            projection,
            view * projection,
            position,
            Target,
            forward,
            right,
            up,
            nearPlane,
            farPlane);
    }

    private (Vector3 EyeDirection, Vector3 Forward, Vector3 Right, Vector3 Up) ResolveBasis()
    {
        var eyeDirection = OrthoViewProjBuilder.EyeDirection(AzimuthDegrees, ElevationDegrees);
        var (right, up) = OrthoViewProjBuilder.CameraBasis(AzimuthDegrees, ElevationDegrees);
        return (eyeDirection, -eyeDirection, right, up);
    }

    private static float NormalizeDegrees(float degrees)
    {
        var normalized = degrees % 360f;
        return normalized < 0f ? normalized + 360f : normalized;
    }
}
