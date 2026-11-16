using System.Text;
using BethesdaMultitool.Core.Formats.Travels.OblivionMobile;

namespace BethesdaMultitool.Tests.Core.Formats.Travels;

/// <summary>
///     Synthetic Oblivion mobile <c>.scr</c> bytes, written from the format's literal BIG-endian layout (the label count,
///     the table in DESCENDING id order with absolute offsets, the definition blocks, then each chunk behind its
///     <c>00 id 01</c> marker), as <c>OblivionMobileScriptTests</c> assembles its fixtures. No production writer is used.
/// </summary>
internal static class OblivionMobileScriptBytes
{
    /// <summary>One label's code.</summary>
    /// <param name="id">The label.</param>
    /// <param name="code">The code bytes.</param>
    /// <returns>The chunk.</returns>
    public static (byte Id, byte[] Code) Chunk(byte id, params byte[] code)
    {
        return (id, code);
    }

    /// <summary>A whole script: chunks given in ascending id order, which is the order their code appears in.</summary>
    /// <param name="chunks">The chunks.</param>
    /// <param name="definitions">The definition bytes between the table and the first marker.</param>
    /// <returns>The bytes.</returns>
    public static byte[] Build(IReadOnlyList<(byte Id, byte[] Code)> chunks, params byte[] definitions)
    {
        var headerLength = 1 + OblivionMobileScript.LabelEntryLength * chunks.Count;
        var offsets = new int[chunks.Count];
        var cursor = headerLength + definitions.Length;
        for (var i = 0; i < chunks.Count; i++)
        {
            cursor += OblivionMobileScript.MarkerLength;
            offsets[i] = cursor;
            cursor += chunks[i].Code.Length;
        }

        var bytes = new List<byte>(cursor) { (byte)chunks.Count };
        for (var i = chunks.Count - 1; i >= 0; i--)
        {
            bytes.Add(chunks[i].Id);
            bytes.Add((byte)(offsets[i] >> 8));
            bytes.Add((byte)(offsets[i] & 0xFF));
        }

        bytes.AddRange(definitions);
        for (var i = 0; i < chunks.Count; i++)
        {
            bytes.Add(OblivionMobileScript.MarkerLead);
            bytes.Add(chunks[i].Id);
            bytes.Add(OblivionMobileScript.MarkerTail);
            bytes.AddRange(chunks[i].Code);
        }

        return bytes.ToArray();
    }

    /// <summary>A u8-length ASCII string.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The length byte, then the bytes.</returns>
    public static byte[] Text8(string text)
    {
        var bytes = Encoding.ASCII.GetBytes(text);
        return [(byte)bytes.Length, .. bytes];
    }

    /// <summary>
    ///     SPAWN (opcode 15): the BIG-endian text word (0 none, 0xFxxx a lang id, else an inline length), the inline bytes,
    ///     the slot, the template, then x and y BIG-endian.
    /// </summary>
    public static byte[] Spawn(int word, byte slot, byte template, int x, int y, string inline = "")
    {
        return
        [
            0x0F, (byte)((word >> 8) & 0xFF), (byte)(word & 0xFF), .. Encoding.ASCII.GetBytes(inline), slot, template,
            (byte)((x >> 8) & 0xFF), (byte)(x & 0xFF), (byte)((y >> 8) & 0xFF), (byte)(y & 0xFF)
        ];
    }

    /// <summary>LOADMAP (opcode 8): the tile map and the atlas, each a u8-length string.</summary>
    public static byte[] LoadMap(string tileMap, string atlas)
    {
        return [0x08, .. Text8(tileMap), .. Text8(atlas)];
    }

    /// <summary>The test's text table: 38 "Gold", 414 "Champion", nothing else.</summary>
    /// <param name="id">The lang id.</param>
    /// <returns>The text, or null.</returns>
    public static string? Lang(int id)
    {
        return id switch
        {
            38 => "Gold",
            414 => "Champion",
            _ => null
        };
    }

    /// <summary>
    ///     <c>startup.scr</c>'s bytes: actor template 1 (kind 0, key 0 = 1, key 1 = <c>/oh_pc.cml</c>) and label 1, a lone
    ///     RET; 25 bytes, label 1 at 24.
    /// </summary>
    public static byte[] StartupBytes()
    {
        return Build([Chunk(1, 0x02)], [0x1E, 0x00, 0x00, 0x01, 0x01, .. Text8("/oh_pc.cml"), 0x1F]);
    }

    /// <summary><see cref="StartupBytes" /> parsed as <c>startup.scr</c>.</summary>
    public static OblivionMobileScript Startup()
    {
        return OblivionMobileScript.Parse(StartupBytes(), "startup.scr");
    }
}
