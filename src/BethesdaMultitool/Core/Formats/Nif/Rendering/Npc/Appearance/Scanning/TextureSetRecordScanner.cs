using BethesdaMultitool.Core.Formats.Esm.Conversion.Models;
using BethesdaMultitool.Core.Formats.Esm.Conversion.Processing;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Utils;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Appearance.Scanning;

/// <summary>
///     Retains a TXST's authored file slots (including Fallout 76 TX08/TX09) (Skyrim TX00-TX07; Fallout 3 and New Vegas use TX00-TX05) without
///     shader-slot guessing.
/// </summary>
internal static class TextureSetRecordScanner
{
    internal static TextureSetRecord? Process(byte[] data, bool bigEndian, AnalyzerRecordInfo record,
        BethesdaGame game = BethesdaGame.Unknown)
    {
        var bytes = NpcRecordDataReader.ReadRecordData(data, bigEndian, record);
        if (bytes is null)
        {
            return null;
        }
        var paths = new string?[10];
        string? editorId = null;
        string? materialPath = null;
        ushort flags = 0;
        foreach (var field in EsmRecordParser.ParseSubrecords(bytes, bigEndian))
        {
            if (field.Signature == "EDID")
            {
                editorId = EsmRecordParser.GetSubrecordString(field);
            }
            else if (field.Signature == "MNAM")
            {
                materialPath = EsmRecordParser.GetSubrecordString(field);
            }
            else if (field.Signature is "TX00" or "TX01" or "TX02" or "TX03" or "TX04" or "TX05" or "TX06" or "TX07")
            {
                paths[field.Signature[3] - '0'] = EsmRecordParser.GetSubrecordString(field);
            }
            else if (game == BethesdaGame.Fallout76 && field.Signature is "TX08" or "TX09")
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
            FormId = record.FormId, EditorId = editorId, Flags = flags, MaterialPath = materialPath,
            DiffuseTexture = paths[0], NormalTexture = paths[1], EnvironmentTexture = paths[2],
            GlowTexture = paths[3], ParallaxTexture = paths[4], EnvironmentMapTexture = paths[5],
            Texture06 = paths[6], Texture07 = paths[7], Texture08 = paths[8], Texture09 = paths[9], Offset = record.Offset, IsBigEndian = bigEndian
        };
    }
}
