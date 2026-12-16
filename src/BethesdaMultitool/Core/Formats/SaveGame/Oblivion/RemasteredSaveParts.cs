using BethesdaMultitool.Core.Formats.SaveGame.Models;
using BethesdaMultitool.Core.Formats.SaveGame.Plugin;
using BethesdaMultitool.Core.Formats.SaveGame.Unreal;
using BethesdaMultitool.Core.Imaging;

namespace BethesdaMultitool.Core.Formats.SaveGame.Oblivion;

/// <summary>
///     What an Oblivion Remastered save adds to the original's data: its own header (<c>SaveGameDetails</c>) with a
///     picture, and named parts that hold Unreal properties. Three parts are read: the player's face and hair
///     (<c>Phenotype</c>), the words the player typed (<c>UserInputTextSaveData</c>), and the kind of body chosen when
///     the character was made (<c>VRaceSexSave</c>).
/// </summary>
internal sealed class RemasteredSaveParts
{
    private const int ColorChannels = 4;

    private readonly UnrealProperty? _picture;

    private RemasteredSaveParts(Dictionary<string, UnrealProperty> save)
    {
        if (save.GetValueOrDefault("SaveGameDetails") is { } details)
        {
            _picture = details.ReadFields().GetValueOrDefault("SaveThumbnail");
        }

        foreach (var part in save.GetValueOrDefault("SerializedAltarSaveDataArray")?.ReadItems() ?? [])
        {
            if (!part.TryGetValue("SaveDataName", out var name) || !part.TryGetValue("SerializedData", out var data))
            {
                continue;
            }

            switch (name.ReadText())
            {
                case "Phenotype":
                    Look = ReadLook(ReadPart(data));
                    break;
                case "UserInputTextSaveData":
                    Words = ReadPart(data).GetValueOrDefault("UserInputTextsMap")?.ReadMap(ReadWords) ?? Words;
                    break;
                case "VRaceSexSave":
                    BodyKind = ReadPart(data).GetValueOrDefault("CurrentArchetype")?.Open().Int32();
                    break;
            }
        }
    }

    public int? BodyKind { get; }

    /// <summary>The words the player typed, by the key that the other parts of the save hold instead.</summary>
    public IReadOnlyDictionary<string, string> Words { get; } = new Dictionary<string, string>();

    /// <summary>The face and hair as the character menu states them: section, name and value.</summary>
    public IReadOnlyList<(string Section, string Name, string Value)> Look { get; } = [];

    public static RemasteredSaveParts Read(Dictionary<string, UnrealProperty> save) => new(save);

    /// <summary>The picture, which is stored as a JPEG file.</summary>
    public SaveScreenshot? ReadPicture()
    {
        if (_picture?.OpenBytes() is not { Left: > 0 } file)
        {
            return null;
        }

        var texture = StandardImageDecoder.Decode(file.Take(file.Left), "thumbnail.jpg");
        var rgb = new byte[texture.Width * texture.Height * 3];
        for (var (from, to) = (0, 0); to < rgb.Length; from += ColorChannels, to += 3)
        {
            texture.Pixels.AsSpan(from, 3).CopyTo(rgb.AsSpan(to));
        }

        return new SaveScreenshot(texture.Width, texture.Height, rgb);
    }

    private static Dictionary<string, UnrealProperty> ReadPart(UnrealProperty data) =>
        UnrealProperty.ReadAll(data.Bytes, data.OpenBytes());

    private static List<(string, string, string)> ReadLook(Dictionary<string, UnrealProperty> face)
    {
        var look = new List<(string Section, string Name, string Value)>();
        foreach (var (section, name) in (ReadOnlySpan<(string, string)>)
                 [("Head", "FaceBaseMesh"), ("Hair", "Hair"), ("Mustache", "Mustache"), ("Beard", "Beard"),
                     ("Eyes", "EyeMaterial")])
        {
            if (face.GetValueOrDefault(name)?.ReadText() is { Length: > 0 } asset && asset != "None")
            {
                look.Add(("Parts", section, Path.GetFileNameWithoutExtension(asset)));
            }
        }

        foreach (var (slot, material) in Map("FaceMaterialSlotOverrides", UnrealProperty.ReadText))
        {
            look.Add(("Materials", slot, Path.GetFileNameWithoutExtension(material)));
        }

        AddNumbers("Face sliders", "FaceMorphValuesMap");
        AddNumbers("Skin", "SkinParametersMap");
        foreach (var (name, color) in Map("SkinColorsMapL", ReadColor))
        {
            look.Add(("Skin colors", name, color));
        }

        foreach (var (name, color) in Map("HairColorsL", ReadColor))
        {
            look.Add(("Hair colors", AfterScope(name), color));
        }

        return look;

        Dictionary<string, T> Map<T>(string name, Func<PluginSaveReader, T> value) =>
            face.GetValueOrDefault(name)?.ReadMap(value) ?? [];

        void AddNumbers(string section, string name) => look.AddRange(Map(name, reader => reader.Single())
            .Select(entry => (section, entry.Key, PluginSaveReport.Text(entry.Value))));
    }

    /// <summary>Red, green, blue and opacity as decimals, in linear light.</summary>
    private static string ReadColor(PluginSaveReader reader) => string.Join(' ',
        Enumerable.Range(0, ColorChannels).Select(_ => PluginSaveReport.Text(reader.Single())).ToArray());

    /// <summary>A text the player typed: flags, the kind of text (-1: nothing but the words), and the words.</summary>
    private static string ReadWords(PluginSaveReader reader)
    {
        reader.UInt32();
        var kind = (sbyte)reader.Byte();
        return kind == -1
            ? reader.UInt32() != 0 ? UnrealProperty.ReadText(reader) : ""
            : throw new InvalidDataException($"Unknown kind {kind} of text.");
    }

    private static string AfterScope(string name) => name[(name.LastIndexOf(':') + 1)..];
}
