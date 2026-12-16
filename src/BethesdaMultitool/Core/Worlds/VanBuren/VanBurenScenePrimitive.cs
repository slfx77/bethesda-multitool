using System.Numerics;
using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Worlds.VanBuren;

/// <summary>The triangles of one material as they are gathered: every vertex once, in the 3D view's frame.</summary>
/// <param name="light">The light that multiplies the vertex colors, or null where the shader leaves them out.</param>
/// <param name="vertexAlpha">Whether the vertex colors' alpha counts.</param>
internal sealed class VanBurenScenePrimitive(VanBurenVertexLight? light, bool vertexAlpha)
{
    private readonly List<int> _indices = [];
    private readonly List<Vector2> _lightCoordinates = [];
    private readonly Dictionary<(int Buffer, int Index), int> _slots = [];
    private readonly List<SceneVertex> _vertices = [];

    /// <summary>Adds a corner; three make a triangle.</summary>
    /// <param name="buffer">The stored vertex buffer.</param>
    /// <param name="index">The vertex in it.</param>
    /// <param name="vertex">The stored vertex.</param>
    public void Add(int buffer, int index, in VanBurenSceneCorner vertex)
    {
        if (!_slots.TryGetValue((buffer, index), out var slot))
        {
            slot = _vertices.Count;
            _slots.Add((buffer, index), slot);
            _vertices.Add(new SceneVertex(VanBurenWorldFrame.ToScene(vertex.Position), Direction(vertex.Normal),
                Color(vertex), vertex.Texture));
            _lightCoordinates.Add(vertex.Light);
        }

        _indices.Add(slot);
    }

    /// <summary>The gathered triangles.</summary>
    /// <param name="material">Their material.</param>
    /// <param name="index">Its place in the document.</param>
    /// <returns>The primitive, with the light map's coordinates when the material has a light map.</returns>
    public ScenePrimitive ToScene(SceneMaterial material, int index)
    {
        ArgumentNullException.ThrowIfNull(material);
        return new ScenePrimitive(material.Name, _vertices, _indices, index,
            additionalTextureCoordinates: material.OcclusionTexture is null
                ? null
                : [new SceneTextureCoordinates(_lightCoordinates)]);
    }

    /// <summary>The normal in the view's frame; straight up for one that is stored as zero.</summary>
    private static Vector3 Direction(Vector3 stored)
    {
        var length = stored.Length();
        return length > 0 && float.IsFinite(length) ? VanBurenWorldFrame.ToScene(stored / length) : Vector3.UnitZ;
    }

    /// <summary>The vertex color times the light as a document stores colors: linear light, straight alpha.</summary>
    private Vector4 Color(in VanBurenSceneCorner vertex)
    {
        var alpha = vertexAlpha ? Math.Clamp(vertex.Color.W, 0, 1) : 1;
        if (light is null)
        {
            return new Vector4(1, 1, 1, alpha);
        }

        var lit = light.At(vertex.Position, vertex.Normal);
        return new Vector4(Linear(vertex.Color.X * lit.X), Linear(vertex.Color.Y * lit.Y),
            Linear(vertex.Color.Z * lit.Z), alpha);
    }

    private static float Linear(float display)
    {
        var value = Math.Clamp(display, 0, 1);
        return value <= 0.04045f ? value / 12.92f : MathF.Pow((value + 0.055f) / 1.055f, 2.4f);
    }
}

/// <summary>A stored vertex, of a level or of an object.</summary>
/// <param name="Position">The position, in the stored frame.</param>
/// <param name="Normal">The normal, likewise.</param>
/// <param name="Color">The color as stored, red, green, blue and alpha from 0 to 1.</param>
/// <param name="Texture">The texture coordinate.</param>
/// <param name="Light">The light map coordinate.</param>
internal readonly record struct VanBurenSceneCorner(
    Vector3 Position,
    Vector3 Normal,
    Vector4 Color,
    Vector2 Texture,
    Vector2 Light);
