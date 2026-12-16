using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering;

/// <summary>
///     Resolves the authored horizontal front axis of a rigid <c>NiBillboardNode</c> submesh from
///     its indexed winding. Bethesda effects do not use one universal local-facing convention:
///     many cards face +Y, while FNV's <c>FXFireMeshSmall</c> / <c>FireBall09</c> faces -Y. The
///     rasterizer culls by winding, so re-aiming the wrong side at the camera can suppress every
///     triangle even though the renderer issued the draw.
/// </summary>
internal static class NifBillboardFacing
{
    // Only override the historical +Y convention when the mesh has a coherent horizontal front.
    // Closed/symmetric meshes have cancelling face normals and deliberately retain the old route.
    private const float MinHorizontalCoherence = 0.25f;
    private const float Epsilon = 1e-8f;

    // Oblivion.exe's facing threshold: the float 1e-12 at 0x00A7F7D8 (compares at 0x00721F4C and 0x0072221F).
    private const float NodeFrameEpsilon = 1e-12f;

    /// <summary>
    ///     Returns the area-weighted horizontal front direction established by triangle winding.
    ///     Degenerate, closed, or predominantly horizontal geometry falls back to +Y, preserving
    ///     the renderer's pre-existing billboard convention.
    /// </summary>
    internal static Vector2 ResolveFrontAxis(
        ReadOnlySpan<GpuMeshUploader.GpuVertex> vertices,
        ReadOnlySpan<ushort> indices)
    {
        ResolveOrientedArea(vertices, indices, out var orientedArea, out var totalArea);

        var horizontal = new Vector2(orientedArea.X, orientedArea.Y);
        var horizontalLength = horizontal.Length();
        if (!float.IsFinite(horizontalLength) || totalArea <= Epsilon ||
            horizontalLength < totalArea * MinHorizontalCoherence)
        {
            return Vector2.UnitY;
        }

        return horizontal / horizontalLength;
    }

    /// <summary>
    ///     Returns the coherent three-dimensional visible front. Unlike <see cref="ResolveFrontAxis" />,
    ///     this preserves a horizontal card's ±Z normal so Skyrim's face-center flame planes can pitch
    ///     toward the eye instead of being forced through the rotate-about-up path.
    /// </summary>
    internal static Vector3 ResolveFrontNormal(
        ReadOnlySpan<GpuMeshUploader.GpuVertex> vertices,
        ReadOnlySpan<ushort> indices)
    {
        ResolveOrientedArea(vertices, indices, out var orientedArea, out var totalArea);
        var length = orientedArea.Length();
        return float.IsFinite(length) && totalArea > Epsilon &&
               length >= totalArea * MinHorizontalCoherence
            ? orientedArea / length
            : Vector3.UnitY;
    }

    /// <summary>
    ///     Yaw that rotates <paramref name="authoredFrontAxis" /> onto the horizontal camera
    ///     direction. For +Y this is exactly the historical <c>atan2(toCamera) - pi/2</c> route.
    /// </summary>
    internal static float ResolveYaw(Vector2 authoredFrontAxis, Vector2 toCamera)
    {
        var front = NormalizeOr(authoredFrontAxis, Vector2.UnitY);
        var facing = NormalizeOr(toCamera, Vector2.UnitX);
        return MathF.Atan2(facing.Y, facing.X) - MathF.Atan2(front.Y, front.X);
    }

