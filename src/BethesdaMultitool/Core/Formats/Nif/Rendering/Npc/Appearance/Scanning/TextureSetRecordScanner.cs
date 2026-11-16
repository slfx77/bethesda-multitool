using BethesdaMultitool.Core.Formats.Esm.Conversion.Models;
using BethesdaMultitool.Core.Formats.Esm.Conversion.Processing;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Utils;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Appearance.Scanning;

/// <summary>
///     Retains a TXST's eight authored file slots (Skyrim TX00-TX07; Fallout 3 and New Vegas use TX00-TX05) without
///     shader-slot guessing.
/// </summary>
internal static class TextureSetRecordScanner
{
    internal static TextureSetRecord? Process(byte[] data, bool bigEndian, AnalyzerRecordInfo record)
    {
        var bytes = NpcRecordDataReader.ReadRecordData(data, bigEndian, record);
        if (bytes is null)
        {
            return null;
        }
        var paths = new string?[8];
        string? editorId = null;
        ushort flags = 0;
        foreach (var field in EsmRecordParser.ParseSubrecords(bytes, bigEndian))
        {
            if (field.Signature == "EDID")
            {
                editorId = EsmRecordParser.GetSubrecordString(field);
            }
            else if (field.Signature is "TX00" or "TX01" or "TX02" or "TX03" or "TX04" or "TX05" or "TX06" or "TX07")
            {
                paths[field.Signature[3] - '0'] = EsmRecordParser.GetSubrecordString(field);
            }
            else if (field.Signature == "DNAM" && field.Data.Length == 2)
            {
                flags = BinaryUtils.ReadUInt16(field.Data, 0, bigEndian);
            }
        }
        return new TextureSetRecord
        {
            FormId = record.FormId, EditorId = editorId, Flags = flags,
            DiffuseTexture = paths[0], NormalTexture = paths[1], EnvironmentTexture = paths[2],
            GlowTexture = paths[3], ParallaxTexture = paths[4], EnvironmentMapTexture = paths[5],
            Texture06 = paths[6], Texture07 = paths[7], Offset = record.Offset, IsBigEndian = bigEndian
        };
    }
}
