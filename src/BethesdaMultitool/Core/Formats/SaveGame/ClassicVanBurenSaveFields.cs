using System.Globalization;
using BethesdaMultitool.Core.Formats.VanBuren;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Formats.SaveGame;

/// <summary>
///     The characters that the Van Buren demo writes: one <c>.CRT</c> file each in <c>My Documents\F3\Characters</c>.
///     The demo has no saved games; its load and save buttons open the list of maps.
/// </summary>
/// <remarks>
///     A character is a creature template like the 108 of the data, with the creature chunk's version 5 and a last
///     chunk (<c>GCHR</c>) that holds the name. Checked against a character made in the demo on December 16, 2026.
/// </remarks>
internal static class ClassicVanBurenSaveFields
{
    /// <summary>The chunk that only a character has.</summary>
    public const string NameTag = "GCHR";

    /// <summary>The folder the demo writes characters to, or null when there is none.</summary>
    /// <param name="myDocuments">The documents folder of the person who plays.</param>
    /// <returns>The folder, or null.</returns>
    public static string? FindSaveFolder(string myDocuments)
    {
        var folder = Path.Combine(myDocuments, "F3", "Characters");
        return myDocuments.Length > 0 && Directory.Exists(folder) ? folder : null;
    }

    /// <summary>The characters directly in a folder.</summary>
    /// <param name="folder">The folder (<see cref="FindSaveFolder" />).</param>
    /// <returns>The files.</returns>
    public static IEnumerable<string> EnumeratePaths(string folder)
    {
        return Directory.Exists(folder)
            ? Directory.EnumerateFiles(folder)
                .Where(static path => Path.GetExtension(path).Equals(".crt", StringComparison.OrdinalIgnoreCase))
            : [];
    }

    /// <summary>The fields of a character file, or null when the file is none.</summary>
    /// <param name="path">The file.</param>
    /// <returns>The fields, or null.</returns>
    /// <exception cref="InvalidDataException">The file is a character but a chunk of it does not read.</exception>
    public static ClassicSaveDetails? TryRead(string path)
    {
        var bytes = File.ReadAllBytes(path);
        if (!VanBurenEntityTemplate.TryParse(bytes, Path.GetFileName(path), out var template, out _) ||
            template.Find(NameTag) is not { } name || VanBurenCreature.Read(bytes, template) is not { } creature)
        {
            return null;
        }

        var numbers = creature.Numbers;
        var fields = new List<ClassicSaveField>
        {
            new("Character", "Name", new VanBurenChunkReader(bytes, name).Text()),
            new("Character", "Level", Number(numbers.Level)),
            new("Character", "Race", numbers.RaceText),
            new("Character", "Gender", numbers.GenderText),
            new("Character", "Age", Number(numbers.Age))
        };
        if (numbers.Portrait.Length > 0)
        {
            fields.Add(new("Character", "Portrait", numbers.Portrait));
        }

        fields.AddRange(VanBurenCreatureNumbers.AttributeNames.Zip(numbers.Attributes,
            static (label, value) => new ClassicSaveField("Attributes", label, Number(value))));
        fields.AddRange(numbers.SkillTexts.Select(static skill =>
            new ClassicSaveField("Skills", skill.Name, skill.Value)));
        fields.AddRange(creature.Parts.OrderBy(static part => part.Key).Select(static part =>
            new ClassicSaveField("Appearance", part.Key.ToString(), part.Value.Name)));
        var carried = VanBurenEntityOverride.Read(bytes, template)?.Belongings ?? [];
        fields.AddRange(creature.Items.Concat(carried).GroupBy(static item => item, StringComparer.OrdinalIgnoreCase)
            .Select(static item => new ClassicSaveField("Inventory", item.Key, Number((uint)item.Count()),
                IsSourceName: true)));
        return new ClassicSaveDetails(BethesdaGame.VanBuren, Path.GetFullPath(path), fields);
    }

    private static string Number(uint value)
    {
        return value.ToString(CultureInfo.InvariantCulture);
    }
}