    /// <summary>
    ///     Resolves the authored billboard mode to a camera-facing rotation. Face-camera modes use
    ///     the inverse camera-forward direction; face-center modes use the per-object eye vector.
    ///     Rigid and minimized variants share the minimum-arc orientation until roll-controller data
    ///     is carried by the renderer, while every rotate-about-up spelling retains the historical yaw.
    /// </summary>
    internal static Matrix4x4 ResolveRotation(
        NifBillboardMode mode,
        Vector3 authoredFrontNormal,
        Vector3 toCamera,
        Vector3 cameraForward)
    {
        var target = mode is NifBillboardMode.AlwaysFaceCamera or NifBillboardMode.RigidFaceCamera
            ? NormalizeOr(-cameraForward, NormalizeOr(toCamera, Vector3.UnitY))
            : NormalizeOr(toCamera, Vector3.UnitY);

        if (mode is NifBillboardMode.RotateAboutUp or NifBillboardMode.BsRotateAboutUp or
            NifBillboardMode.RotateAboutUp2)
        {
            var authoredHorizontal = new Vector2(authoredFrontNormal.X, authoredFrontNormal.Y);
            var targetHorizontal = new Vector2(target.X, target.Y);

            // Gamebryo Y-up effect cards (TES4 FireTorchLarge / FXLightBeam02: a quad spanning
            // X × +Y with a near-vertical ±Z normal) have NO horizontal front, so the cylindrical
            // yaw left them lying flat — visible from above, edge-on/invisible head-on, while
            // retail shows an upright flame/beam. Erect the card's authored +Y height onto world
            // +Z first, then yaw its now-horizontal normal to the camera azimuth — the result is
            // still strictly cylindrical about world Z after erection (no per-frame pitch).
            // Geometry-keyed, not game-keyed: FNV/Skyrim rotate-about-up cards author coherent
            // horizontal normals and never enter this branch, and the degenerate-geometry UnitY
            // fallback (horizontal by construction) keeps its historical route.
            if (authoredHorizontal.LengthSquared() <
                MinHorizontalCoherence * MinHorizontalCoherence &&
                MathF.Abs(authoredFrontNormal.Z) >= MinHorizontalCoherence)
            {
                // Row-vector convention: v · E maps model +Y → world +Z; the ±Z normal lands on ∓Y.
                var erect = Matrix4x4.CreateRotationX(MathF.PI / 2f);
                var erectedNormal = Vector3.TransformNormal(
                    NormalizeOr(authoredFrontNormal, Vector3.UnitZ), erect);
                var erectedHorizontal = new Vector2(erectedNormal.X, erectedNormal.Y);
                return erect * Matrix4x4.CreateRotationZ(
                    ResolveYaw(erectedHorizontal, targetHorizontal));
            }

            return Matrix4x4.CreateRotationZ(ResolveYaw(authoredHorizontal, targetHorizontal));
        }

        return ResolveMinimumArc(
            NormalizeOr(authoredFrontNormal, Vector3.UnitY),
            target);
    }

    /// <summary>
    ///     True for the two TES4 billboard modes Oblivion.exe faces in the node's own frame: rotate-about-up (1) and
    ///     Bethesda's mode 5. Only these carry a <c>BillboardNodeFrame</c> (design FIRE-1 part C).
    /// </summary>
    internal static bool UsesNodeFrame(NifBillboardMode mode)
    {
        return mode is NifBillboardMode.RotateAboutUp or NifBillboardMode.BsRotateAboutUp;
    }

    /// <summary>
    ///     True for the two modes in which the node takes the axes of the camera, whatever its own rotation is: rigid toward
    ///     the camera's plane (2) and rigid toward the camera (4).
    /// </summary>
    internal static bool TakesCameraAxes(NifBillboardMode mode)
    {
        return mode is NifBillboardMode.RigidFaceCamera or NifBillboardMode.RigidFaceCenter;
    }

    /// <summary>True when a shape with a <c>BillboardNodeFrame</c> turns about its node and not about its own middle.</summary>
    internal static bool TurnsAboutNode(NifBillboardMode mode)
    {
        return UsesNodeFrame(mode) || TakesCameraAxes(mode);
    }

    /// <summary>
    ///     The camera-relative world matrix of a shape that turns about its node: <see cref="ResolveNodeFrameWorld" /> for
    ///     the modes of TES4, and TESV.exe's <c>NiBillboardNode::RotateToCamera</c> (0x00C41840) for the two rigid modes.
    ///     There local X is the camera's right, Y its up and Z the way to the camera, so a card that lies behind its node
    ///     stays behind it from every side, and a trail whose bones hang under the node turns with the rest.
    /// </summary>
    /// <param name="mode">A mode of <see cref="TurnsAboutNode" />.</param>
    /// <param name="nodeFrame">The node in the space of the vertices; for a rigid mode the frame that they were baked in.</param>
    /// <param name="instanceWorld">The placement of the model.</param>
    /// <param name="cameraPosition">The eye.</param>
    /// <param name="cameraForward">The way the camera looks; it never rolls.</param>
    /// <param name="renderOrigin">The origin of the camera-relative space.</param>
    internal static Matrix4x4 ResolveNodeWorld(
        NifBillboardMode mode,
        Matrix4x4 nodeFrame,
        Matrix4x4 instanceWorld,
        Vector3 cameraPosition,
        Vector3 cameraForward,
        Vector3 renderOrigin)
    {
        if (!TakesCameraAxes(mode))
        {
            return ResolveNodeFrameWorld(mode, nodeFrame, instanceWorld, cameraPosition, renderOrigin);
        }

        var position = Vector3.Transform(nodeFrame.Translation, instanceWorld);
        if (!Matrix4x4.Invert(nodeFrame, out var toNode))
        {
            toNode = Matrix4x4.CreateTranslation(-nodeFrame.Translation);
        }

        var back = NormalizeOr(-cameraForward, NormalizeOr(cameraPosition - position, Vector3.UnitY));
        var right = NormalizeOr(Vector3.Cross(Vector3.UnitZ, back), Vector3.UnitX);
        var up = Vector3.Cross(back, right);
        var turned = new Matrix4x4(
            right.X, right.Y, right.Z, 0f,
            up.X, up.Y, up.Z, 0f,
            back.X, back.Y, back.Z, 0f,
            0f, 0f, 0f, 1f);
        if (mode == NifBillboardMode.RigidFaceCenter)
        {
            turned *= ResolveMinimumArc(back, NormalizeOr(cameraPosition - position, back));
        }

        return toNode * Matrix4x4.CreateScale(UniformScaleOr1(nodeFrame) * UniformScaleOr1(instanceWorld)) * turned *
               Matrix4x4.CreateTranslation(position - renderOrigin);
    }

