using BethesdaMultitool.Core.Formats.Esm.Models.Records.Character;
using BethesdaMultitool.Core.Formats.SaveGame.Models;
using BethesdaMultitool.Core.Formats.SaveGame.Reading;

namespace BethesdaMultitool.Core.Formats.SaveGame.Decoding;

/// <summary>
///     Decodes the face part of a changed NPC_ record as TESNPC::SaveGame writes it (0x82441C48 in the 2010-8-22
///     MemDebug executable): a byte, the FaceGen values, hair, eyes, hair length, hair color and the head parts. The
///     field names are those of TESNPC in that executable's symbols.
/// </summary>
internal static class NpcFaceDecoder
{
    /// <summary>Number of symmetric shape values, as in the record's FGGS subrecord.</summary>
    internal const int ShapeCount = 50;

    /// <summary>Number of asymmetric shape values, as in FGGA.</summary>
    internal const int AsymmetryCount = 30;

    /// <summary>Number of skin texture values, as in FGTS.</summary>
    internal const int SkinCount = 50;

    /// <summary>Reads the whole face part into one field with a child for each value.</summary>
    internal static void Decode(ref FormDataReader r, DecodedFormData result)
    {
        if (!r.HasData(1))
        {
            return;
        }

        var start = r.Position;
        var alternate = r.ReadByte();
        r.TrySkipPipe();

        var face = new DecodedFormData();
        AddValues(ref r, face, "FACE_SHAPE", ShapeCount);
        AddValues(ref r, face, "FACE_ASYMMETRY", AsymmetryCount);
        AddValues(ref r, face, "FACE_SKIN", SkinCount);
        FormFieldWriter.AddRefIdField(ref r, face, "FACE_HAIR");
        FormFieldWriter.AddRefIdField(ref r, face, "FACE_EYES");
        FormFieldWriter.AddFloatField(ref r, face, "FACE_HAIR_LENGTH");
        AddHairColor(ref r, face);
        SharedFieldDecoder.DecodeVsvalRefIdList(ref r, face, "FACE_HEAD_PARTS");

        result.Fields.Add(new DecodedField
        {
            Name = "NPC_FACE",
            Value = alternate,
            // The game sets this byte when the values come from pAlternateFaceOffsetCoord, not the record's own ones.
            DisplayValue = alternate == 0 ? "Own face values" : "Alternate face values",
            DataOffset = start,
            DataLength = r.Position - start,
            Children = face.Fields
        });
    }

    private static void AddHairColor(ref FormDataReader r, DecodedFormData face)
    {
        if (!r.HasData(4))
        {
            return;
        }

        var start = r.Position;
        var color = r.ReadUInt32(); // packed as the record's HCLR: red in the low byte
        r.TrySkipPipe();
        face.Fields.Add(new DecodedField
        {
            Name = "FACE_HAIR_COLOR",
            Value = color,
            DisplayValue = NpcRecord.FormatHairColor(color) ?? "#000000 (0, 0, 0)",
            DataOffset = start,
            DataLength = r.Position - start
        });
    }

    private static void AddValues(ref FormDataReader r, DecodedFormData face, string name, int count)
    {
        var start = r.Position;
        var values = new List<float>(count);
        while (values.Count < count && r.HasData(4))
        {
            values.Add(r.ReadFloat());
            r.TrySkipPipe();
        }

        face.Fields.Add(new DecodedField
        {
            Name = name,
            Value = values.ToArray(),
            DisplayValue = values.Count == count ? $"{count} values" : $"{values.Count} of {count} values",
            DataOffset = start,
            DataLength = r.Position - start
        });
    }
}
