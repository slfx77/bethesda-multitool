using System.Numerics;
using System.Text;
using BethesdaMultitool.Core.Formats.VanBuren;

namespace BethesdaMultitool.Tests.Core.Formats.VanBuren;

/// <summary>
///     Writes a synthetic <c>B3D 1.1</c> model of one mesh in the exporter's form, laid out as
///     <see cref="VanBurenB3dMeshTests" /> states it. No game data is copied.
/// </summary>
internal static class VanBurenTestModel
{
    /// <summary>The model's bytes.</summary>
    /// <param name="shader">The material's shader.</param>
    /// <param name="blend"><c>OPAQUE</c> or <c>ALPHABLEND</c>.</param>
    /// <param name="texture">The texture's name.</param>
    /// <param name="color">Every vertex's color, red, green, blue and alpha from 0 to 1.</param>
    /// <param name="positions">The corners, three a triangle; the file holds a tenth of them.</param>
    /// <returns>The file.</returns>
    public static byte[] Build(string shader, string blend, string texture, Vector4 color, params Vector3[] positions)
    {
        var bytes = new List<byte>(Encoding.ASCII.GetBytes(VanBurenB3DFile.Signature)) { 0x03 };
        Floats(1);
        bytes.Add(0x07);
        Text(shader);
        Text("Surface");
        Floats([.. Enumerable.Repeat(0.5f, 16), 1, 2]);
        Text(blend);
        Text("SILENT");
        Words(0, 0);
        bytes.AddRange([0x0A, 0x0C]);
        Text("Scene Root");
        bytes.AddRange([0x0A, 0x0C]);
        Text("Model");
        bytes.Add(0x0F);
        Text(string.Empty);
        Words((uint)positions.Length);
        foreach (var position in positions)
        {
            Floats(position.X / 10, position.Y / 10, position.Z / 10, 0, 1, 0, color.X, color.Y, color.Z, color.W);
            Words(1);
            Floats(0.25f, 0.75f);
            Words(0);
        }

        Words(1, 0);
        Text("Surface");
        Words(1);
        Text(texture);
        Words(0);
        bytes.Add(201);
        Words([(uint)positions.Length, .. Enumerable.Range(0, positions.Length).Select(static index => (uint)index)]);
        bytes.AddRange([0, 0, 0, 0x0B, 0x0B, 0x01]);
        return [.. bytes];

        void Text(string text)
        {
            bytes.AddRange(BitConverter.GetBytes((ushort)text.Length));
            bytes.AddRange(Encoding.ASCII.GetBytes(text));
        }

        void Floats(params float[] values)
        {
            bytes.AddRange(values.SelectMany(BitConverter.GetBytes));
        }

        void Words(params uint[] values)
        {
            bytes.AddRange(values.SelectMany(BitConverter.GetBytes));
        }
    }
}