    /// <summary>
    ///     Oblivion.exe's <c>NiBillboardNode::RotateToCamera</c> (0x00721B70; design FIRE-1 D-5 Read, D-6
    ///     Emulated, both verified) in System.Numerics row-vector form, where row i is the image of the node's
    ///     local axis i. <paramref name="nodeRotation" /> is W0, the node's world rotation (unit rows, no
    ///     translation); <paramref name="nodePosition" /> and <paramref name="nodeScale" /> are its world
    ///     translation and uniform scale.
    ///     <list type="bullet">
    ///         <item>
    ///             Mode 1 (0x00721EC0): l = W0^T (c - p) / s; W0 turned about the node's OWN local Y by the azimuth
    ///             of (l.x, l.z), so local +Z faces the camera in the node frame. Below 1e-12 W0 is kept.
    ///         </item>
    ///         <item>
    ///             Mode 5 (0x00722170): W0 is discarded; d = (c - p) / s and (a, b) = (d.x, d.y) / |(d.x, d.y)| give
    ///             the fixed Z-up frame [[-b, 0, a], [a, 0, b], [0, 1, 0]] (column form, det +1): local Y up, local
    ///             +Z toward the camera. Below 1e-12 the rotation is identity.
    ///         </item>
    ///     </list>
    ///     Translation and scale are untouched (the tail at 0x00722292). A NaN eye vector returns W0 or identity
    ///     here where the engine's compare falls through to NaN (verdict C-6; no retail input reaches it).
    /// </summary>
    internal static Matrix4x4 ResolveNodeFrameRotation(
        NifBillboardMode mode,
        Matrix4x4 nodeRotation,
        Vector3 nodePosition,
        float nodeScale,
        Vector3 cameraPosition)
    {
        if (!UsesNodeFrame(mode))
        {
            throw new ArgumentOutOfRangeException(nameof(mode), mode,
                "Only TES4 rotate-about-up billboards (modes 1 and 5) face in the node frame.");
        }

        var eye = (cameraPosition - nodePosition) / nodeScale;
        if (mode == NifBillboardMode.BsRotateAboutUp)
        {
            var horizontal = MathF.Sqrt(eye.X * eye.X + eye.Y * eye.Y);
            if (!(horizontal >= NodeFrameEpsilon))
            {
                return Matrix4x4.Identity;
            }

            var a = eye.X / horizontal;
            var b = eye.Y / horizontal;
            return new Matrix4x4(
                -b, a, 0f, 0f,
                0f, 0f, 1f, 0f,
                a, b, 0f, 0f,
                0f, 0f, 0f, 1f);
        }

        var localX = Vector3.Dot(eye, new Vector3(nodeRotation.M11, nodeRotation.M12, nodeRotation.M13));
        var localZ = Vector3.Dot(eye, new Vector3(nodeRotation.M31, nodeRotation.M32, nodeRotation.M33));
        var length = MathF.Sqrt(localX * localX + localZ * localZ);
        if (!(length >= NodeFrameEpsilon))
        {
            return nodeRotation;
        }

        // Matrix4x4.CreateRotationY semantics: local +Z goes to (sin, 0, cos) = (l.x, 0, l.z) / |l|. Row form of the
        // engine's column-vector W0 Ry(theta) is Ry(theta)^T W0^T.
        var sin = localX / length;
        var cos = localZ / length;
        return new Matrix4x4(
            cos, 0f, -sin, 0f,
            0f, 1f, 0f, 0f,
            sin, 0f, cos, 0f,
            0f, 0f, 0f, 1f) * nodeRotation;
    }

