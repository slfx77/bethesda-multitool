using BethesdaMultitool.Core.Formats.SaveGame.Models;
using BethesdaMultitool.Core.Formats.SaveGame.Reading;

namespace BethesdaMultitool.Core.Formats.SaveGame.Decoding;

/// <summary>
///     Decodes the magic effects that act on an actor (ActiveEffect::SaveActiveEffectList). An entry states the length
///     of its data, so what a kind of effect adds behind the common fields is passed over.
/// </summary>
internal static class ActiveEffectDecoder
{
    private static readonly FieldLayout Fields = new("",
        """
        Elapsed:f Active:b Started:b Finished:b Done:b WornEnchantment:b Magnitude:f Duration:f Flags:x
        Caster:r Target:r Displaced:r Source:r
        """);

    internal static void ReadList(ref FormDataReader r, DecodedFormData result, string name)
    {
        if (!r.HasData(1))
        {
            return;
        }

        var start = r.Position;
        var count = r.ReadVsval();
        r.TrySkipPipe();
        var effects = new List<DecodedField>();
        for (uint i = 0; i < count && r.HasData(3); i++)
        {
            effects.Add(Read(ref r, $"Effect[{i}]"));
        }

        result.Fields.Add(new DecodedField
        {
            Name = name,
            DisplayValue = $"{count} effect(s)",
            DataOffset = start,
            DataLength = r.Position - start,
            Children = effects
        });
    }

    private static DecodedField Read(ref FormDataReader r, string name)
    {
        var start = r.Position;
        var item = r.ReadRefId();
        r.TrySkipPipe();
        var index = r.ReadByte();
        r.TrySkipPipe();
        r.ReadVsval(); // the kind of effect, which the effect's own record states too
        r.TrySkipPipe();
        var length = r.ReadVsval();
        r.TrySkipPipe();
        var end = r.Position + (int)Math.Min(length, (uint)r.Remaining);
        var common = new DecodedFormData();
        Fields.Read(ref r, common);
        r.Seek(end);
        var effect = new SavedActiveEffect(item, index, Number("Magnitude"), Number("Duration"), Number("Elapsed"));
        return new DecodedField
        {
            Name = name,
            Value = effect,
            DisplayValue = $"{item}, effect {index}, magnitude {FormFieldWriter.FormatFloat(effect.Magnitude)}",
            DataOffset = start,
            DataLength = end - start,
            Children = common.Fields
        };

        float Number(string field) => common.Fields.Find(part => part.Name == field)?.Value as float? ?? 0;
    }
}
