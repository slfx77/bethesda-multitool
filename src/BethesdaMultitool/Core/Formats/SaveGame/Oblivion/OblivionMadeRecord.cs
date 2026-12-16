using System.Text;
using BethesdaMultitool.Core.Formats.SaveGame.Plugin;

namespace BethesdaMultitool.Core.Formats.SaveGame.Oblivion;

/// <summary>An effect of a spell, potion or enchantment the player made.</summary>
/// <param name="Code">The magic effect's four letters.</param>
/// <param name="ActorValue">The attribute or skill it changes, when the effect needs one.</param>
internal readonly record struct OblivionMadeEffect(string Code, uint Magnitude, uint Area, uint Duration,
    uint ActorValue);

/// <summary>A record the game made during play, stored as a plugin stores it: subrecords behind their names and sizes.</summary>
internal sealed record OblivionMadeRecord(uint FormId, string Type, string? Name, uint Enchantment,
    List<OblivionMadeEffect> Effects)
{
    private const int SignatureLength = 4;

    public static OblivionMadeRecord Read(OblivionSaveReader reader, IReadOnlyList<uint> ids, byte[] bytes)
    {
        var type = Encoding.ASCII.GetString(reader.Take(SignatureLength));
        var (size, _, formId, _) = (reader.UInt32(), reader.UInt32(), reader.UInt32(), reader.UInt32());
        var start = reader.Position;
        reader.Take(size);
        string? name = null;
        uint enchantment = 0;
        var effects = new List<OblivionMadeEffect>();
        var data = new OblivionSaveReader(bytes, start, reader.Position, ids);
        while (data.Left >= SignatureLength + sizeof(ushort))
        {
            var signature = Encoding.ASCII.GetString(data.Take(SignatureLength));
            var length = data.UInt16();
            var field = new PluginSaveReader(bytes, data.Position, data.Position + Math.Min(length, data.Left));
            data.Take(length);
            switch (signature)
            {
                case "FULL" when name is null:
                    name = Utils.EsmStringUtils.DecodeGameText(field.Take(field.Left)).TrimEnd('\0');
                    break;
                case "ENAM" when type is "ARMO" or "WEAP" or "CLOT" or "AMMO" && length == sizeof(uint):
                    enchantment = field.UInt32();
                    break;
                case "EFIT" when length == 24:
                    var code = Encoding.ASCII.GetString(field.Take(SignatureLength));
                    var (magnitude, area, duration, _) = (field.UInt32(), field.UInt32(), field.UInt32(), field.UInt32());
                    effects.Add(new OblivionMadeEffect(code, magnitude, area, duration, field.UInt32()));
                    break;
            }
        }

        return new OblivionMadeRecord(formId, type, name, enchantment, effects);
    }
}