    /// <summary>
    ///     The camera-relative world matrix of a TES4 node-frame billboard. The bake left the shape's vertices in the
    ///     stripped node frame (p_model = t_n + s_n L v, NifSceneGraphWalker), so the result maps p_model to
    ///     p + s_i R_faced (p_model - t_n) - renderOrigin: the engine's p + s_w R_faced (L v), with p the node's
    ///     world position through the placement, W0 = node rotation x placement rotation and s_w = s_i s_n. The
    ///     scale rule is the bake's (row-0 length, 1 when degenerate).
    /// </summary>
    internal static Matrix4x4 ResolveNodeFrameWorld(
        NifBillboardMode mode,
        Matrix4x4 nodeFrame,
        Matrix4x4 instanceWorld,
        Vector3 cameraPosition,
        Vector3 renderOrigin)
    {
        var instanceScale = UniformScaleOr1(instanceWorld);
        var nodeScale = UniformScaleOr1(nodeFrame);
        var nodeRotation = UnitRotation(nodeFrame, nodeScale) * UnitRotation(instanceWorld, instanceScale);
        var nodePosition = Vector3.Transform(nodeFrame.Translation, instanceWorld);
        var faced = ResolveNodeFrameRotation(
            mode, nodeRotation, nodePosition, instanceScale * nodeScale, cameraPosition);
        return Matrix4x4.CreateTranslation(-nodeFrame.Translation) * Matrix4x4.CreateScale(instanceScale) * faced *
               Matrix4x4.CreateTranslation(nodePosition - renderOrigin);
    }

    /// <summary>
    ///     |t_n| + max |v - t_n|: the sphere about the NIF origin that a node-frame card can reach while it turns
    ///     about its node origin t_n (the physics-lite hinge bound's form).
    /// </summary>
    internal static float NodeFrameReach(ReadOnlySpan<GpuMeshUploader.GpuVertex> vertices, Matrix4x4 nodeFrame)
    {
        var origin = nodeFrame.Translation;
        var reach = 0f;
        foreach (var vertex in vertices)
        {
            reach = MathF.Max(reach, Vector3.Distance(vertex.Position, origin));
        }

        return origin.Length() + reach;
    }

    private static float UniformScaleOr1(Matrix4x4 transform)
    {
        var scale = new Vector3(transform.M11, transform.M12, transform.M13).Length();
        return float.IsFinite(scale) && scale > float.Epsilon ? scale : 1f;
    }

    private static Matrix4x4 UnitRotation(Matrix4x4 transform, float scale)
    {
        var inverse = 1f / scale;
        return new Matrix4x4(
            transform.M11 * inverse, transform.M12 * inverse, transform.M13 * inverse, 0f,
            transform.M21 * inverse, transform.M22 * inverse, transform.M23 * inverse, 0f,
            transform.M31 * inverse, transform.M32 * inverse, transform.M33 * inverse, 0f,
            0f, 0f, 0f, 1f);
    }

    private static Matrix4x4 ResolveMinimumArc(Vector3 from, Vector3 to)
    {
        var dot = Math.Clamp(Vector3.Dot(from, to), -1f, 1f);
        if (dot >= 1f - 1e-6f)
        {
            return Matrix4x4.Identity;
        }

        var axis = Vector3.Cross(from, to);
        if (axis.LengthSquared() <= Epsilon)
        {
            // Anti-parallel vectors have infinitely many valid half-turn axes. Pick the most stable
            // perpendicular cardinal axis so the result is deterministic across tiny camera drift.
            var helper = MathF.Abs(from.Z) < 0.9f ? Vector3.UnitZ : Vector3.UnitY;
            axis = Vector3.Cross(from, helper);
        }

        axis = Vector3.Normalize(axis);
        return Matrix4x4.CreateFromAxisAngle(axis, MathF.Acos(dot));
    }

    private static void ResolveOrientedArea(
        ReadOnlySpan<GpuMeshUploader.GpuVertex> vertices,
        ReadOnlySpan<ushort> indices,
        out Vector3 orientedArea,
        out float totalArea)
    {
        orientedArea = Vector3.Zero;
        totalArea = 0f;
        for (var i = 0; i + 2 < indices.Length; i += 3)
        {
            var i0 = indices[i];
            var i1 = indices[i + 1];
            var i2 = indices[i + 2];
            if (i0 >= vertices.Length || i1 >= vertices.Length || i2 >= vertices.Length)
            {
                continue;
            }

            var cross = Vector3.Cross(
                vertices[i1].Position - vertices[i0].Position,
                vertices[i2].Position - vertices[i0].Position);
            var area = cross.Length();
            if (!float.IsFinite(area) || area <= Epsilon)
            {
                continue;
            }

            orientedArea += cross;
            totalArea += area;
        }
    }

    private static Vector2 NormalizeOr(Vector2 value, Vector2 fallback)
    {
        var lengthSquared = value.LengthSquared();
        return float.IsFinite(lengthSquared) && lengthSquared > Epsilon
            ? value / MathF.Sqrt(lengthSquared)
            : fallback;
    }

    private static Vector3 NormalizeOr(Vector3 value, Vector3 fallback)
    {
        var lengthSquared = value.LengthSquared();
        return float.IsFinite(lengthSquared) && lengthSquared > Epsilon
            ? value / MathF.Sqrt(lengthSquared)
            : fallback;
    }
}
